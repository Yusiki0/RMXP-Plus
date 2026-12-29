using System.IO;
using System.Runtime.InteropServices;

namespace RmxpPlus.Audio;

/// <summary>
/// Preview sound. Settings match RPG Maker XP, based on recordings of RGSS104E.dll:
/// a sampled sound (OGG, MP3, WAV) changes speed and pitch; a MIDI keeps its speed and only changes pitch.
/// </summary>
public interface IPreviewSound : IDisposable
{
    /// <summary>RMXP volume, from 0 to 100.</summary>
    int Volume { set; }
    /// <summary>RMXP "tempo", from 50 to 150.</summary>
    int Pitch { set; }
    bool IsFinished { get; }
    void Play();
    void Pause();
}

public static class PreviewSound
{
    public static bool IsMidi(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi";

    /// <summary>Reads and decodes the file. Call off the UI thread: a long OGG takes a few seconds.</summary>
    public static Func<IPreviewSound> Load(string path, CancellationToken cancellation = default)
    {
        if (IsMidi(path))
        {
            var midi = Core.Services.MidiFile.Read(File.ReadAllBytes(path));
            return () => new MidiSound(midi);
        }
        var samples = PcmSamples.Decode(path, cancellation);
        return () => new SampledSound(samples);
    }

    /// <summary>Errors expected from an unreadable file or a missing sound card.</summary>
    public static bool IsExpected(Exception ex) => ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException or UnauthorizedAccessException or COMException;
}
