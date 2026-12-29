using System.Windows;
using RmxpPlus.Core.Models;
using RmxpPlus.Core.Services;

namespace RmxpPlus.Ui;

/// <summary>What an editing window needs to offer the project's names and resources.</summary>
public sealed class EditorContext
{
    public required string Root { get; init; }
    public required AssetResolver Resolver { get; init; }
    public required ProjectDatabaseNames Names { get; set; }
    /// <summary>Tileset of the current map, to pick a tile as a graphic.</summary>
    public TilesetData? Tileset { get; init; }
    /// <summary>Events of the current map (id → name). Empty outside a map.</summary>
    public IReadOnlyDictionary<int, string> MapEvents { get; init; } = new Dictionary<int, string>();
    public int MapId { get; init; }
    /// <summary>Members of the enemy troop being edited, in order.</summary>
    public IReadOnlyList<string> TroopMembers { get; set; } = [];
    public bool InTroop { get; init; }
    /// <summary>Saves a new switch or variable name; missing if the source is read-only.</summary>
    public Action<bool, IReadOnlyDictionary<int, string>>? RenameSwitchesOrVariables { get; init; }

    public EditorContext With(ProjectDatabaseNames names) => new()
    {
        Root = Root, Resolver = Resolver, Names = names, Tileset = Tileset, MapEvents = MapEvents, MapId = MapId,
        TroopMembers = TroopMembers, InTroop = InTroop, RenameSwitchesOrVariables = RenameSwitchesOrVariables
    };
}
