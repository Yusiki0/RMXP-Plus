namespace RPGMakerXP.Modern.Core.Models;

public sealed record EventPageEdit
{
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
}
