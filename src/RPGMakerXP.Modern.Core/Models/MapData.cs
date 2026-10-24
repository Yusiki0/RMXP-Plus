using RPGMakerXP.Modern.Core.Rgss;

namespace RPGMakerXP.Modern.Core.Models;

public sealed class MapData
{
    public required int MapId { get; init; }
    public required int TilesetId { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required RgssTable TileData { get; init; }
    public Dictionary<int, MapEvent> Events { get; init; } = [];

    public bool AutoplayBgm { get; init; }
    public string BgmName { get; init; } = string.Empty;
    public bool AutoplayBgs { get; init; }
    public string BgsName { get; init; } = string.Empty;
    public int EncounterStep { get; init; }

    public override string ToString() => $"MapData(Id={MapId}, Tileset={TilesetId}, {Width}x{Height})";
}
