namespace RPGMakerXP.Modern.Core.Models;

public sealed class MapEvent
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public int PagesCount { get; init; }
    public IReadOnlyList<MapEventPage> Pages { get; init; } = [];

    public override string ToString() => $"EV{Id:D3}:{Name} ({X},{Y})";
}

public sealed class MapEventPage
{
    public int Index { get; init; }
    public bool Switch1Valid { get; init; }
    public int Switch1Id { get; init; }
    public bool Switch2Valid { get; init; }
    public int Switch2Id { get; init; }
    public bool VariableValid { get; init; }
    public int VariableId { get; init; }
    public int VariableValue { get; init; }
    public bool SelfSwitchValid { get; init; }
    public string SelfSwitch { get; init; } = "A";
    public int TileId { get; init; }
    public string CharacterName { get; init; } = string.Empty;
    public int CharacterHue { get; init; }
    public int Direction { get; init; } = 2;
    public int Pattern { get; init; }
    public int Opacity { get; init; } = 255;
    public int BlendType { get; init; }
    public int MoveType { get; init; }
    public int MoveSpeed { get; init; } = 3;
    public int MoveFrequency { get; init; } = 3;
    public bool WalkAnime { get; init; } = true;
    public bool StepAnime { get; init; }
    public bool DirectionFix { get; init; }
    public bool Through { get; init; }
    public bool AlwaysOnTop { get; init; }
    public int Trigger { get; init; }
    public IReadOnlyList<EventCommand> Commands { get; init; } = [];
}

public sealed record EventCommand
{
    /// <summary>Index de la commande native correspondante dans la liste RPG::EventCommand.</summary>
    public int RawIndex { get; init; }
    public int Code { get; init; }
    public int Indent { get; init; }
    public string DisplayText { get; init; } = string.Empty;
    /// <summary>Nom de la commande, sans ses réglages ; vide pour une ligne de suite.</summary>
    public string Title { get; init; } = string.Empty;
    /// <summary>Réglages de la commande : le texte d'un message, la valeur donnée à une variable…</summary>
    public string Details { get; init; } = string.Empty;
    public string Category { get; init; } = "Other";
    public string? ScriptText { get; init; }
    public IReadOnlyList<string> RouteCommands { get; init; } = [];
    public string? StructureRole { get; init; }
    public string? StructureLabel { get; init; }
    public bool HasIndent => Indent > 0;
    /// <summary>Empty row where a command can be inserted within the event list.</summary>
    public bool IsInsertionSlot { get; init; }
    /// <summary>Native empty command stored at the end of a branch for RMXP insertion.</summary>
    public bool IsNativeInsertionSlot { get; init; }
}
