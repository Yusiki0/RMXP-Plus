using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Transactional editor for the native MapXXX.rxdata object graph.</summary>
public static class EventMapEditor
{
    private static readonly Dictionary<string, byte[]> PendingMaps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Stack<byte[]>> UndoMaps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Stack<byte[]>> RedoMaps = new(StringComparer.OrdinalIgnoreCase);
    private static string MapPath(string root, int mapId) => Path.GetFullPath(Path.Combine(root, "Data", $"Map{mapId:D3}.rxdata"));
    private static byte[] CurrentBytes(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        return PendingMaps.TryGetValue(path, out var pending) ? pending.ToArray() : File.ReadAllBytes(path);
    }
    public static bool HasPendingChanges(string root, int mapId) => PendingMaps.ContainsKey(MapPath(root, mapId));
    public static bool HasAnyPendingChanges(string root) => PendingMaps.Keys.Any(p => p.StartsWith(Path.GetFullPath(Path.Combine(root, "Data")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    public static MapData LoadPendingMap(string root, int mapId, ProjectDatabaseNames? names = null) => RpgMakerDecoder.DecodeMap(CurrentBytes(root, mapId), mapId, names);
    public static bool Undo(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        if (!UndoMaps.TryGetValue(path, out var stack) || stack.Count == 0) return false;
        if (!RedoMaps.TryGetValue(path, out var redo)) RedoMaps[path] = redo = new Stack<byte[]>();
        redo.Push(CurrentBytes(root, mapId)); PendingMaps[path] = stack.Pop(); return true;
    }
    public static bool Redo(string root, int mapId)
    {
        var path = MapPath(root, mapId);
        if (!RedoMaps.TryGetValue(path, out var stack) || stack.Count == 0) return false;
        if (!UndoMaps.TryGetValue(path, out var undo)) UndoMaps[path] = undo = new Stack<byte[]>();
        undo.Push(CurrentBytes(root, mapId)); PendingMaps[path] = stack.Pop(); return true;
    }
    public static IReadOnlyList<string> SavePendingMaps(string root)
    {
        var prefix = Path.GetFullPath(Path.Combine(root, "Data")) + Path.DirectorySeparatorChar;
        var backups = new List<string>();
        foreach (var pair in PendingMaps.Where(p => p.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            _ = RpgMakerDecoder.DecodeMap(pair.Value, int.Parse(Path.GetFileName(pair.Key).AsSpan(3, 3)));
            backups.Add(AtomicReplace(pair.Key, pair.Value));
            PendingMaps.Remove(pair.Key); UndoMaps.Remove(pair.Key); RedoMaps.Remove(pair.Key);
        }
        return backups;
    }
    public static void DiscardPendingMaps(string root)
    {
        var prefix = Path.GetFullPath(Path.Combine(root, "Data")) + Path.DirectorySeparatorChar;
        foreach (var path in PendingMaps.Keys.Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray()) PendingMaps.Remove(path);
        foreach (var path in UndoMaps.Keys.Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray()) UndoMaps.Remove(path);
        foreach (var path in RedoMaps.Keys.Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray()) RedoMaps.Remove(path);
    }

    /// <summary>Reads a command without flattening its native parameter graph; intended for parameter editors.</summary>
    public static EventCommandEdit ReadCommand(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var path = Path.Combine(root, "Data", $"Map{mapId:D3}.rxdata");
        var map = RubyMarshalReader.Read(CurrentBytes(root, mapId)) as RubyObject ?? throw new InvalidDataException("RPG::Map attendu.");
        var events = map.GetInstanceVariable<RubyHash>("events") ?? throw new InvalidDataException("Table des événements absente.");
        var pages = GetEvent(events, eventId).GetInstanceVariable<RubyArray>("pages") ?? throw new InvalidDataException("Pages absentes.");
        var commands = (pages.Elements[Page(pageIndex, pages)] as RubyObject)?.GetInstanceVariable<RubyArray>("list") ?? throw new InvalidDataException("Liste de commandes absente.");
        var command = commands.Elements[Command(index, commands)] as RubyObject ?? throw new InvalidDataException("Commande invalide.");
        return new EventCommandEdit { Code = (int)(command.GetInstanceVariable<RubyFixnum>("code")?.Value ?? 0), Indent = (int)(command.GetInstanceVariable<RubyFixnum>("indent")?.Value ?? 0), Parameters = (command.GetInstanceVariable<RubyArray>("parameters")?.Elements ?? []).Select(Clone).ToArray() };
    }
    public static string ReadScriptText(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var commands = ReadCommands(root, mapId, eventId, pageIndex);
        if (index < 0 || index >= commands.Count || commands[index].Code != 355)
            throw new ArgumentOutOfRangeException(nameof(index), "La commande sélectionnée n’est pas le début d’un script.");
        var lines = new List<string> { GetScriptLine(commands[index]) };
        for (var lineIndex = index + 1; lineIndex < commands.Count && commands[lineIndex].Code == 655; lineIndex++)
            lines.Add(GetScriptLine(commands[lineIndex]));
        return string.Join("\n", lines);
    }
    public static IReadOnlyList<EventCommandEdit> ReadCommands(string root, int mapId, int eventId, int pageIndex)
    {
        var result = new List<EventCommandEdit>();
        for (var index = 0; ; index++)
        {
            try { result.Add(ReadCommand(root, mapId, eventId, pageIndex, index)); }
            catch (ArgumentOutOfRangeException) { return result; }
        }
    }
    public static IReadOnlyList<EventCommandEdit> ReadCommandBlock(string root, int mapId, int eventId, int pageIndex, int index)
    {
        var commands = ReadCommands(root, mapId, eventId, pageIndex);
        if (index < 0 || index >= commands.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var endIndex = GetCommandBlockEnd(commands, index);
        return commands.Skip(index).Take(endIndex - index + 1).ToArray();
    }
    public static int CreateEvent(string root, int mapId, string name, int x, int y) => Mutate(root, mapId, (map, events) =>
    {
        ValidatePosition(map, x, y); ValidateName(name);
        var id = events.Entries.Select(e => e.Key).OfType<RubyFixnum>().Select(k => (int)k.Value).DefaultIfEmpty(0).Max() + 1;
        var ev = new RubyObject("RPG::Event");
        ev.InstanceVariables["@id"] = new RubyFixnum(id); ev.InstanceVariables["@name"] = new RubyString(name);
        ev.InstanceVariables["@x"] = new RubyFixnum(x); ev.InstanceVariables["@y"] = new RubyFixnum(y);
        var pages = new RubyArray(); pages.Elements.Add(CreatePage()); ev.InstanceVariables["@pages"] = pages;
        events.Entries.Add(new(new RubyFixnum(id), ev)); return id;
    });

    public static void DeleteEvent(string root, int mapId, int eventId) => Mutate(root, mapId, (map, events) =>
    {
        var entry = events.Entries.FindIndex(e => e.Key is RubyFixnum f && f.Value == eventId);
        if (entry < 0) throw new KeyNotFoundException($"EV{eventId:D3} est introuvable."); events.Entries.RemoveAt(entry); return 0;
    });
    public static int DuplicateEvent(string root, int mapId, int eventId, int x, int y) => Mutate(root, mapId, (map, events) =>
    {
        ValidatePosition(map, x, y); var source = GetEvent(events, eventId); var id = events.Entries.Select(e => e.Key).OfType<RubyFixnum>().Select(k => (int)k.Value).DefaultIfEmpty(0).Max() + 1;
        var clone = (RubyObject)Clone(source); clone.InstanceVariables["@id"] = new RubyFixnum(id); clone.InstanceVariables["@x"] = new RubyFixnum(x); clone.InstanceVariables["@y"] = new RubyFixnum(y);
        clone.InstanceVariables["@name"] = new RubyString((source.GetInstanceVariable<RubyString>("name")?.Text ?? "Événement") + " copie"); events.Entries.Add(new(new RubyFixnum(id), clone)); return id;
    });
    public static void MoveEvent(string root, int mapId, int eventId, int x, int y) => Mutate(root, mapId, (map, events) => { ValidatePosition(map, x, y); var ev = GetEvent(events, eventId); ev.InstanceVariables["@x"] = new RubyFixnum(x); ev.InstanceVariables["@y"] = new RubyFixnum(y); return 0; });
    public static void AddPage(string root, int mapId, int eventId) => ChangePages(root, mapId, eventId, pages => pages.Elements.Add(CreatePage()));
    public static void DuplicatePage(string root, int mapId, int eventId, int pageIndex) => ChangePages(root, mapId, eventId, pages => pages.Elements.Insert(Page(pageIndex, pages), Clone(pages.Elements[Page(pageIndex, pages)])));
    public static void DeletePage(string root, int mapId, int eventId, int pageIndex) => ChangePages(root, mapId, eventId, pages => { if (pages.Count <= 1) throw new InvalidOperationException("Un événement doit conserver au moins une page."); pages.Elements.RemoveAt(Page(pageIndex, pages)); });
    public static void MovePage(string root, int mapId, int eventId, int pageIndex, int destinationIndex) => ChangePages(root, mapId, eventId, pages => { var from = Page(pageIndex, pages); var to = Page(destinationIndex, pages); var p = pages.Elements[from]; pages.Elements.RemoveAt(from); pages.Elements.Insert(to, p); });
    public static void InsertCommand(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit command) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        ValidateCommand(command);
        if (index < 0 || index > commands.Count) throw new ArgumentOutOfRangeException(nameof(index));
        InsertCommandBlock(commands, index, command);
        if (command.Code == 209)
            InsertMoveRouteContinuations(commands, index + 1, command);
        ValidateStructure(commands);
    });
    public static void InsertCommandBlock(string root, int mapId, int eventId, int pageIndex, int index, IReadOnlyList<EventCommandEdit> block) =>
        ChangeCommands(root, mapId, eventId, pageIndex, commands =>
        {
            if (block.Count == 0 || index < 0 || index > commands.Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            foreach (var command in block)
                ValidateCommand(command);
            commands.Elements.InsertRange(index, block.Select(ToRuby));
            ValidateStructure(commands);
        });
    /// <summary>Creates a complete native if/end pair. Child commands can then be inserted at <paramref name="index"/> + 1 with indentation + 1.</summary>
    public static void InsertConditionalBlock(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit condition)
    {
        if (condition.Code != 111) throw new ArgumentException("Une condition doit utiliser le code RMXP 111.", nameof(condition));
        ChangeCommands(root, mapId, eventId, pageIndex, commands =>
        {
            ValidateCommand(condition); if (index < 0 || index > commands.Count) throw new ArgumentOutOfRangeException(nameof(index));
            commands.Elements.Insert(index, ToRuby(condition)); commands.Elements.Insert(index + 1, ToRuby(new EventCommandEdit { Code = 412, Indent = condition.Indent })); ValidateStructure(commands);
        });
    }
    /// <summary>Creates a native choices command and its branch markers without serializing editor placeholders.</summary>
    public static void InsertChoicesBlock(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit choices)
    {
        if (choices.Code != 102 || choices.Parameters.Count == 0 || choices.Parameters[0] is not RubyArray options)
            throw new ArgumentException("Un bloc de choix doit utiliser le code RMXP 102 avec une liste de choix.", nameof(choices));
        ChangeCommands(root, mapId, eventId, pageIndex, commands =>
        {
            ValidateCommand(choices);
            if (index < 0 || index > commands.Count) throw new ArgumentOutOfRangeException(nameof(index));
            commands.Elements.Insert(index, ToRuby(choices));
            var branchIndent = choices.Indent;
            var offset = 1;
            for (var optionIndex = 0; optionIndex < options.Count; optionIndex++)
            {
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit
                {
                    Code = 402,
                    Indent = branchIndent,
                    Parameters = [new RubyFixnum(optionIndex), Clone(options[optionIndex])]
                }));
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit
                {
                    Code = 0,
                    Indent = branchIndent + 1
                }));
            }
            var cancelType = choices.Parameters.Count > 1 && choices.Parameters[1] is RubyFixnum cancel
                ? cancel.Value
                : 0;
            if (cancelType == 5)
            {
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit { Code = 403, Indent = branchIndent }));
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit { Code = 0, Indent = branchIndent + 1 }));
            }
            commands.Elements.Insert(index + offset, ToRuby(new EventCommandEdit { Code = 404, Indent = choices.Indent }));
            ValidateStructure(commands);
        });
    }
    /// <summary>Creates a battle command with the result branches enabled by its parameters.</summary>
    public static void InsertBattleBlock(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit battle)
    {
        if (battle.Code != 301)
            throw new ArgumentException("Un bloc de combat doit utiliser le code RMXP 301.", nameof(battle));
        ChangeCommands(root, mapId, eventId, pageIndex, commands =>
        {
            ValidateCommand(battle);
            if (index < 0 || index > commands.Count) throw new ArgumentOutOfRangeException(nameof(index));
            commands.Elements.Insert(index, ToRuby(battle));
            var branchIndent = battle.Indent + 1;
            var offset = 1;
            commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit { Code = 601, Indent = branchIndent }));
            if (IsEnabled(battle.Parameters, 2))
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit { Code = 602, Indent = branchIndent }));
            if (IsEnabled(battle.Parameters, 3))
                commands.Elements.Insert(index + offset++, ToRuby(new EventCommandEdit { Code = 603, Indent = branchIndent }));
            commands.Elements.Insert(index + offset, ToRuby(new EventCommandEdit { Code = 604, Indent = battle.Indent }));
            ValidateStructure(commands);
        });
    }
    /// <summary>Creates a complete native loop/repeat pair (112/413).</summary>
    public static void InsertLoopBlock(string root, int mapId, int eventId, int pageIndex, int index, int indent = 0) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        if (index < 0 || index > commands.Count || indent < 0) throw new ArgumentOutOfRangeException(nameof(index));
        commands.Elements.Insert(index, ToRuby(new EventCommandEdit { Code = 112, Indent = indent })); commands.Elements.Insert(index + 1, ToRuby(new EventCommandEdit { Code = 413, Indent = indent })); ValidateStructure(commands);
    });
    /// <summary>Replaces only the 401 text continuations after a native RMXP 101 message header.</summary>
    public static void ReplaceMessageText(string root, int mapId, int eventId, int pageIndex, int index, string text) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        var commandIndex = Command(index, commands);
        if (GetCode(commands.Elements[commandIndex]) != 101)
            throw new InvalidOperationException("La commande sélectionnée n’est pas un début de message (101).");

        var insertAt = commandIndex + 1;
        while (insertAt < commands.Elements.Count && GetCode(commands.Elements[insertAt]) == 401)
            commands.Elements.RemoveAt(insertAt);

        var lines = (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        // RMXP représente le texte par une ou plusieurs commandes 401 ; même une ligne unique doit être conservée.
        foreach (var line in lines)
        {
            commands.Elements.Insert(insertAt++, ToRuby(new EventCommandEdit
            {
                Code = 401,
                Indent = (int)(((RubyObject)commands.Elements[commandIndex]).GetInstanceVariable<RubyFixnum>("indent")?.Value ?? 0),
                Parameters = [new RubyString(line)]
            }));
        }
        ValidateStructure(commands);
    });

    public static void ReplaceCommand(string root, int mapId, int eventId, int pageIndex, int index, EventCommandEdit command) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        ValidateCommand(command);
        var commandIndex = Command(index, commands);
        if (GetCode(commands.Elements[commandIndex]) == 509)
            throw new InvalidOperationException("Les étapes d’une route se modifient depuis la commande Déplacer.");
        if (command.Code == 102 && GetCode(commands.Elements[commandIndex]) == 102)
            ReplaceChoicesBlock(commands, commandIndex, command);
        else
        {
            var wasScript = GetCode(commands.Elements[commandIndex]) == 355;
            var wasMoveRoute = GetCode(commands.Elements[commandIndex]) == 209;
            if (wasMoveRoute || command.Code == 209)
                RemoveMoveRouteContinuations(commands, commandIndex + 1);
            if (wasScript)
                RemoveScriptContinuations(commands, commandIndex + 1);
            commands.Elements.RemoveAt(commandIndex);
            InsertCommandBlock(commands, commandIndex, command);
            if (command.Code == 209)
                InsertMoveRouteContinuations(commands, commandIndex + 1, command);
        }
        ValidateStructure(commands);
    });
    public static void DeleteCommand(string root, int mapId, int eventId, int pageIndex, int index) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        var commandIndex = Command(index, commands);
        var endIndex = GetCommandBlockEnd(commands, commandIndex);
        commands.Elements.RemoveRange(commandIndex, endIndex - commandIndex + 1);
        ValidateStructure(commands);
    });
    public static void DuplicateCommand(string root, int mapId, int eventId, int pageIndex, int index) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        var commandIndex = Command(index, commands);
        var endIndex = GetCommandBlockEnd(commands, commandIndex);
        var copies = commands.Elements
            .GetRange(commandIndex, endIndex - commandIndex + 1)
            .Select(Clone)
            .ToArray();
        commands.Elements.InsertRange(endIndex + 1, copies);
        ValidateStructure(commands);
    });
    public static void MoveCommand(string root, int mapId, int eventId, int pageIndex, int index, int destination) => ChangeCommands(root, mapId, eventId, pageIndex, commands =>
    {
        var from = Command(index, commands);
        var to = Command(destination, commands);
        if (GetCode(commands.Elements[from]) == 509 || GetCode(commands.Elements[to]) == 509)
            throw new InvalidOperationException("Une étape de déplacement ne peut être réordonnée qu’avec sa commande Déplacer.");
        if (from == to) return;

        var fromEnd = GetCommandBlockEnd(commands, from);
        var toEnd = GetCommandBlockEnd(commands, to);
        var moved = commands.Elements.GetRange(from, fromEnd - from + 1);
        commands.Elements.RemoveRange(from, moved.Count);
        var insertionIndex = to > from ? toEnd + 1 - moved.Count : to;
        commands.Elements.InsertRange(insertionIndex, moved);
        ValidateStructure(commands);
    });

    private static void ChangePages(string root, int mapId, int eventId, Action<RubyArray> change) => Mutate(root, mapId, (_, events) => { var pages = GetEvent(events, eventId).GetInstanceVariable<RubyArray>("pages") ?? throw new InvalidDataException("Pages absentes."); change(pages); return 0; });
    private static void ChangeCommands(string root, int mapId, int eventId, int pageIndex, Action<RubyArray> change) => ChangePages(root, mapId, eventId, pages => { var page = pages.Elements[Page(pageIndex, pages)] as RubyObject ?? throw new InvalidDataException("Page invalide."); var commands = page.GetInstanceVariable<RubyArray>("list") ?? throw new InvalidDataException("Liste de commandes absente."); change(commands); });
    private static T Mutate<T>(string root, int mapId, Func<RubyObject, RubyHash, T> action)
    {
        var path = MapPath(root, mapId);
        var original = CurrentBytes(root, mapId);
        var map = RubyMarshalReader.Read(original) as RubyObject ?? throw new InvalidDataException("RPG::Map attendu.");
        var events = map.GetInstanceVariable<RubyHash>("events") ?? throw new InvalidDataException("Table des événements absente.");
        var result = action(map, events);
        var bytes = RubyMarshalWriter.Write(map);
        _ = RpgMakerDecoder.DecodeMap(bytes, mapId);
        if (!UndoMaps.TryGetValue(path, out var undo)) UndoMaps[path] = undo = new Stack<byte[]>();
        undo.Push(original);
        if (undo.Count > 100) { var retained = undo.Take(100).Reverse().ToArray(); undo.Clear(); foreach (var item in retained) undo.Push(item); }
        RedoMaps.Remove(path);
        PendingMaps[path] = bytes;
        return result;
    }
    private static string AtomicReplace(string path, byte[] bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var backup = path + "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
        try { File.WriteAllBytes(temp, bytes); File.Replace(temp, path, backup); return backup; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static RubyObject GetEvent(RubyHash events, int id) => events[id] as RubyObject ?? throw new KeyNotFoundException($"EV{id:D3} est introuvable.");
    private static int Page(int oneBased, RubyArray pages) => oneBased is < 1 or > 999 || oneBased > pages.Count ? throw new ArgumentOutOfRangeException(nameof(oneBased)) : oneBased - 1;
    private static int Command(int index, RubyArray commands) => index is < 0 || index >= commands.Count ? throw new ArgumentOutOfRangeException(nameof(index)) : index;
    private static void ValidatePosition(RubyObject map, int x, int y) { var width = (int)(map.GetInstanceVariable<RubyFixnum>("width")?.Value ?? 0); var height = (int)(map.GetInstanceVariable<RubyFixnum>("height")?.Value ?? 0); if (x < 0 || y < 0 || x >= width || y >= height) throw new ArgumentOutOfRangeException(nameof(x), "Position hors limites de la carte."); }
    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Le nom de l'événement ne peut pas être vide."); }
    private static void ValidateCommand(EventCommandEdit command) { var issue = EventCommandRegistry.Validate(command); if (issue != null) throw new ArgumentException(issue, nameof(command)); }
    private static int GetCode(RubyValue value) =>
        value is RubyObject command
            ? (int)(command.GetInstanceVariable<RubyFixnum>("code")?.Value ?? -1)
            : -1;

    private static int GetIndent(RubyValue value) =>
        value is RubyObject command
            ? (int)(command.GetInstanceVariable<RubyFixnum>("indent")?.Value ?? -1)
            : -1;

    private static RubyArray GetParameters(RubyValue value) =>
        value is RubyObject command
            ? command.GetInstanceVariable<RubyArray>("parameters") ?? new RubyArray()
            : new RubyArray();

    private static int GetCommandBlockEnd(RubyArray commands, int commandIndex)
    {
        if (GetCode(commands.Elements[commandIndex]) == 509)
            throw new InvalidOperationException("Les étapes d’une route se modifient depuis la commande Déplacer.");

        var endIndex = commandIndex;
        var code = GetCode(commands.Elements[commandIndex]);
        if (code == 209)
        {
            while (endIndex + 1 < commands.Count && GetCode(commands.Elements[endIndex + 1]) == 509)
                endIndex++;
        }
        else if (code is 101 or 108 or 355)
        {
            var continuationCode = code switch { 101 => 401, 108 => 408, _ => 655 };
            while (endIndex + 1 < commands.Count && GetCode(commands.Elements[endIndex + 1]) == continuationCode)
                endIndex++;
        }
        else
        {
            var endCode = code switch { 102 => 404, 111 => 412, 112 => 413, 301 => 604, _ => -1 };
            if (endCode >= 0)
            {
                var indent = GetIndent(commands.Elements[commandIndex]);
                for (var i = commandIndex + 1; i < commands.Count; i++)
                {
                    if (GetCode(commands.Elements[i]) == endCode && GetIndent(commands.Elements[i]) == indent)
                    {
                        endIndex = i;
                        break;
                    }
                }
                if (endIndex == commandIndex)
                    throw new InvalidDataException($"Le bloc de commande {code} est incomplet.");
            }
        }
        return endIndex;
    }

    private static int GetCommandBlockEnd(IReadOnlyList<EventCommandEdit> commands, int commandIndex)
    {
        var code = commands[commandIndex].Code;
        var endIndex = commandIndex;
        if (code == 209)
        {
            while (endIndex + 1 < commands.Count && commands[endIndex + 1].Code == 509)
                endIndex++;
        }
        else if (code is 101 or 108 or 355)
        {
            var continuationCode = code switch { 101 => 401, 108 => 408, _ => 655 };
            while (endIndex + 1 < commands.Count && commands[endIndex + 1].Code == continuationCode)
                endIndex++;
        }
        else
        {
            var endCode = code switch { 102 => 404, 111 => 412, 112 => 413, 301 => 604, _ => -1 };
            if (endCode >= 0)
            {
                var indent = commands[commandIndex].Indent;
                for (var i = commandIndex + 1; i < commands.Count; i++)
                {
                    if (commands[i].Code == endCode && commands[i].Indent == indent)
                    {
                        endIndex = i;
                        break;
                    }
                }
                if (endIndex == commandIndex)
                    throw new InvalidDataException($"Le bloc de commande {code} est incomplet.");
            }
        }
        return endIndex;
    }

    private static string GetScriptLine(EventCommandEdit command) =>
        command.Parameters.FirstOrDefault() is RubyString text ? text.Text : string.Empty;

    private static void InsertCommandBlock(RubyArray commands, int index, EventCommandEdit command)
    {
        if (command.Code == 101)
        {
            // Un nouveau message doit toujours posséder au moins une ligne 401,
            // même vide, sinon il apparaît comme un en-tête sans texte dans RMXP.
            commands.Elements.Insert(index, ToRuby(command));
            commands.Elements.Insert(index + 1, ToRuby(new EventCommandEdit
            {
                Code = 401,
                Indent = command.Indent,
                Parameters = [new RubyString(string.Empty)]
            }));
            return;
        }

        if (command.Code != 355)
        {
            commands.Elements.Insert(index, ToRuby(command));
            return;
        }

        var scriptText = command.Parameters.FirstOrDefault() is RubyString script ? script.Text : string.Empty;
        var lines = scriptText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var parameters = command.Parameters.ToArray();
            var lineText = new RubyString(lines[lineIndex]);
            if (command.Parameters.FirstOrDefault() is RubyString originalText)
                foreach (var instanceVariable in originalText.InstanceVariables)
                    lineText.InstanceVariables[instanceVariable.Key] = Clone(instanceVariable.Value);
            if (parameters.Length == 0)
                parameters = [lineText];
            else
                parameters[0] = lineText;
            commands.Elements.Insert(index + lineIndex, ToRuby(command with
            {
                Code = lineIndex == 0 ? 355 : 655,
                Parameters = parameters
            }));
        }
    }

    private static void RemoveScriptContinuations(RubyArray commands, int index)
    {
        while (index < commands.Count && GetCode(commands.Elements[index]) == 655)
            commands.Elements.RemoveAt(index);
    }

    private static void RemoveMoveRouteContinuations(RubyArray commands, int index)
    {
        while (index < commands.Count && GetCode(commands.Elements[index]) == 509)
            commands.Elements.RemoveAt(index);
    }

    private static void InsertMoveRouteContinuations(RubyArray commands, int index, EventCommandEdit moveRoute)
    {
        if (moveRoute.Parameters.ElementAtOrDefault(1) is not RubyObject route ||
            route.GetInstanceVariable<RubyArray>("@list") is not { } routeCommands)
            return;

        var count = routeCommands.Count;
        if (count > 0 && routeCommands[^1] is RubyObject lastCommand &&
            lastCommand.GetInstanceVariable<RubyFixnum>("@code")?.Value == 0)
            count--;

        var continuations = new List<RubyValue>(count);
        for (var routeIndex = 0; routeIndex < count; routeIndex++)
        {
            var moveCommand = routeCommands[routeIndex];
            var continuation = new EventCommandEdit
            {
                Code = 509,
                Indent = moveRoute.Indent,
                Parameters = [Clone(moveCommand)]
            };
            continuations.Add(ToRuby(continuation));
        }
        commands.Elements.InsertRange(index, continuations);
    }

    private static void ReplaceChoicesBlock(RubyArray commands, int commandIndex, EventCommandEdit replacement)
    {
        var indent = GetIndent(commands.Elements[commandIndex]);
        var branchIndent = indent;
        var endIndex = -1;
        var choiceMarkers = new List<int>();
        var cancelMarker = -1;

        for (var i = commandIndex + 1; i < commands.Count; i++)
        {
            var code = GetCode(commands.Elements[i]);
            var markerIndent = GetIndent(commands.Elements[i]);
            if (code == 404 && markerIndent == indent)
            {
                endIndex = i;
                break;
            }
            if (markerIndent != branchIndent)
                continue;
            if (code == 402)
                choiceMarkers.Add(i);
            else if (code == 403)
                cancelMarker = i;
        }

        if (endIndex < 0)
            throw new InvalidDataException("Le bloc de choix ne possède pas de marqueur de fin.");

        for (var i = endIndex - 1; i > commandIndex; i--)
        {
            if (GetCode(commands.Elements[i]) != 0 ||
                GetIndent(commands.Elements[i]) != branchIndent + 1 ||
                GetParameters(commands.Elements[i]).Count != 0)
                continue;
            commands.Elements.RemoveAt(i);
            endIndex--;
        }

        choiceMarkers.Clear();
        cancelMarker = -1;
        for (var i = commandIndex + 1; i < endIndex; i++)
        {
            if (GetIndent(commands.Elements[i]) != branchIndent)
                continue;
            if (GetCode(commands.Elements[i]) == 402)
                choiceMarkers.Add(i);
            else if (GetCode(commands.Elements[i]) == 403)
                cancelMarker = i;
        }

        var choices = (RubyArray)replacement.Parameters[0];
        var cancelType = ((RubyFixnum)replacement.Parameters[1]).Value;
        commands.Elements[commandIndex] = ToRuby(replacement);

        var retainedCount = Math.Min(choiceMarkers.Count, choices.Count);
        for (var i = 0; i < retainedCount; i++)
        {
            var marker = new EventCommandEdit
            {
                Code = 402,
                Indent = branchIndent,
                Parameters = [new RubyFixnum(i), choices[i]]
            };
            commands.Elements[choiceMarkers[i]] = ToRuby(marker);
        }

        for (var i = choiceMarkers.Count - 1; i >= choices.Count; i--)
        {
            var markerIndex = choiceMarkers[i];
            var nextMarkerIndex = FindNextChoiceMarker(commands, markerIndex + 1, endIndex, branchIndent);
            if (!IsEmptyChoiceBranch(commands, markerIndex + 1, nextMarkerIndex, branchIndent + 1))
                throw new InvalidOperationException("Impossible de supprimer un choix qui contient des commandes. Supprimez ou déplacez d’abord ces commandes.");
            var removedCount = nextMarkerIndex - markerIndex;
            commands.Elements.RemoveRange(markerIndex, removedCount);
            if (cancelMarker > markerIndex) cancelMarker -= removedCount;
            endIndex -= removedCount;
        }

        for (var i = retainedCount; i < choices.Count; i++)
        {
            var insertionIndex = cancelMarker >= 0 ? cancelMarker : endIndex;
            commands.Elements.Insert(insertionIndex, ToRuby(new EventCommandEdit
            {
                Code = 402,
                Indent = branchIndent,
                Parameters = [new RubyFixnum(i), choices[i]]
            }));
            if (cancelMarker >= 0) cancelMarker++;
            endIndex++;
        }

        if (cancelType != 5 && cancelMarker >= 0)
        {
            var nextMarkerIndex = FindNextChoiceMarker(commands, cancelMarker + 1, endIndex, branchIndent);
            if (!IsEmptyChoiceBranch(commands, cancelMarker + 1, nextMarkerIndex, branchIndent + 1))
                throw new InvalidOperationException("Impossible de désactiver l’annulation tant que sa branche contient des commandes.");
            var removedCount = nextMarkerIndex - cancelMarker;
            commands.Elements.RemoveRange(cancelMarker, removedCount);
            endIndex -= removedCount;
        }
        else if (cancelType == 5 && cancelMarker < 0)
        {
            commands.Elements.Insert(endIndex, ToRuby(new EventCommandEdit { Code = 403, Indent = branchIndent }));
            endIndex++;
        }

        InsertChoiceBranchInsertionSlots(commands, commandIndex, endIndex, branchIndent);
    }

    private static void InsertChoiceBranchInsertionSlots(RubyArray commands, int commandIndex, int endIndex, int branchIndent)
    {
        for (var index = endIndex - 1; index > commandIndex; index--)
        {
            if (GetIndent(commands.Elements[index]) != branchIndent ||
                GetCode(commands.Elements[index]) is not (402 or 403))
                continue;

            var nextMarker = FindNextChoiceMarker(commands, index + 1, endIndex, branchIndent);
            commands.Elements.Insert(nextMarker, ToRuby(new EventCommandEdit
            {
                Code = 0,
                Indent = branchIndent + 1
            }));
            endIndex++;
        }
    }

    private static bool IsEmptyChoiceBranch(RubyArray commands, int startIndex, int endIndex, int placeholderIndent)
    {
        for (var index = startIndex; index < endIndex; index++)
        {
            if (GetCode(commands.Elements[index]) != 0 ||
                GetIndent(commands.Elements[index]) != placeholderIndent ||
                GetParameters(commands.Elements[index]).Count != 0)
                return false;
        }
        return true;
    }

    private static int FindNextChoiceMarker(RubyArray commands, int startIndex, int endIndex, int branchIndent)
    {
        for (var i = startIndex; i <= endIndex && i < commands.Count; i++)
        {
            var code = GetCode(commands.Elements[i]);
            if ((code == 404 && GetIndent(commands.Elements[i]) == branchIndent) ||
                (GetIndent(commands.Elements[i]) == branchIndent && code is 402 or 403))
                return i;
        }
        return endIndex;
    }

    private static bool IsEnabled(IReadOnlyList<RubyValue> parameters, int index) =>
        parameters.Count > index && parameters[index] switch
        {
            RubyBool boolean => boolean.Value,
            RubyFixnum number => number.Value != 0,
            _ => false
        };
    private static RubyObject ToRuby(EventCommandEdit e) { var c = new RubyObject("RPG::EventCommand"); c.InstanceVariables["@code"] = new RubyFixnum(e.Code); c.InstanceVariables["@indent"] = new RubyFixnum(e.Indent); var p = new RubyArray(); p.Elements.AddRange(e.Parameters.Select(Clone)); c.InstanceVariables["@parameters"] = p; return c; }
    private static RubyObject CreatePage() { var condition = new RubyObject("RPG::Event::Page::Condition"); condition.InstanceVariables["@switch1_valid"] = RubyBool.False; condition.InstanceVariables["@switch1_id"] = new RubyFixnum(1); condition.InstanceVariables["@switch2_valid"] = RubyBool.False; condition.InstanceVariables["@switch2_id"] = new RubyFixnum(1); condition.InstanceVariables["@variable_valid"] = RubyBool.False; condition.InstanceVariables["@variable_id"] = new RubyFixnum(1); condition.InstanceVariables["@variable_value"] = new RubyFixnum(0); condition.InstanceVariables["@self_switch_valid"] = RubyBool.False; condition.InstanceVariables["@self_switch_ch"] = new RubyString("A"); var graphic = new RubyObject("RPG::Event::Page::Graphic"); foreach (var (n,v) in new[]{("tile_id",0),("character_hue",0),("direction",2),("pattern",0),("opacity",255),("blend_type",0)}) graphic.InstanceVariables["@"+n]=new RubyFixnum(v); graphic.InstanceVariables["@character_name"] = new RubyString(""); var page = new RubyObject("RPG::Event::Page"); page.InstanceVariables["@condition"] = condition; page.InstanceVariables["@graphic"] = graphic; foreach(var (n,v) in new[]{("move_type",0),("move_speed",3),("move_frequency",3),("trigger",0)}) page.InstanceVariables["@"+n]=new RubyFixnum(v); page.InstanceVariables["@walk_anime"]=RubyBool.True; page.InstanceVariables["@step_anime"]=RubyBool.False; page.InstanceVariables["@direction_fix"]=RubyBool.False; page.InstanceVariables["@through"]=RubyBool.False; page.InstanceVariables["@always_on_top"]=RubyBool.False; var list = new RubyArray(); list.Elements.Add(ToRuby(new EventCommandEdit { Code = 0, Indent = 0, Parameters = [] })); page.InstanceVariables["@list"] = list; return page; }
    private static void ValidateStructure(RubyArray commands) { var stack = new Stack<(int Code,int Indent)>(); foreach(var value in commands.Elements) { if(value is not RubyObject c) throw new InvalidDataException("Une commande doit être un RPG::EventCommand."); var code=(int)(c.GetInstanceVariable<RubyFixnum>("code")?.Value??-1); var indent=(int)(c.GetInstanceVariable<RubyFixnum>("indent")?.Value??-1); if(indent<0) throw new InvalidDataException("Indentation négative."); if(code is 111 or 112) stack.Push((code,indent)); else if(code==411 && (stack.Count==0 || stack.Peek().Code!=111 || stack.Peek().Indent!=indent)) throw new InvalidDataException("Sinon sans condition correspondante."); else if(code==412 && (stack.Count==0 || stack.Peek().Code!=111 || stack.Pop().Indent!=indent)) throw new InvalidDataException("Fin de condition incohérente."); else if(code==413 && (stack.Count==0 || stack.Peek().Code!=112 || stack.Pop().Indent!=indent)) throw new InvalidDataException("Fin de boucle incohérente."); } if(stack.Count>0) throw new InvalidDataException("Structure de contrôle incomplète."); }
    private static RubyValue Clone(RubyValue value)
    {
        RubyValue copy = value switch
        {
            RubyNil => RubyNil.Instance, RubyBool boolean => boolean.Value ? RubyBool.True : RubyBool.False,
            RubyFixnum number => new RubyFixnum(number.Value), RubyFloat number => new RubyFloat(number.Value, number.RawString),
            RubyBignum big => new RubyBignum(big.ValueText) { Sign = big.Sign, RawBytes = big.RawBytes.ToArray() },
            RubySymbol symbol => new RubySymbol(symbol.Name), RubyString text => new RubyString(text.RawBytes.ToArray()),
            RubyArray => new RubyArray(), RubyHash hash => new RubyHash { DefaultValue = hash.DefaultValue is null ? null : Clone(hash.DefaultValue) },
            RubyObject obj => new RubyObject(obj.ClassName), RubyStruct structure => new RubyStruct(structure.StructName),
            RubyUserDefined userDefined => new RubyUserDefined(userDefined.ClassName, userDefined.Data.ToArray()),
            RubyUserMarshal userMarshal => new RubyUserMarshal(userMarshal.ClassName, Clone(userMarshal.Data)),
            RubyClassOrModule rubyClass => new RubyClassOrModule(rubyClass.Tag, rubyClass.Name), _ => throw new NotSupportedException(value.GetType().Name)
        };
        foreach (var pair in value.InstanceVariables) copy.InstanceVariables[pair.Key] = Clone(pair.Value);
        if (value is RubyArray sourceArray && copy is RubyArray targetArray) targetArray.Elements.AddRange(sourceArray.Elements.Select(Clone));
        if (value is RubyHash sourceHash && copy is RubyHash targetHash) targetHash.Entries.AddRange(sourceHash.Entries.Select(entry => new KeyValuePair<RubyValue, RubyValue>(Clone(entry.Key), Clone(entry.Value))));
        if (value is RubyStruct sourceStruct && copy is RubyStruct targetStruct) foreach (var pair in sourceStruct.Members) targetStruct.Members[pair.Key] = Clone(pair.Value);
        return copy;
    }
}
