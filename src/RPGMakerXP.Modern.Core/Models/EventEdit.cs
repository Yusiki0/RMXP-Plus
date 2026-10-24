namespace RPGMakerXP.Modern.Core.Models;

public sealed record EventEdit
{
    public required string Name { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public IReadOnlyDictionary<int, EventPageEdit> PageEdits { get; init; } =
        new Dictionary<int, EventPageEdit>();

    public static EventEdit FromMapEvent(MapEvent mapEvent) => new()
    {
        Name = mapEvent.Name,
        X = mapEvent.X,
        Y = mapEvent.Y
    };
}
