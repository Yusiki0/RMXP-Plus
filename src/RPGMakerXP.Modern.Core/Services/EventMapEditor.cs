using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Édition transactionnelle des MapXXX.rxdata : chaque mutation est mise en attente et annulable.</summary>
public static class EventMapEditor
{
    private const int MaxUndoSteps = 100;
    private const long MaxUndoBytes = 96L * 1024 * 1024;

    private static readonly Dictionary<string, LinkedList<byte[]>> UndoMaps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Stack<byte[]>> RedoMaps = new(StringComparer.OrdinalIgnoreCase);
    private static (string Path, byte[] Bytes, RubyObject Map)? _readCache;

    public static string MapPath(string root, int mapId) => ProjectStaging.DataPath(root, $"Map{mapId:D3}.rxdata");
    private static bool IsMapFile(string path) => Path.GetFileName(path) is var name && name.StartsWith("Map", StringComparison.OrdinalIgnoreCase) &&
        name.Length > 3 && char.IsDigit(name[3]);

    public static bool HasPendingChanges(string root, int mapId) => ProjectStaging.IsPending(MapPath(root, mapId));
    public static bool HasAnyPendingChanges(string root) => ProjectStaging.PendingFiles(root).Count > 0;
    public static bool CanUndo(string root, int mapId) => UndoMaps.TryGetValue(MapPath(root, mapId), out var s) && s.Count > 0;
    public static bool CanRedo(string root, int mapId) => RedoMaps.TryGetValue(MapPath(root, mapId), out var s) && s.Count > 0;
    public static MapData LoadPendingMap(string root, int mapId, ProjectDatabaseNames? names = null) =>
        RpgMakerDecoder.DecodeMap(ProjectStaging.Read(MapPath(root, mapId)), mapId, names);

    public static bool Undo(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        if (!UndoMaps.TryGetValue(path, out var undo) || undo.Last is not { } last) return false;
        if (!RedoMaps.TryGetValue(path, out var redo)) RedoMaps[path] = redo = new();
        redo.Push(ProjectStaging.Read(path));
        undo.RemoveLast();
        ProjectStaging.Stage(path, last.Value);
        return true;
    }

    public static bool Redo(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        if (!RedoMaps.TryGetValue(path, out var redo) || redo.Count == 0) return false;
        PushUndo(path, ProjectStaging.Read(path));
        ProjectStaging.Stage(path, redo.Pop());
        return true;
    }

    private static void PushUndo(string path, byte[] bytes)
    {
        if (!UndoMaps.TryGetValue(path, out var undo)) UndoMaps[path] = undo = new();
        undo.AddLast(bytes);
        var total = undo.Sum(b => (long)b.Length);
        while (undo.Count > 1 && (undo.Count > MaxUndoSteps || total > MaxUndoBytes))
        {
            total -= undo.First!.Value.Length;
            undo.RemoveFirst();
        }
    }

    public static IReadOnlyList<string> SavePendingMaps(string root)
    {
        var backups = ProjectStaging.Save(root, IsMapFile);
        ForgetHistory(root);
        return backups;
    }

    public static void DiscardPendingMaps(string root)
    {
        ProjectStaging.Discard(root);
        ForgetHistory(root);
    }

    public static void ForgetHistory(string root)
    {
        var prefix = Path.GetFullPath(Path.Combine(root, "Data")) + Path.DirectorySeparatorChar;
        foreach (var path in UndoMaps.Keys.Concat(RedoMaps.Keys).Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Distinct().ToArray())
        {
            UndoMaps.Remove(path);
            RedoMaps.Remove(path);
        }
    }

    // ---- Lecture ----

    /// <summary>Graphe de la carte partagé entre les lectures : ne jamais le modifier.</summary>
    private static RubyObject ReadMap(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        var bytes = ProjectStaging.Read(path);
        if (_readCache is { } cache && cache.Path == path && (ReferenceEquals(cache.Bytes, bytes) || cache.Bytes.AsSpan().SequenceEqual(bytes)))
            return cache.Map;
        var map = RubyMarshalReader.Read(bytes) as RubyObject ?? throw new InvalidDataException(L.T("RPG::Map attendu."));
        _readCache = (path, bytes, map);
        return map;
    }

    private static RubyArray ReadList(string root, int mapId, int eventId, int pageIndex)
    {
        var events = ReadMap(root, mapId).GetInstanceVariable<RubyHash>("events") ?? throw new InvalidDataException(L.T("Table des événements absente."));
        return List(GetEvent(events, eventId), pageIndex);
    }

