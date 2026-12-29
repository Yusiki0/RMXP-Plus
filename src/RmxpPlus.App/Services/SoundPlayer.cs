using System.Windows.Threading;
using RmxpPlus.Audio;

namespace RmxpPlus.Services;

/// <summary>One-shot playback of sound effects (animation preview). Decoded sounds stay in memory for the session.</summary>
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
        catch (Exception ex) when (PreviewSound.IsExpected(ex)) { /* An unreadable sound must not interrupt the preview. */ }
    }

    private static void Sweep(bool all)
    {
        foreach (var sound in Playing.Where(s => all || s.IsFinished).ToList()) { sound.Dispose(); Playing.Remove(sound); }
        if (Playing.Count == 0) _timer?.Stop();
    }

    /// <summary>Stops current sounds and frees the memory.</summary>
    public static void Cleanup() { Sweep(all: true); Loaded.Clear(); }
}
