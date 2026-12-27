using System.IO;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Services;

/// <summary>Lecture ponctuelle d'effets sonores (aperçu d'animation). Les OGG décodés restent en cache pendant la session.</summary>
public static class SoundPlayer
{
    private static readonly Dictionary<string, Task<string>> Decoded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<MediaPlayer> Playing = [];

    private static Task<string> Prepare(string path)
    {
        if (!Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)) return Task.FromResult(path);
        if (Decoded.TryGetValue(path, out var task) && !task.IsFaulted) return task;
        return Decoded[path] = Task.Run(() =>
        {
            var target = Path.Combine(Path.GetTempPath(), $"rmxp-son-{Guid.NewGuid():N}.wav");
            AudioFilePickerWindow.DecodeOggToWave(path, target, CancellationToken.None);
            return target;
        });
    }

    public static void Preload(IEnumerable<string?> paths) { foreach (var path in paths) if (path != null) _ = Prepare(path); }

    public static async void Play(string? path, int volume = 80, int pitch = 100)
    {
        if (path == null) return;
        try
        {
            var file = await Prepare(path);
            var player = new MediaPlayer { Volume = Math.Clamp(volume, 0, 100) / 100.0 };
            player.MediaOpened += (_, _) => { if (pitch != 100) player.SpeedRatio = pitch / 100.0; };
            player.MediaEnded += (_, _) => { player.Close(); Playing.Remove(player); };
            Playing.Add(player);
            player.Open(new Uri(file));
            player.Play();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException) { /* Un son illisible ne doit pas interrompre l'aperçu. */ }
    }

    /// <summary>Supprime les fichiers temporaires créés pendant la session.</summary>
    public static void Cleanup()
    {
        foreach (var player in Playing.ToArray()) player.Close();
        Playing.Clear();
        foreach (var task in Decoded.Values)
            if (task.IsCompletedSuccessfully)
                try { File.Delete(task.Result); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Fichier encore ouvert : Windows le nettoiera. */ }
        Decoded.Clear();
    }
}
