namespace RPGMakerXP.Modern.Core.Models;

public sealed class RpgMakerProject
{
    public required string RootPath { get; init; }
    public required string ProjectFilePath { get; init; }
    public required string ProjectName { get; init; }
    public string DetectedVersion { get; init; } = "RPGXP";
    public string? RtpName { get; set; }
    public string? RtpPath { get; set; }

    public List<MapInfo> Maps { get; init; } = [];
    public Dictionary<int, TilesetData> Tilesets { get; init; } = [];
    public ProjectDatabaseNames DatabaseNames { get; init; } = new();
    public List<string> Diagnostics { get; init; } = [];
    public List<string> MissingAssets { get; init; } = [];

    public bool IsValid => Directory.Exists(RootPath);

    public override string ToString() => $"{ProjectName} ({Maps.Count} maps)";
}
