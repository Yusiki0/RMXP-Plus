using RPGMakerXP.Modern.Core.Rgss;

namespace RPGMakerXP.Modern.Core.Models;

public sealed class TilesetData
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public string TilesetName { get; init; } = string.Empty;
    public string[] AutotileNames { get; init; } = new string[7];

    public string PanoramaName { get; init; } = string.Empty;
    public string FogName { get; init; } = string.Empty;
    public string BattlebackName { get; init; } = string.Empty;

    public RgssTable? Passages { get; init; }
    public RgssTable? Priorities { get; init; }

    public override string ToString() => $"Tileset[{Id}] {Name} (Tileset: {TilesetName})";
}
