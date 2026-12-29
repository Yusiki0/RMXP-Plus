using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Arborescence des cartes (MapInfos.rxdata) : création, renommage, déplacement, copie et suppression, en attente jusqu'à l'enregistrement.</summary>
public static class MapTreeEditor
{
    private static string InfosPath(string root) => ProjectStaging.DataPath(root, "MapInfos.rxdata");
    private static RubyHash ReadInfos(string root) => ProjectStaging.Exists(InfosPath(root))
        ? RubyMarshalReader.Read(ProjectStaging.Read(InfosPath(root))) as RubyHash ?? throw new InvalidDataException(L.T("MapInfos.rxdata : Hash attendu."))
        : new RubyHash();
    private static void Write(string root, RubyHash infos) => ProjectStaging.Stage(InfosPath(root), RubyMarshalWriter.Write(infos));

    public static List<MapInfo> Load(string root) => RpgMakerDecoder.DecodeMapInfos(RubyMarshalWriter.Write(ReadInfos(root)));

    private static int FreeId(string root, RubyHash infos)
    {
        var used = infos.Entries.Select(e => e.Key.AsInt()).ToHashSet();
        for (var id = 1; id <= 999; id++)
            if (!used.Contains(id) && !ProjectStaging.Exists(EventMapEditor.MapPath(root, id))) return id;
        throw new InvalidOperationException(L.T("Un projet RMXP ne peut pas contenir plus de 999 cartes."));
    }
    private static int NextOrder(RubyHash infos) => infos.Entries.Select(e => e.Value.Int("order")).DefaultIfEmpty(0).Max() + 1;

    /// <summary>Crée une carte ; <paramref name="configure"/> reçoit l'objet RPG::Map avant son enregistrement.</summary>
    public static int Create(string root, int parentId, string name, int tilesetId, int width, int height, Action<RubyObject>? configure = null)
    {
        var infos = ReadInfos(root);
        var id = FreeId(root, infos);
        var map = RpgFactory.Map(width, height, tilesetId);
        configure?.Invoke(map);
        ProjectStaging.Stage(EventMapEditor.MapPath(root, id), RubyMarshalWriter.Write(map));
        infos.Entries.Add(new(new RubyFixnum(id), RpgFactory.MapInfo(name, parentId, NextOrder(infos))));
        if (infos[(long)parentId] is RubyObject parent) parent.Set("expanded", true);
        Renumber(infos);
        Write(root, infos);
        return id;
    }

    public static int Duplicate(string root, int sourceId, int parentId)
    {
        var infos = ReadInfos(root);
        var source = infos[(long)sourceId] as RubyObject ?? throw new KeyNotFoundException(L.F($"Carte {sourceId:D3} introuvable."));
        var id = FreeId(root, infos);
        ProjectStaging.Stage(EventMapEditor.MapPath(root, id), ProjectStaging.Read(EventMapEditor.MapPath(root, sourceId)));
        infos.Entries.Add(new(new RubyFixnum(id), RpgFactory.MapInfo(source.Str("name"), parentId, NextOrder(infos))));
        Renumber(infos);
        Write(root, infos);
        return id;
    }

    public static void Rename(string root, int mapId, string name) => Change(root, mapId, info => info.Set("name", name));

    private static void Change(string root, int mapId, Action<RubyObject> change)
    {
        var infos = ReadInfos(root);
        change(infos[(long)mapId] as RubyObject ?? throw new KeyNotFoundException(L.F($"Carte {mapId:D3} introuvable.")));
        Write(root, infos);
    }

    /// <summary>Déplace une carte sous un nouveau parent, avant <paramref name="beforeId"/> ou en dernière position.</summary>
    public static void Move(string root, int mapId, int newParentId, int? beforeId = null)
    {
        var infos = ReadInfos(root);
        for (var p = newParentId; p != 0; p = infos[(long)p]?.Int("parent_id") ?? 0)
            if (p == mapId) throw new InvalidOperationException(L.T("Une carte ne peut pas être placée dans l’une de ses sous-cartes."));
        var info = infos[(long)mapId] as RubyObject ?? throw new KeyNotFoundException(L.F($"Carte {mapId:D3} introuvable."));
        info.Set("parent_id", newParentId);
        var siblings = Children(infos, newParentId).Where(id => id != mapId).ToList();
        var at = beforeId is { } before ? siblings.IndexOf(before) : -1;
        siblings.Insert(at < 0 ? siblings.Count : at, mapId);
        for (var i = 0; i < siblings.Count; i++) infos[(long)siblings[i]]!.Set("order", 100_000 + i);
        Renumber(infos);
        Write(root, infos);
    }

    /// <summary>Supprime une carte et ses sous-cartes. Renvoie les identifiants supprimés.</summary>
    public static IReadOnlyList<int> Delete(string root, int mapId)
    {
        var infos = ReadInfos(root);
        var removed = new List<int>();
        void Collect(int id) { removed.Add(id); foreach (var child in Children(infos, id)) Collect(child); }
        Collect(mapId);
        foreach (var id in removed) ProjectStaging.StageDelete(EventMapEditor.MapPath(root, id));
        infos.Entries.RemoveAll(e => removed.Contains(e.Key.AsInt()));
        Renumber(infos);
        Write(root, infos);
        return removed;
    }

    private static List<int> Children(RubyHash infos, int parentId) => infos.Entries
        .Where(e => e.Value.Int("parent_id") == parentId).OrderBy(e => e.Value.Int("order")).Select(e => e.Key.AsInt()).ToList();

    // @order suit l'ordre d'affichage : parcours en profondeur, numéroté à partir de 1.
    private static void Renumber(RubyHash infos)
    {
        var order = 0;
        var seen = new HashSet<int>();
        void Visit(int id)
        {
            if (!seen.Add(id)) return;
            var children = Children(infos, id);
            infos[(long)id]!.Set("order", ++order);
            foreach (var child in children) Visit(child);
        }
        foreach (var id in Children(infos, 0)) Visit(id);
        foreach (var entry in infos.Entries.OrderBy(e => e.Value.Int("order")).ToArray()) Visit(entry.Key.AsInt());
    }
}
