using System.IO;
using System.Text.Json;

namespace RPGMakerXP.Modern.Services;

/// <summary>Préférences de l'éditeur, enregistrées dans %LOCALAPPDATA%\RPGMakerXP.Modern\settings.json.</summary>
public sealed class UserSettings
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RPGMakerXP.Modern", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static UserSettings Current { get; } = Load();

    /// <summary>« fr », « en » ou « es ». Absent : langue de Windows.</summary>
    public string? Language { get; set; }
    public bool IsDark { get; set; } = true;
    public bool WheelZooms { get; set; }
    public bool ShowInspector { get; set; }
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Version dont l'utilisateur a masqué la bannière.</summary>
    public string? IgnoredVersion { get; set; }
    public string? RtpPath { get; set; }
    public List<string> RecentProjects { get; set; } = [];
    /// <summary>Ce que l'éditeur retient de chaque projet récent, par dossier.</summary>
    public Dictionary<string, ProjectNote> Projects { get; set; } = [];

    private static UserSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath), Options) ?? new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* Un fichier invalide ne doit pas empêcher le démarrage. */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* La préférence reste valable pour la session. */ }
    }

    private const int MaxRecent = 11;

    public ProjectNote NoteOf(string path) => Projects.FirstOrDefault(p => p.Key.Equals(path, StringComparison.OrdinalIgnoreCase)).Value ?? new();
    private ProjectNote Edit(string path)
    {
        if (Projects.FirstOrDefault(p => p.Key.Equals(path, StringComparison.OrdinalIgnoreCase)).Value is { } note) return note;
        return Projects[path] = new();
    }

    /// <summary>Projets épinglés d'abord, puis du plus récent au plus ancien.</summary>
    public List<string> SortedProjects() => RecentProjects.OrderByDescending(p => NoteOf(p).Pinned).ToList();

    public void AddRecent(string path)
    {
        RecentProjects.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        RecentProjects.Insert(0, path);
        // Un projet épinglé ne sort jamais de la liste tout seul.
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
