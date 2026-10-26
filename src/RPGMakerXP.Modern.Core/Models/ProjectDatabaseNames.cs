namespace RPGMakerXP.Modern.Core.Models;

/// <summary>
/// Human-readable database names from RPG::System and database RXDATA files.
/// Keys are the original RPG Maker IDs; index zero is intentionally not remapped.
/// </summary>
public sealed class ProjectDatabaseNames
{
    public IReadOnlyDictionary<int, string> Switches { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> Variables { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> Items { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> Weapons { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> Armors { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> Skills { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, string> States { get; init; } = new Dictionary<int, string>();
    /// <summary>Map IDs to display names from MapInfos.rxdata.</summary>
    public IReadOnlyDictionary<int, string> Maps { get; init; } = new Dictionary<int, string>();

    public string FormatSwitch(int id) => Format(Switches, id, "Interrupteur");
    public string FormatVariable(int id) => Format(Variables, id, "Variable");
    public string FormatItem(int id) => Format(Items, id, "Objet");
    public string FormatMap(int id) => Format(Maps, id, "Carte");
    private static string Format(IReadOnlyDictionary<int, string> source, int id, string kind) =>
        source.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name)
            ? $"{name} (#{id})" : $"{kind} #{id}";
}
