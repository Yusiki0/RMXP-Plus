using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NVorbis;

namespace RPGMakerXP.Modern.Audio;

/// <summary>Son décodé en mémoire : échantillons entrelacés sur 16 bits, un ou deux canaux.</summary>
public sealed record PcmSamples(byte[] Data, int Rate, int Channels)
{
    // Un tampon DirectSound ne dépasse pas 256 Mo, soit environ 25 minutes en stéréo.
    private const long MaximumBytes = 0x0FFFFFFF;

    public static PcmSamples Decode(string path, CancellationToken cancellation = default) =>
        Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase) ? DecodeOgg(path, cancellation) : DecodeOther(path, cancellation);

    private static PcmSamples DecodeOther(string path, CancellationToken cancellation)
    {
        using var reader = new MediaFoundationReader(path);
        IWaveProvider source = reader;
        if (source.WaveFormat.Channels > 2) throw new InvalidDataException(L.T("Seuls les sons mono et stéréo sont pris en charge."));
        if (source.WaveFormat.BitsPerSample != 16) source = reader.ToSampleProvider().ToWaveProvider16();
        using var output = new MemoryStream();
        var block = new byte[1 << 16];
        for (int read; (read = source.Read(block, 0, block.Length)) > 0;) Append(output, block.AsSpan(0, read), cancellation);
        return Finish(output, source.WaveFormat.SampleRate, source.WaveFormat.Channels);
    }

    private static PcmSamples DecodeOgg(string path, CancellationToken cancellation)
    {
        using var reader = new VorbisReader(path);
        var sourceChannels = reader.Channels;
        if (sourceChannels is < 1 or > 8 || reader.SampleRate is <= 0 or > 192000)
            throw new InvalidDataException(L.T("Le nombre de canaux (maximum 8) ou la fréquence d'échantillonnage n'est pas pris en charge."));
        var channels = Math.Min(sourceChannels, 2);
        var samples = new float[8192 - 8192 % sourceChannels];
        var pcm = new short[samples.Length / sourceChannels * channels];
        using var output = new MemoryStream();
        for (int read; (read = reader.ReadSamples(samples, 0, samples.Length)) > 0;)
        {
            var frames = read / sourceChannels;
            for (var frame = 0; frame < frames; frame++)
            {
                var at = frame * sourceChannels;
                if (sourceChannels > 2) (pcm[frame * 2], pcm[frame * 2 + 1]) = Downmix(samples, at, sourceChannels);
                else for (var channel = 0; channel < channels; channel++) pcm[frame * channels + channel] = ToPcm16(samples[at + channel]);
            }
            Append(output, MemoryMarshal.AsBytes(pcm.AsSpan(0, frames * channels)), cancellation);
        }
        return Finish(output, reader.SampleRate, channels);
    }

    private static void Append(MemoryStream output, ReadOnlySpan<byte> bytes, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (output.Length + bytes.Length > MaximumBytes) throw new InvalidDataException(L.T("Le fichier audio est trop long pour être écouté ici."));
        output.Write(bytes);
    }

    private static PcmSamples Finish(MemoryStream output, int rate, int channels)
    {
        var bytes = output.ToArray();
        if (bytes.Length < channels * 2) throw new InvalidDataException(L.T("Le fichier ne contient aucun son."));
        return new PcmSamples(bytes, rate, channels);
    }

    private static (short Left, short Right) Downmix(float[] samples, int offset, int channels)
    {
        // Ordre des canaux Vorbis : avant gauche, [centre], avant droit, puis paires arrière et latérales, [grave].
        const float gain = 0.70710678f;
        var centre = channels is 3 or >= 5;
        float left = samples[offset], right = samples[offset + (centre ? 2 : 1)], weight = 1;
        void Add(float l, float r, float g) { left += l * g; right += r * g; weight += g; }
        if (centre) Add(samples[offset + 1], samples[offset + 1], gain);
        if (channels == 4) Add(samples[offset + 2], samples[offset + 3], gain);
        if (channels >= 5) Add(samples[offset + 3], samples[offset + 4], gain);
        if (channels == 7) Add(samples[offset + 5], samples[offset + 5], gain / 2);
        if (channels == 8) Add(samples[offset + 5], samples[offset + 6], gain);
        return (ToPcm16(left / weight), ToPcm16(right / weight));
    }

    private static short ToPcm16(float sample) => float.IsFinite(sample) ? (short)Math.Clamp(MathF.Round(sample * 32767f), short.MinValue, short.MaxValue) : (short)0;
}

/// <summary>OGG, MP3, WAV ou WMA dans un tampon DirectSound : le « tempo » change vitesse et hauteur ensemble.</summary>
internal sealed class SampledSound : IPreviewSound
{
    private readonly uint _rate;
    private IntPtr _buffer;
    private bool _started;

    public SampledSound(PcmSamples samples)
    {
        _rate = (uint)samples.Rate;
        var align = (ushort)(samples.Channels * 2);
        _buffer = DirectSound.CreateBuffer(new() { Tag = 1, Channels = (ushort)samples.Channels, Rate = _rate, BytesPerSecond = _rate * align, BlockAlign = align, Bits = 16 }, (uint)samples.Data.Length);
        DirectSound.Write(_buffer, 0, samples.Data);
    }

    public int Volume { set => DirectSound.SetVolume(_buffer, value); }
    public int Pitch { set => DirectSound.SetPitch(_buffer, _rate, value); }
    public bool IsFinished => _started && !DirectSound.IsPlaying(_buffer);
    public void Play() { DirectSound.Play(_buffer); _started = true; }
    public void Pause() { DirectSound.Stop(_buffer); _started = false; }
    public void Dispose() { DirectSound.TryStop(_buffer); DirectSound.Release(ref _buffer); }
}
