namespace RPGMakerXP.Modern.Core.Models;

public sealed class MapInfo
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public int ParentId { get; init; }
    public int Order { get; init; }
    public bool Expanded { get; init; }
    public int ScrollX { get; init; }
    public int ScrollY { get; init; }

    public override string ToString() => $"[{Id:D3}] {Name}";
}
