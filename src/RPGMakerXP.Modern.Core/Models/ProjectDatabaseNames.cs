namespace RPGMakerXP.Modern.Core.Models;

using Names = IReadOnlyDictionary<int, string>;

/// <summary>
/// Human-readable database names from RPG::System and database RXDATA files.
/// Keys are the original RPG Maker IDs; index zero is intentionally not remapped.
/// </summary>
public sealed class ProjectDatabaseNames
{
    private static readonly Names None = new Dictionary<int, string>();

    public Names Switches { get; init; } = None;
    public Names Variables { get; init; } = None;
    public Names Items { get; init; } = None;
    public Names Weapons { get; init; } = None;
    public Names Armors { get; init; } = None;
    public Names Skills { get; init; } = None;
    public Names States { get; init; } = None;
    public Names Actors { get; init; } = None;
    public Names Classes { get; init; } = None;
    public Names Enemies { get; init; } = None;
    public Names Troops { get; init; } = None;
    public Names Animations { get; init; } = None;
    public Names CommonEvents { get; init; } = None;
    public Names Tilesets { get; init; } = None;
    public Names Elements { get; init; } = None;
    /// <summary>Map IDs to display names from MapInfos.rxdata.</summary>
    public Names Maps { get; init; } = None;

    public string FormatSwitch(int id) => Format(Switches, id, L.T("Interrupteur"));
    public string FormatVariable(int id) => Format(Variables, id, L.T("Variable"));
    public string FormatItem(int id) => Format(Items, id, L.T("Objet"));
    public string FormatMap(int id) => Format(Maps, id, L.T("Carte"));
    public static string Format(Names source, int id, string kind) =>
        source.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name)
            ? $"{name} (#{id})" : $"{kind} #{id}";
}
