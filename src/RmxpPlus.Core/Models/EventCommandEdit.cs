using RmxpPlus.Core.RubyMarshal;

namespace RmxpPlus.Core.Models;

/// <summary>Native RPG::EventCommand data. Parameters deliberately remain Ruby values so unsupported commands round-trip unchanged.</summary>
public sealed record EventCommandEdit
{
    public required int Code { get; init; }
    public int Indent { get; init; }
    public IReadOnlyList<RubyValue> Parameters { get; init; } = [];
    /// <summary>Condition (111): whether there is an "Else" branch.</summary>
    public bool HasElse { get; init; }
    /// <summary>Shop (302): [type, id] items, written in 302 then 605.</summary>
    public IReadOnlyList<(int Kind, int Id)>? Goods { get; init; }
}

public sealed record EventCommandDefinition(
    int Code, string FrenchName, string Category, Func<EventCommandEdit> CreateDefault,
    Func<EventCommandEdit, string?> Validate)
{
    /// <summary>Name in the editor's language. <see cref="Category"/> stays in French: it is used as an identifier.</summary>
    public string Name => L.T(FrenchName);
}
