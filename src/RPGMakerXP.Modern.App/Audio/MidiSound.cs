using System.Runtime.InteropServices;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Audio;

/// <summary>
/// MIDI joué par le synthétiseur, la banque d'instruments et la réverbération de RPG Maker XP. Le « tempo » n'y change que la
/// hauteur, batterie comprise : la vitesse du morceau et l'extinction des notes restent les mêmes.
/// </summary>
internal sealed class MidiSound : IPreviewSound
{
    private const int FrameBytes = 4, BufferFrames = Synthesizer.Rate, AheadFrames = Synthesizer.Rate / 5, StepFrames = Synthesizer.Rate / 100;
    private const float SendGain = 0.7f; // somme gauche + droite ramenée au niveau d'un canal

    private readonly MidiFile _file;
    private readonly Synthesizer _synth, _send;
    private readonly Reverb _reverb;
    private readonly MidiChannel[] _channels = Enumerable.Range(0, 16).Select(i => new MidiChannel((byte)i)).ToArray();
    private readonly object _gate = new();
    private readonly Thread _thread;
    private readonly short[] _direct = new short[StepFrames * 2], _echo = new short[StepFrames * 2];
    private IntPtr _buffer;
    private int _next, _cursor;
    private long _written, _played, _rendered;
    private bool _playing, _finished, _disposed;

    public MidiSound(MidiFile file)
    {
        _file = file;
        var blocks = InstrumentBank.Windows.Blocks(Patches(file)).ToList();
        try
        {
            _synth = new Synthesizer(blocks);
            _send = new Synthesizer(blocks);
            _reverb = new Reverb(Synthesizer.Rate);
            _buffer = DirectSound.CreateBuffer(new() { Tag = 1, Channels = 2, Rate = Synthesizer.Rate, BytesPerSecond = Synthesizer.Rate * FrameBytes, BlockAlign = FrameBytes, Bits = 16 }, BufferFrames * FrameBytes);
            ResetChannels(0);
        }
        catch { _reverb?.Dispose(); _send?.Dispose(); _synth?.Dispose(); throw; }
        _thread = new Thread(Feed) { IsBackground = true, Name = "Aperçu MIDI", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public int Volume { set => DirectSound.SetVolume(_buffer, value); }
    public int Pitch
    {
        set
        {
            lock (_gate)
                foreach (var channel in _channels)
                {
                    channel.Transpose = 12 * Math.Log2(Math.Clamp(value, 50, 150) / 100.0);
                    SendBoth(_rendered, channel.Bend);
                }
        }
    }
    public bool IsFinished { get { lock (_gate) return _finished; } }

    public void Play()
    {
        lock (_gate)
        {
            if (_playing || _finished) return;
            Advance();
            DirectSound.Play(_buffer, loop: true);
            _playing = true;
        }
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (!_playing) return;
            DirectSound.Stop(_buffer);
            _playing = false;
        }
    }

    /// <summary>Instruments demandés : banque et programme de chaque canal au moment de ses notes.</summary>
    private static HashSet<uint> Patches(MidiFile file)
    {
        var bank = new uint[16];
        var program = new uint[16];
        var patches = new HashSet<uint>();
        foreach (var item in file.Events)
        {
            if (item.Data[0] is < 0x80 or >= 0xF0) continue;
            var channel = item.Channel;
            if (item.Kind == 0xB0 && item.Data[1] == 0) bank[channel] = bank[channel] & 0x00FF00 | (uint)item.Data[2] << 16;
            if (item.Kind == 0xB0 && item.Data[1] == 32) bank[channel] = bank[channel] & 0xFF0000 | (uint)item.Data[2] << 8;
            if (item.Kind == 0xC0) program[channel] = bank[channel] | item.Data[1];
            if (item.Kind == 0x90) patches.Add(program[channel] | (channel == 9 ? InstrumentBank.DrumKit : 0));
        }
        return patches;
    }

    // Garde environ 0,2 s de son d'avance dans le tampon circulaire.
    private void Advance()
    {
        var cursor = DirectSound.Position(_buffer) / FrameBytes;
        _played += (cursor - _cursor + BufferFrames) % BufferFrames;
        _cursor = cursor;
        if (_written < _played) _written = _played; // retard du système : on reprend au point de lecture
        while (_written < _played + AheadFrames)
        {
            for (; _next < _file.Events.Count; _next++)
            {
                var sample = (long)(_file.Events[_next].Time * Synthesizer.Rate);
                if (sample >= _rendered + StepFrames) break;
                Dispatch(Math.Max(sample, _rendered), _file.Events[_next].Data);
            }
            _synth.Render(_direct, _rendered);
            _send.Render(_echo, _rendered);
            for (var i = 0; i < _echo.Length; i += 2) _echo[i] = _echo[i + 1] = ToShort((_echo[i] + _echo[i + 1]) * SendGain);
            _reverb.Process(_echo);
            for (var i = 0; i < _direct.Length; i++) _direct[i] = ToShort(_direct[i] + _echo[i]);
            DirectSound.Write(_buffer, (int)(_written % BufferFrames) * FrameBytes, MemoryMarshal.AsBytes(_direct.AsSpan()));
            _written += StepFrames;
            _rendered += StepFrames;
        }
    }
    private static short ToShort(float value) => (short)Math.Clamp(MathF.Round(value), short.MinValue, short.MaxValue);

    private void SendBoth(long sample, byte[] data) { _synth.Send(sample, data); _send.Send(sample, data); }

    private void ResetChannels(long sample)
    {
        foreach (var channel in _channels)
        {
            channel.Reset();
            foreach (var message in channel.BendRangeSetup) SendBoth(sample, message);
            SendBoth(sample, channel.Bend);
            _send.Send(sample, channel.SendLevel);
        }
    }

    // Le second synthétiseur joue les mêmes notes au niveau d'envoi de chaque canal (contrôleur 91), sans panoramique.
    private void Dispatch(long sample, byte[] data)
    {
        if (data[0] is < 0x80 or >= 0xF0)
        {
            SendBoth(sample, data);
            if (data[0] == 0xF0) ResetChannels(sample); // réinitialisation GM ou GS
            return;
        }
        var channel = _channels[data[0] & 15];
        var change = channel.Read(data);
        if (change == ChannelChange.Bend) { SendBoth(sample, channel.Bend); return; }
        _synth.Send(sample, data);
        if (change == ChannelChange.Level) _send.Send(sample, channel.SendLevel);
        else if (change != ChannelChange.Pan) _send.Send(sample, data);
        if (change == ChannelChange.Reset) SendBoth(sample, channel.Bend);
    }

    private void Feed()
    {
        while (true)
        {
            Thread.Sleep(15);
            lock (_gate)
            {
                if (_disposed) return;
                if (!_playing) continue;
                try
                {
                    Advance();
                    if (_next < _file.Events.Count || _played < (_file.Duration + 1) * Synthesizer.Rate) continue;
                }
                catch (Exception ex) when (PreviewSound.IsExpected(ex)) { /* Sortie audio débranchée : l'aperçu s'arrête. */ }
                DirectSound.TryStop(_buffer);
                _playing = false;
                _finished = true;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _thread.Join();
        DirectSound.TryStop(_buffer);
        DirectSound.Release(ref _buffer);
        _reverb.Dispose();
        _send.Dispose();
        _synth.Dispose();
    }
}
