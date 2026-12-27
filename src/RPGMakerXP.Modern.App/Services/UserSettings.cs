using System.IO;
using System.Text.Json;

namespace RPGMakerXP.Modern.Services;

/// <summary>Préférences de l'éditeur, enregistrées dans %LOCALAPPDATA%\RPGMakerXP.Modern\settings.json.</summary>
public sealed class UserSettings
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RPGMakerXP.Modern", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static UserSettings Current { get; } = Load();

    public bool IsDark { get; set; } = true;
    public bool WheelZooms { get; set; }
    public string? RtpPath { get; set; }
    public List<string> RecentProjects { get; set; } = [];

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

    public void AddRecent(string path)
    {
        RecentProjects.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        RecentProjects.Insert(0, path);
        if (RecentProjects.Count > 8) RecentProjects.RemoveRange(8, RecentProjects.Count - 8);
        Save();
    }
}
