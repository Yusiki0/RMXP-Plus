using System.Windows;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Ce dont une fenêtre d'édition a besoin pour proposer des noms et des ressources du projet.</summary>
public sealed class EditorContext
{
    public required string Root { get; init; }
    public required AssetResolver Resolver { get; init; }
    public required ProjectDatabaseNames Names { get; set; }
    /// <summary>Tileset de la carte en cours, pour choisir une tuile comme apparence.</summary>
    public TilesetData? Tileset { get; init; }
    /// <summary>Événements de la carte en cours (id → nom). Vide hors d'une carte.</summary>
    public IReadOnlyDictionary<int, string> MapEvents { get; init; } = new Dictionary<int, string>();
    public int MapId { get; init; }
    /// <summary>Membres du groupe ennemi en cours d'édition, dans l'ordre.</summary>
    public IReadOnlyList<string> TroopMembers { get; set; } = [];
    public bool InTroop { get; init; }
    /// <summary>Enregistre un nouveau nom d'interrupteur ou de variable ; absent si la source est en lecture seule.</summary>
    public Action<bool, IReadOnlyDictionary<int, string>>? RenameSwitchesOrVariables { get; init; }

    public EditorContext With(ProjectDatabaseNames names) => new()
    {
        Root = Root, Resolver = Resolver, Names = names, Tileset = Tileset, MapEvents = MapEvents, MapId = MapId,
        TroopMembers = TroopMembers, InTroop = InTroop, RenameSwitchesOrVariables = RenameSwitchesOrVariables
    };
}
