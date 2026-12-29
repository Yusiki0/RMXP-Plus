using System.Windows.Threading;
using RPGMakerXP.Modern.Audio;

namespace RPGMakerXP.Modern.Services;

/// <summary>Lecture ponctuelle d'effets sonores (aperçu d'animation). Les sons décodés restent en mémoire pendant la session.</summary>
public static class SoundPlayer
{
    private static readonly Dictionary<string, Task<Func<IPreviewSound>>> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<IPreviewSound> Playing = [];
    private static DispatcherTimer? _timer;

    private static Task<Func<IPreviewSound>> Prepare(string path) =>
        Loaded.TryGetValue(path, out var task) && !task.IsFaulted ? task : Loaded[path] = Task.Run(() => PreviewSound.Load(path));

    public static void Preload(IEnumerable<string?> paths) { foreach (var path in paths) if (path != null) _ = Prepare(path); }

    public static async void Play(string? path, int volume = 80, int pitch = 100)
    {
        if (path == null) return;
        try
        {
            var sound = (await Prepare(path))();
            Playing.Add(sound);
            sound.Volume = volume;
            sound.Pitch = pitch;
            sound.Play();
            if (_timer == null)
            {
                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _timer.Tick += (_, _) => Sweep(all: false);
            }
            _timer.Start();
        }
        catch (Exception ex) when (PreviewSound.IsExpected(ex)) { /* Un son illisible ne doit pas interrompre l'aperçu. */ }
    }

    private static void Sweep(bool all)
    {
        foreach (var sound in Playing.Where(s => all || s.IsFinished).ToList()) { sound.Dispose(); Playing.Remove(sound); }
        if (Playing.Count == 0) _timer?.Stop();
    }

    /// <summary>Coupe les sons en cours et libère la mémoire.</summary>
    public static void Cleanup() { Sweep(all: true); Loaded.Clear(); }
}
