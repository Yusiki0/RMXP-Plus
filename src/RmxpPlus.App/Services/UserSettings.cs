using System.IO;
using System.Text.Json;

namespace RmxpPlus.Services;

/// <summary>Editor preferences, saved in %LOCALAPPDATA%\RMXP Plus\settings.json.</summary>
public sealed class UserSettings
{
    private static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Folder { get; } = Path.Combine(LocalData, "RMXP Plus");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    // Up to 1.2.0, settings were stored under the former name of the project.
    private static readonly string FormerPath = Path.Combine(LocalData, "RPGMakerXP.Modern", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static UserSettings Current { get; } = Load();

    /// <summary>"fr", "en" or "es". Missing: Windows language.</summary>
    public string? Language { get; set; }
    public bool IsDark { get; set; } = true;
    public bool WheelZooms { get; set; }
    public bool ShowInspector { get; set; }
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Version whose banner was hidden by the user.</summary>
    public string? IgnoredVersion { get; set; }
    public string? RtpPath { get; set; }
    public List<string> RecentProjects { get; set; } = [];
    /// <summary>What the editor remembers about each recent project, by folder.</summary>
    public Dictionary<string, ProjectNote> Projects { get; set; } = [];

    private static UserSettings Load()
    {
        try
        {
            var path = File.Exists(FilePath) ? FilePath : FormerPath;
            if (File.Exists(path)) return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* An invalid file must not prevent startup. */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* The preference still applies for the session. */ }
    }

    private const int MaxRecent = 11;

    public ProjectNote NoteOf(string path) => Projects.FirstOrDefault(p => p.Key.Equals(path, StringComparison.OrdinalIgnoreCase)).Value ?? new();
    private ProjectNote Edit(string path)
    {
        if (Projects.FirstOrDefault(p => p.Key.Equals(path, StringComparison.OrdinalIgnoreCase)).Value is { } note) return note;
        return Projects[path] = new();
    }

    /// <summary>Pinned projects first, then most recent to oldest.</summary>
    public List<string> SortedProjects() => RecentProjects.OrderByDescending(p => NoteOf(p).Pinned).ToList();

    public void AddRecent(string path)
    {
        RecentProjects.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        RecentProjects.Insert(0, path);
        // A pinned project never leaves the list on its own.
        foreach (var old in RecentProjects.Where(p => !NoteOf(p).Pinned).Skip(MaxRecent).ToList()) Drop(old);
        Edit(path).OpenedAt = DateTime.UtcNow;
        Save();
    }
    public void Pin(string path, bool pinned) { Edit(path).Pinned = pinned; Save(); }
    public void RememberMap(string path, int mapId)
    {
        if (NoteOf(path).LastMapId == mapId) return;
        Edit(path).LastMapId = mapId;
        Save();
    }
    public void Forget(string path) { Drop(path); Save(); }
    private void Drop(string path)
    {
        RecentProjects.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        foreach (var key in Projects.Keys.Where(k => k.Equals(path, StringComparison.OrdinalIgnoreCase)).ToList()) Projects.Remove(key);
    }
}

public sealed class ProjectNote
{
    public bool Pinned { get; set; }
    public DateTime? OpenedAt { get; set; }
    public int? LastMapId { get; set; }
}