    public static EventCommandEdit ReadCommand(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var commands = ReadList(root, mapId, eventId, pageIndex);
        return EventCommandList.ToEdit(commands[Command(index, commands)]);
    }
    public static IReadOnlyList<EventCommandEdit> ReadCommands(string root, int mapId, int eventId, int pageIndex) =>
        ReadList(root, mapId, eventId, pageIndex).Elements.Select(EventCommandList.ToEdit).ToArray();
    public static IReadOnlyList<EventCommandEdit> ReadCommandBlock(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var commands = ReadList(root, mapId, eventId, pageIndex);
        return EventCommandList.Copy(commands, Command(index, commands));
    }
    public static string ReadScriptText(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var commands = ReadList(root, mapId, eventId, pageIndex);
        if (index < 0 || index >= commands.Count || EventCommandList.Code(commands[index]) != 355)
            throw new ArgumentOutOfRangeException(nameof(index), L.T("La commande sélectionnée n’est pas le début d’un script."));
        return EventCommandList.ReadText(commands, index);
    }

    /// <summary>Copie indépendante d'un événement, destinée à une fenêtre d'édition ou au presse-papiers.</summary>
    public static RubyObject ReadEvent(string root, int mapId, int eventId) =>
        GetEvent(ReadMap(root, mapId).GetInstanceVariable<RubyHash>("events") ?? new RubyHash(), eventId).DeepClone();
    /// <summary>Copie indépendante de l'objet carte.</summary>
    public static RubyObject ReadMapObject(string root, int mapId) => ReadMap(root, mapId).DeepClone();

    // ---- Événements ----

    private static int NextId(RubyHash events)
    {
        // RMXP réutilise le premier identifiant libre.
        var used = events.Entries.Select(e => e.Key.AsInt()).ToHashSet();
        var id = 1;
        while (used.Contains(id)) id++;
        return id;
    }
    public static int NextEventId(string root, int mapId) => NextId(ReadMap(root, mapId).GetInstanceVariable<RubyHash>("events") ?? new RubyHash());

    public static int CreateEvent(string root, int mapId, string name, int x, int y) => Mutate(root, mapId, (map, events) =>
    {
        ValidatePosition(map, x, y);
        ValidateName(name);
        var id = NextId(events);
        events.Entries.Add(new(new RubyFixnum(id), RpgFactory.Event(id, name, x, y)));
        return id;
    });
    /// <summary>Ajoute ou remplace un événement complet en une seule étape annulable.</summary>
    public static int PutEvent(string root, int mapId, RubyObject source, int? eventId = null) => Mutate(root, mapId, (map, events) =>
    {
        ValidatePosition(map, source.Int("x"), source.Int("y"));
        foreach (var page in source.Arr("pages").Elements) EventCommandList.ValidateStructure(page.Arr("list"));
        var id = eventId ?? NextId(events);
        var ev = source.DeepClone();
        ev.Set("id", id);
        var entry = events.Entries.FindIndex(e => e.Key is RubyFixnum f && f.Value == id);
        if (entry < 0) events.Entries.Add(new(new RubyFixnum(id), ev));
        else events.Entries[entry] = new(events.Entries[entry].Key, ev);
        return id;
    });
    public static void DeleteEvent(string root, int mapId, int eventId) => Mutate(root, mapId, (_, events) =>
    {
        var entry = events.Entries.FindIndex(e => e.Key is RubyFixnum f && f.Value == eventId);
        if (entry < 0) throw new KeyNotFoundException(L.F($"EV{eventId:D3} est introuvable."));
        events.Entries.RemoveAt(entry);
        return 0;
    });
    public static int DuplicateEvent(string root, int mapId, int eventId, int x, int y)
    {
        var copy = ReadEvent(root, mapId, eventId);
        copy.Set("x", x);
        copy.Set("y", y);
        copy.Set("name", copy.Str("name", L.T("Événement")) + L.T(" copie"));
        return PutEvent(root, mapId, copy);
    }
    public static void MoveEvent(string root, int mapId, int eventId, int x, int y) => Mutate(root, mapId, (map, events) =>
    {
        ValidatePosition(map, x, y);
        var ev = GetEvent(events, eventId);
        ev.Set("x", x);
        ev.Set("y", y);
        return 0;
    });

    // ---- Pages ----
    public static void AddPage(string root, int mapId, int eventId) => ChangePages(root, mapId, eventId, pages => pages.Elements.Add(RpgFactory.EventPage()));
    public static void DuplicatePage(string root, int mapId, int eventId, int pageIndex) => ChangePages(root, mapId, eventId, pages => pages.Elements.Insert(Page(pageIndex, pages), pages.Elements[Page(pageIndex, pages)].DeepClone()));
    public static void DeletePage(string root, int mapId, int eventId, int pageIndex) => ChangePages(root, mapId, eventId, pages => { if (pages.Count <= 1) throw new InvalidOperationException(L.T("Un événement doit conserver au moins une page.")); pages.Elements.RemoveAt(Page(pageIndex, pages)); });
    public static void MovePage(string root, int mapId, int eventId, int pageIndex, int destinationIndex) => ChangePages(root, mapId, eventId, pages => { var from = Page(pageIndex, pages); var to = Page(destinationIndex, pages); var p = pages.Elements[from]; pages.Elements.RemoveAt(from); pages.Elements.Insert(to, p); });

