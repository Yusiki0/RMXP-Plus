using System.Runtime.InteropServices;
using static RPGMakerXP.Modern.Audio.DirectSound;

namespace RPGMakerXP.Modern.Audio;

[ComImport, Guid("56a86897-0ad4-11ce-b03a-0020af0ba770"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IReferenceClock
{
    [PreserveSig] int GetTime(out long time);
    [PreserveSig] int AdviseTime(long origin, long delay, IntPtr signal, out IntPtr cookie);
    [PreserveSig] int AdvisePeriodic(long start, long period, IntPtr semaphore, out IntPtr cookie);
    [PreserveSig] int Unadvise(IntPtr cookie);
}

[ComImport, Guid("09823663-5c85-11d2-afa6-00aa0024d8b6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirectMusicSynthSink
{
    [PreserveSig] int Init(IntPtr synth);
    [PreserveSig] int SetMasterClock(IntPtr clock);
    [PreserveSig] int GetLatencyClock(out IntPtr clock);
    [PreserveSig] int Activate(int enable);
    [PreserveSig] int SampleToRefTime(long sample, out long time);
    [PreserveSig] int RefTimeToSample(long time, out long sample);
    [PreserveSig] int SetDirectSound(IntPtr sound, IntPtr buffer);
    [PreserveSig] int GetDesiredBufferSize(out int samples);
}

/// <summary>Synthétiseur logiciel de DirectMusic, utilisé sans sortie : il calcule les échantillons qu'on lui demande.</summary>
internal sealed unsafe class Synthesizer : IDisposable
{
    internal const int Rate = 44100;
    private static readonly Guid SynthClass = new("58c2b4d0-46e7-11d1-89ac-00a0c9054129"), SynthId = new("09823661-5c85-11d2-afa6-00aa0024d8b6"),
        ControlId = new("28f54685-06fd-11d2-b27a-00a0c9223196");

    [StructLayout(LayoutKind.Sequential)]
    private struct Parameters { public int Size; public uint Valid, Voices, ChannelGroups, AudioChannels, Rate, Effects; public int Share; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Property { public Guid Set; public uint Id, Flags; }

    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid type, IntPtr outer, uint context, in Guid id, out IntPtr instance);

    private readonly List<IntPtr> _memory = [];
    private readonly Output _output = new();
    private IntPtr _synth, _sink, _clock;

    internal Synthesizer(IEnumerable<byte[]> blocks)
    {
        try
        {
            Check(CoCreateInstance(SynthClass, IntPtr.Zero, 1, SynthId, out _synth));
            var parameters = new Parameters { Size = sizeof(Parameters), Valid = 0x2F, Voices = 128, ChannelGroups = 1, AudioChannels = 2, Rate = Rate, Effects = 0 };
            Check(((delegate* unmanaged<IntPtr, Parameters*, int>)Method(_synth, 3))(_synth, &parameters));
            _sink = Marshal.GetComInterfaceForObject(_output, typeof(IDirectMusicSynthSink));
            _clock = Marshal.GetComInterfaceForObject(_output, typeof(IReferenceClock));
            Check(((delegate* unmanaged<IntPtr, IntPtr, int>)Method(_synth, 14))(_synth, _sink));
            Check(((delegate* unmanaged<IntPtr, IntPtr, int>)Method(_synth, 11))(_synth, _clock));
            SetLevel(-600);
            foreach (var block in blocks) Load(block);
            Check(((delegate* unmanaged<IntPtr, int, int>)Method(_synth, 13))(_synth, 1));
        }
        catch { Dispose(); throw; }
    }

    // RMXP laisse 6 dB de marge au mélange, sans quoi les passages chargés saturent.
    private void SetLevel(int hundredths)
    {
        Check(Marshal.QueryInterface(_synth, in ControlId, out var control));
        var property = new Property { Set = new("fedfae25-e46e-11d1-aace-0000f875ac12"), Flags = 2 };
        uint written;
        var result = ((delegate* unmanaged<IntPtr, Property*, uint, int*, uint, uint*, int>)Method(control, 3))(control, &property, (uint)sizeof(Property), &hundredths, sizeof(int), &written);
        Marshal.Release(control);
        Check(result);
    }

    private void Load(byte[] block)
    {
        // Le synthétiseur lit les échantillons sur place : la mémoire lui reste réservée jusqu'à sa fermeture.
        var memory = Marshal.AllocHGlobal(block.Length);
        _memory.Add(memory);
        Marshal.Copy(block, 0, memory, block.Length);
        IntPtr handle;
        var canFree = 0;
        Check(((delegate* unmanaged<IntPtr, IntPtr*, IntPtr, int*, int>)Method(_synth, 6))(_synth, &handle, memory, &canFree));
    }

    /// <summary>Programme un message MIDI à un échantillon donné.</summary>
    internal void Send(long sample, byte[] data)
    {
        // En-tête d'événement : taille, groupe de canaux, décalage (64 bits), indicateur « message court ».
        var message = new byte[20 + data.Length + 7 & ~7];
        BitConverter.TryWriteBytes(message.AsSpan(0), data.Length);
        BitConverter.TryWriteBytes(message.AsSpan(4), 1);
        BitConverter.TryWriteBytes(message.AsSpan(16), data[0] < 0xF0 ? 1 : 0);
        data.CopyTo(message, 20);
        fixed (byte* bytes = message) _ = ((delegate* unmanaged<IntPtr, long, byte*, uint, int>)Method(_synth, 8))(_synth, Output.TimeOf(sample), bytes, (uint)message.Length);
    }

    /// <summary>Calcule la suite du son (stéréo, 16 bits).</summary>
    internal void Render(Span<short> samples, long position)
    {
        samples.Clear();
        fixed (short* target = samples) Check(((delegate* unmanaged<IntPtr, short*, uint, long, int>)Method(_synth, 15))(_synth, target, (uint)samples.Length / 2, position));
    }

    public void Dispose()
    {
        if (_synth != IntPtr.Zero)
        {
            _ = ((delegate* unmanaged<IntPtr, int, int>)Method(_synth, 13))(_synth, 0);
            _ = ((delegate* unmanaged<IntPtr, IntPtr, int>)Method(_synth, 14))(_synth, IntPtr.Zero);
            _ = ((delegate* unmanaged<IntPtr, int>)Method(_synth, 4))(_synth);
        }
        Release(ref _synth);
        Release(ref _sink);
        Release(ref _clock);
        foreach (var memory in _memory) Marshal.FreeHGlobal(memory);
        _memory.Clear();
    }

    /// <summary>Sortie fictive : le temps y est exactement le numéro d'échantillon, sans horloge réelle.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Output : IDirectMusicSynthSink, IReferenceClock
    {
        private const int NotImplemented = unchecked((int)0x80004001);
        internal static long TimeOf(long sample) => (sample * 10_000_000 + Rate / 2) / Rate;

        int IDirectMusicSynthSink.Init(IntPtr synth) => 0;
        int IDirectMusicSynthSink.SetMasterClock(IntPtr clock) => 0;
        int IDirectMusicSynthSink.GetLatencyClock(out IntPtr clock) { clock = Marshal.GetComInterfaceForObject(this, typeof(IReferenceClock)); return 0; }
        int IDirectMusicSynthSink.Activate(int enable) => 0;
        int IDirectMusicSynthSink.SampleToRefTime(long sample, out long time) { time = TimeOf(sample); return 0; }
        int IDirectMusicSynthSink.RefTimeToSample(long time, out long sample) { sample = (time * Rate + 5_000_000) / 10_000_000; return 0; }
        int IDirectMusicSynthSink.SetDirectSound(IntPtr sound, IntPtr buffer) => 0;
        int IDirectMusicSynthSink.GetDesiredBufferSize(out int samples) { samples = Rate; return 0; }

        int IReferenceClock.GetTime(out long time) { time = 0; return 0; }
        int IReferenceClock.AdviseTime(long origin, long delay, IntPtr signal, out IntPtr cookie) { cookie = IntPtr.Zero; return NotImplemented; }
        int IReferenceClock.AdvisePeriodic(long start, long period, IntPtr semaphore, out IntPtr cookie) { cookie = IntPtr.Zero; return NotImplemented; }
        int IReferenceClock.Unadvise(IntPtr cookie) => NotImplemented;
    }
}
