using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Models;

/// <summary>Native RPG::EventCommand data. Parameters deliberately remain Ruby values so unsupported commands round-trip unchanged.</summary>
public sealed record EventCommandEdit
{
    public required int Code { get; init; }
    public int Indent { get; init; }
    public IReadOnlyList<RubyValue> Parameters { get; init; } = [];
}

public sealed record EventCommandDefinition(
    int Code, string Name, string Category, Func<EventCommandEdit> CreateDefault,
    Func<EventCommandEdit, string?> Validate);
