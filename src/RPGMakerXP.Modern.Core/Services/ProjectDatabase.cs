using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>
/// Copie de travail de la base de données. Les fenêtres modifient directement le graphe natif ; <see cref="Commit"/>
/// place en attente les seuls fichiers dont le contenu a changé. Abandonner l'instance équivaut à « Annuler ».
/// </summary>
public sealed class ProjectDatabase
{
    public static readonly string[] ListFiles =
        ["Actors", "Classes", "Skills", "Items", "Weapons", "Armors", "Enemies", "Troops", "States", "Animations", "Tilesets", "CommonEvents"];

    private readonly Dictionary<string, (byte[] Original, RubyValue Graph)> _files = new(StringComparer.Ordinal);

    public string Root { get; }
    public ProjectDatabase(string root) => Root = root;

    private RubyValue Graph(string name)
    {
        if (_files.TryGetValue(name, out var file)) return file.Graph;
        var path = ProjectStaging.DataPath(Root, name + ".rxdata");
        if (!ProjectStaging.Exists(path)) throw new FileNotFoundException(L.F($"Data\\{name}.rxdata est introuvable."), path);
        var graph = RubyMarshalReader.Read(ProjectStaging.Read(path));
        // Référence de comparaison réécrite par notre sérialiseur : seules les vraies modifications comptent.
        _files[name] = (RubyMarshalWriter.Write(graph), graph);
        return graph;
    }

    public RubyArray List(string name) => Graph(name) as RubyArray ?? throw new InvalidDataException(L.F($"{name}.rxdata : tableau attendu."));
    public RubyObject System => Graph("System") as RubyObject ?? throw new InvalidDataException(L.T("System.rxdata : RPG::System attendu."));
    public RubyArray Elements => System.Arr("elements");

    public bool HasChanges => _files.Values.Any(f => !RubyMarshalWriter.Write(f.Graph).AsSpan().SequenceEqual(f.Original));

    public bool Commit()
    {
        var changed = false;
        foreach (var (name, file) in _files.ToArray())
        {
            var bytes = RubyMarshalWriter.Write(file.Graph);
            if (bytes.AsSpan().SequenceEqual(file.Original)) continue;
            ProjectStaging.Stage(ProjectStaging.DataPath(Root, name + ".rxdata"), bytes);
            _files[name] = (bytes, file.Graph);
            changed = true;
        }
        return changed;
    }

    /// <summary>Noms à jour de la copie de travail, y compris les modifications non validées.</summary>
    public ProjectDatabaseNames Names(IReadOnlyDictionary<int, string>? maps = null)
    {
        IReadOnlyDictionary<int, string> Of(string name)
        {
            try { return NamesOf(List(name)); }
            catch (FileNotFoundException) { return new Dictionary<int, string>(); }
        }
        return new ProjectDatabaseNames
        {
            Switches = Strings(System.Arr("switches")), Variables = Strings(System.Arr("variables")), Elements = Strings(Elements),
            Items = Of("Items"), Weapons = Of("Weapons"), Armors = Of("Armors"), Skills = Of("Skills"), States = Of("States"),
            Actors = Of("Actors"), Classes = Of("Classes"), Enemies = Of("Enemies"), Troops = Of("Troops"), Animations = Of("Animations"),
            CommonEvents = Of("CommonEvents"), Tilesets = Of("Tilesets"), Maps = maps ?? new Dictionary<int, string>()
        };
    }

    public static Dictionary<int, string> NamesOf(RubyArray list) =>
        Enumerable.Range(0, list.Count).Where(i => list[i] is RubyObject).ToDictionary(i => i, i => list[i].Str("name"));
    public static Dictionary<int, string> Strings(RubyArray list) =>
        Enumerable.Range(1, Math.Max(0, list.Count - 1)).ToDictionary(i => i, i => list[i].AsText());

    public RubyObject Create(string file, int id) => file switch
    {
        "Actors" => RpgFactory.Actor(id),
        "Classes" => RpgFactory.Class(id, Elements.Count, List("States").Count),
        "Skills" => RpgFactory.Skill(id),
        "Items" => RpgFactory.Item(id),
        "Weapons" => RpgFactory.Weapon(id),
        "Armors" => RpgFactory.Armor(id),
        "Enemies" => RpgFactory.Enemy(id, Elements.Count, List("States").Count),
        "Troops" => RpgFactory.Troop(id),
        "States" => RpgFactory.State(id),
        "Animations" => RpgFactory.Animation(id),
        "Tilesets" => RpgFactory.Tileset(id),
        "CommonEvents" => RpgFactory.CommonEvent(id),
        _ => throw new ArgumentOutOfRangeException(nameof(file))
    };

    /// <summary>« Nombre maximum » : ajoute des entrées vierges ou tronque la liste (index 0 = nil).</summary>
    public void Resize(string file, int maximum)
    {
        if (maximum is < 1 or > 999) throw new ArgumentOutOfRangeException(nameof(maximum), L.T("Le nombre d'entrées doit être compris entre 1 et 999."));
        var list = List(file);
        if (list.Count > maximum + 1) list.Elements.RemoveRange(maximum + 1, list.Count - maximum - 1);
        while (list.Count <= maximum) list.Elements.Add(Create(file, list.Count));
        if (file == "States") ResizeRanks("state_ranks", list.Count);
    }

    /// <summary>Ajuste les tables d'efficacité des classes et ennemis après un changement du nombre d'éléments ou d'états.</summary>
    public void ResizeRanks(string table, int size)
    {
        foreach (var owner in List("Classes").Elements.Concat(List("Enemies").Elements).OfType<RubyObject>())
        {
            var ranks = owner.GetInstanceVariable(table) is RubyUserDefined data ? Rgss.RgssTable.FromBytes(data.Data) : new Rgss.RgssTable(size);
            if (ranks.XSize != size) owner.Set(table, RpgFactory.Table(ranks.Resized(size, 1, 1, 3)));
        }
    }

    public static void ResizeStrings(RubyArray list, int maximum)
    {
        if (list.Count > maximum + 1) list.Elements.RemoveRange(maximum + 1, list.Count - maximum - 1);
        while (list.Count <= maximum) list.Elements.Add(list.Count == 0 ? RubyNil.Instance : new RubyString(""));
    }
}
