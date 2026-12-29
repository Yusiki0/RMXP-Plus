using System.IO;
using System.Runtime.InteropServices;

namespace RPGMakerXP.Modern.Audio;

/// <summary>
/// Son d'aperçu. Les réglages suivent RPG Maker XP, d'après des enregistrements de RGSS104E.dll :
/// un son échantillonné (OGG, MP3, WAV) change de vitesse et de hauteur ; un MIDI garde sa vitesse et ne change que de hauteur.
/// </summary>
public interface IPreviewSound : IDisposable
{
    /// <summary>Volume RMXP, de 0 à 100.</summary>
    int Volume { set; }
    /// <summary>« Tempo » RMXP, de 50 à 150.</summary>
    int Pitch { set; }
    bool IsFinished { get; }
    void Play();
    void Pause();
}

public static class PreviewSound
{
    public static bool IsMidi(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi";

    /// <summary>Lit et décode le fichier. À appeler hors du fil d'interface : un long OGG demande quelques secondes.</summary>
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

    /// <summary>Erreurs attendues d'un fichier illisible ou d'une carte son absente.</summary>
    public static bool IsExpected(Exception ex) => ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException or UnauthorizedAccessException or COMException;
}