    // ---- Commandes ----
    public static void InsertCommand(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit command) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Insert(list, index, command));
    public static void InsertCommandBlock(string root, int mapId, int eventId, int pageIndex, int index, IReadOnlyList<EventCommandEdit> block) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Paste(list, index, block));
    public static void ReplaceCommand(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit command) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Replace(list, Command(index, list), command));
    public static void DeleteCommand(string root, int mapId, int eventId, int pageIndex, int index) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Delete(list, Command(index, list)));
    public static void DuplicateCommand(string root, int mapId, int eventId, int pageIndex, int index) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Paste(list, EventCommandList.BlockEnd(list, Command(index, list)) + 1, EventCommandList.Copy(list, index)));
    public static void MoveCommand(string root, int mapId, int eventId, int pageIndex, int index, int destination) =>
        ChangeCommands(root, mapId, eventId, pageIndex, list => EventCommandList.Move(list, Command(index, list), Command(destination, list)));

    // ---- Carte ----

    /// <summary>Enregistre les tuiles de la carte (un trait de dessin = une étape d'annulation).</summary>
    public static void SetTiles(string root, int mapId, RgssTable tiles) => Mutate(root, mapId, (map, _) =>
    {
        map.InstanceVariables["@data"] = RpgFactory.Table(tiles);
        return 0;
    });

    /// <summary>Modifie les propriétés de la carte ; redimensionne la table de tuiles et retire les événements hors limites.</summary>
    public static int UpdateMap(string root, int mapId, Action<RubyObject> change) => Mutate(root, mapId, (map, events) =>
    {
        int oldWidth = map.Int("width"), oldHeight = map.Int("height");
        change(map);
        int width = map.Int("width"), height = map.Int("height");
        if ((width != oldWidth || height != oldHeight) && (width is < 20 or > 500 || height is < 15 or > 500))
            throw new ArgumentOutOfRangeException(nameof(change), L.T("Une carte RMXP mesure de 20 × 15 à 500 × 500 tuiles."));
        if (map.GetInstanceVariable("data") is RubyUserDefined data)
        {
            var table = RgssTable.FromBytes(data.Data);
            if (table.XSize != width || table.YSize != height)
                map.InstanceVariables["@data"] = RpgFactory.Table(table.Resized(width, height, 3));
        }
        return events.Entries.RemoveAll(e => e.Value.Int("x") >= width || e.Value.Int("y") >= height);
    });

    private static RubyArray List(RubyObject ev, int pageIndex)
    {
        var pages = ev.GetInstanceVariable<RubyArray>("pages") ?? throw new InvalidDataException(L.T("Pages absentes."));
        return (pages[Page(pageIndex, pages)] as RubyObject)?.GetInstanceVariable<RubyArray>("list") ?? throw new InvalidDataException(L.T("Liste de commandes absente."));
    }
    private static void ChangePages(string root, int mapId, int eventId, Action<RubyArray> change) => Mutate(root, mapId, (_, events) =>
    {
        change(GetEvent(events, eventId).GetInstanceVariable<RubyArray>("pages") ?? throw new InvalidDataException(L.T("Pages absentes.")));
        return 0;
    });
    private static void ChangeCommands(string root, int mapId, int eventId, int pageIndex, Action<RubyArray> change) => Mutate(root, mapId, (_, events) =>
    {
        change(List(GetEvent(events, eventId), pageIndex));
        return 0;
    });

    private static T Mutate<T>(string root, int mapId, Func<RubyObject, RubyHash, T> action)
    {
        var path = MapPath(root, mapId);
        var original = ProjectStaging.Read(path);
        var map = RubyMarshalReader.Read(original) as RubyObject ?? throw new InvalidDataException(L.T("RPG::Map attendu."));
        var events = map.GetInstanceVariable<RubyHash>("events") ?? throw new InvalidDataException(L.T("Table des événements absente."));
        var result = action(map, events);
        var bytes = RubyMarshalWriter.Write(map);
        PushUndo(path, original);
        RedoMaps.Remove(path);
        ProjectStaging.Stage(path, bytes);
        return result;
    }

    private static RubyObject GetEvent(RubyHash events, int id) => events[id] as RubyObject ?? throw new KeyNotFoundException(L.F($"EV{id:D3} est introuvable."));
    private static int Page(int oneBased, RubyArray pages) => oneBased is < 1 or > 999 || oneBased > pages.Count ? throw new ArgumentOutOfRangeException(nameof(oneBased)) : oneBased - 1;
    private static int Command(int index, RubyArray commands) => index < 0 || index >= commands.Count ? throw new ArgumentOutOfRangeException(nameof(index)) : index;
    private static void ValidatePosition(RubyObject map, int x, int y)
    {
        if (x < 0 || y < 0 || x >= map.Int("width") || y >= map.Int("height"))
            throw new ArgumentOutOfRangeException(nameof(x), L.T("Position hors limites de la carte."));
    }
    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException(L.T("Le nom de l'événement ne peut pas être vide.")); }
}
