using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Models;

/// <summary>Native RPG::EventCommand data. Parameters deliberately remain Ruby values so unsupported commands round-trip unchanged.</summary>
public sealed record EventCommandEdit
{
    public required int Code { get; init; }
    public int Indent { get; init; }
    public IReadOnlyList<RubyValue> Parameters { get; init; } = [];
    /// <summary>Condition (111) : présence d'une branche « Sinon ».</summary>
    public bool HasElse { get; init; }
    /// <summary>Boutique (302) : articles [type, id], écrits en 302 puis 605.</summary>
    public IReadOnlyList<(int Kind, int Id)>? Goods { get; init; }
}

public sealed record EventCommandDefinition(
    int Code, string FrenchName, string Category, Func<EventCommandEdit> CreateDefault,
    Func<EventCommandEdit, string?> Validate)
{
    /// <summary>Nom dans la langue de l'éditeur. <see cref="Category"/> reste en français : il sert d'identifiant.</summary>
    public string Name => L.T(FrenchName);
}
