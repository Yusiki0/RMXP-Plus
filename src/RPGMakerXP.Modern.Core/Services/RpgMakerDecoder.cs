using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public static class RpgMakerDecoder
{
    public static List<MapInfo> DecodeMapInfos(byte[] data)
    {
        var root = RubyMarshalReader.Read(data);
        if (root is not RubyHash hash)
            throw new InvalidOperationException(L.F($"MapInfos.rxdata : un RubyHash était attendu à la racine, reçu : {root.GetType().Name}"));

        var result = new List<MapInfo>();
        foreach (var entry in hash.Entries)
        {
            if (entry.Key is not RubyFixnum keyFix) continue;
            var mapId = (int)keyFix.Value;

            if (entry.Value is not RubyObject obj) continue;

            var nameStr = obj.GetInstanceVariable<RubyString>("name")?.Text ?? $"Map {mapId:D3}";
            var parentId = (int)(obj.GetInstanceVariable<RubyFixnum>("parent_id")?.Value ?? 0);
            var order = (int)(obj.GetInstanceVariable<RubyFixnum>("order")?.Value ?? 0);
            var expanded = obj.GetInstanceVariable<RubyBool>("expanded")?.Value ?? false;
            var scrollX = (int)(obj.GetInstanceVariable<RubyFixnum>("scroll_x")?.Value ?? 0);
            var scrollY = (int)(obj.GetInstanceVariable<RubyFixnum>("scroll_y")?.Value ?? 0);

            result.Add(new MapInfo
            {
                Id = mapId,
                Name = nameStr,
                ParentId = parentId,
                Order = order,
                Expanded = expanded,
                ScrollX = scrollX,
                ScrollY = scrollY
            });
        }

        return result.OrderBy(m => m.Order).ThenBy(m => m.Id).ToList();
    }

    public static MapData DecodeMap(byte[] data, int mapId, ProjectDatabaseNames? databaseNames = null)
    {
        var root = RubyMarshalReader.Read(data);
        if (root is not RubyObject obj)
            throw new InvalidOperationException(L.F($"Map{mapId:D3}.rxdata : un RubyObject (RPG::Map) était attendu, reçu : {root.GetType().Name}"));

        var tilesetId = (int)(obj.GetInstanceVariable<RubyFixnum>("tileset_id")?.Value ?? 1);
        var width = (int)(obj.GetInstanceVariable<RubyFixnum>("width")?.Value ?? 20);
        var height = (int)(obj.GetInstanceVariable<RubyFixnum>("height")?.Value ?? 15);

        RgssTable table;
        var tableVal = obj.GetInstanceVariable("data");
        if (tableVal is RubyUserDefined ud && ud.Data != null)
        {
            table = RgssTable.FromBytes(ud.Data);
        }
        else
        {
            // Table par défaut vide si manquante
            table = new RgssTable(width, height, 3);
        }

        var events = new Dictionary<int, MapEvent>();
        var eventsVal = obj.GetInstanceVariable("events");
        if (eventsVal is RubyHash eventsHash)
        {
            foreach (var entry in eventsHash.Entries)
            {
                if (entry.Key is not RubyFixnum evKey) continue;
                var evId = (int)evKey.Value;
                if (entry.Value is not RubyObject evObj) continue;

                var evName = evObj.GetInstanceVariable<RubyString>("name")?.Text ?? $"EV{evId:D3}";
                var x = (int)(evObj.GetInstanceVariable<RubyFixnum>("x")?.Value ?? 0);
                var y = (int)(evObj.GetInstanceVariable<RubyFixnum>("y")?.Value ?? 0);
                var pages = evObj.GetInstanceVariable<RubyArray>("pages");
                var decodedPages = pages?.Elements
                    .Select((page, index) => DecodeEventPage(page, index + 1, databaseNames))
                    .ToArray() ?? [];

                events[evId] = new MapEvent
                {
                    Id = evId,
                    Name = evName,
                    X = x,
                    Y = y,
                    PagesCount = decodedPages.Length,
                    Pages = decodedPages
                };
            }
        }

        var autoplayBgm = obj.GetInstanceVariable<RubyBool>("autoplay_bgm")?.Value ?? false;
        var bgmObj = obj.GetInstanceVariable<RubyObject>("bgm");
        var bgmName = bgmObj?.GetInstanceVariable<RubyString>("name")?.Text ?? string.Empty;

        var autoplayBgs = obj.GetInstanceVariable<RubyBool>("autoplay_bgs")?.Value ?? false;
        var bgsObj = obj.GetInstanceVariable<RubyObject>("bgs");
        var bgsName = bgsObj?.GetInstanceVariable<RubyString>("name")?.Text ?? string.Empty;

        var encounterStep = (int)(obj.GetInstanceVariable<RubyFixnum>("encounter_step")?.Value ?? 30);

        return new MapData
        {
            MapId = mapId,
            TilesetId = tilesetId,
            Width = width,
            Height = height,
            TileData = table,
            Events = events,
            AutoplayBgm = autoplayBgm,
            BgmName = bgmName,
            AutoplayBgs = autoplayBgs,
            BgsName = bgsName,
            EncounterStep = encounterStep
        };
    }

    private static MapEventPage DecodeEventPage(RubyValue value, int index, ProjectDatabaseNames? databaseNames)
    {
        var condition = value.GetInstanceVariable<RubyObject>("condition");
        var graphic = value.GetInstanceVariable<RubyObject>("graphic");
        var commands = value.GetInstanceVariable<RubyArray>("list");

        return new MapEventPage
        {
            Index = index,
            Switch1Valid = GetBool(condition, "switch1_valid"),
            Switch1Id = GetInt(condition, "switch1_id"),
            Switch2Valid = GetBool(condition, "switch2_valid"),
            Switch2Id = GetInt(condition, "switch2_id"),
            VariableValid = GetBool(condition, "variable_valid"),
            VariableId = GetInt(condition, "variable_id"),
            VariableValue = GetInt(condition, "variable_value"),
            SelfSwitchValid = GetBool(condition, "self_switch_valid"),
            SelfSwitch = GetString(condition, "self_switch_ch", "A"),
            TileId = GetInt(graphic, "tile_id"),
            CharacterName = GetString(graphic, "character_name"),
            CharacterHue = GetInt(graphic, "character_hue"),
            Direction = GetInt(graphic, "direction", 2),
            Pattern = GetInt(graphic, "pattern"),
            Opacity = GetInt(graphic, "opacity", 255),
            BlendType = GetInt(graphic, "blend_type"),
            MoveType = GetInt(value, "move_type"),
            MoveSpeed = GetInt(value, "move_speed", 3),
            MoveFrequency = GetInt(value, "move_frequency", 3),
            WalkAnime = GetBool(value, "walk_anime", true),
            StepAnime = GetBool(value, "step_anime"),
            DirectionFix = GetBool(value, "direction_fix"),
            Through = GetBool(value, "through"),
            AlwaysOnTop = GetBool(value, "always_on_top"),
            Trigger = GetInt(value, "trigger"),
            Commands = DecodeEventCommands(commands, databaseNames)
        };
    }

    /// <summary>Lignes d'affichage d'une liste native ; <see cref="EventCommand.RawIndex"/> relie chaque ligne à sa commande.</summary>
    public static IReadOnlyList<EventCommand> DecodeEventCommands(RubyArray? commands, ProjectDatabaseNames? databaseNames)
    {
        if (commands == null)
            return [];

        var decoded = commands.Elements
            .Select((command, index) => DecodeEventCommand(command as RubyObject ?? new RubyObject("nil"), index, databaseNames))
            .ToArray();
        var result = new List<EventCommand>(decoded.Length);

        for (var index = 0; index < decoded.Length; index++)
        {
            var command = decoded[index];
            // Les étapes 509 sont déjà affichées sous leur commande Déplacer.
            if (command.Code == 509 && index > 0 && decoded[index - 1].Code is 209 or 509)
                continue;

            if (command.Category == "Script")
            {
                var scriptLines = new List<string> { command.ScriptText ?? string.Empty };
                while (index + 1 < decoded.Length && decoded[index + 1].Code == 655)
                    scriptLines.Add(decoded[++index].ScriptText ?? string.Empty);
                result.Add(command with
                {
                    DisplayText = command.Code == 355 ? L.T("Script Ruby") : L.T("Suite du script Ruby"),
                    ScriptText = string.Join(Environment.NewLine, scriptLines)
                });
                continue;
            }

            result.Add(command);
            // Des listes anciennes omettent la commande vide que RMXP garde à la fin d'une branche.
            if (command.Code is 402 or 403 or 601 or 602 or 603)
            {
                var hasSlot = false;
                for (var next = index + 1; next < decoded.Length && !hasSlot; next++)
                {
                    if (decoded[next].Indent <= command.Indent && decoded[next].Code != 0) break;
                    hasSlot = decoded[next].IsNativeInsertionSlot && decoded[next].Indent == command.Indent + 1;
                }
                if (!hasSlot)
                    result.Add(new EventCommand { Indent = command.Indent + 1, Category = "Insertion", IsInsertionSlot = true, RawIndex = command.RawIndex + 1 });
            }
        }

        return result;
    }

    /// <summary>
    /// Lignes de l'éditeur de commandes : un message, un commentaire ou une boutique tient sur une seule ligne, suites comprises.
    /// </summary>
    public static IReadOnlyList<EventCommand> DecodeCommandRows(RubyArray? commands, ProjectDatabaseNames? databaseNames)
    {
        var rows = new List<EventCommand>();
        var last = 0;
        foreach (var row in DecodeEventCommands(commands, databaseNames))
        {
            if (rows.Count > 0 && (rows[^1].Code, row.Code) is (101, 401) or (108, 408) or (302, 605) && row.RawIndex == last + 1)
                rows[^1] = rows[^1] with { Details = $"{rows[^1].Details}\n{row.Details}" };
            else
                rows.Add(row);
            last = row.RawIndex;
        }
        return rows;
    }

    private static EventCommand DecodeEventCommand(RubyObject command, int rawIndex, ProjectDatabaseNames? databaseNames)
    {
        var code = GetInt(command, "code");
        var parameters = command.GetInstanceVariable<RubyArray>("parameters");
        var details = FormatEventCommandDetails(code, parameters, databaseNames);
        var commandName = EventCommandNames.TryGetValue(code, out var name) ? L.T(name) : L.F($"Commande {code}");
        var isRubyScript = code is 355 or 655;
        var scriptText = isRubyScript && parameters?.Elements.FirstOrDefault() is RubyString script
            ? script.Text
            : null;
        var routeCommands = code == 209 ? FormatMoveRouteCommands(parameters, databaseNames) : [];
        var indent = GetInt(command, "indent");
        var text = parameters?.Elements.FirstOrDefault() is RubyString line ? line.Text : string.Empty;

        return new EventCommand
        {
            Title = code switch { 401 or 408 or 605 => string.Empty, 402 => L.T("Si réponse"), 403 => L.T("Si annulation"), _ => commandName },
            Details = code is 101 or 108 or 401 or 408 ? text : isRubyScript || code == 0 ? string.Empty : details,
            Code = code,
            RawIndex = rawIndex,
            Indent = indent,
            DisplayText = code == 0
                ? GetInt(command, "indent") == 0 ? L.T("Double-cliquez ici pour ajouter une commande") : string.Empty
                : code == 101
                    ? L.F($"Message : {parameters?.Elements.FirstOrDefault().AsText()}")
                    : code == 401 && parameters?.Elements.FirstOrDefault() is RubyString messageLine
                        ? string.IsNullOrEmpty(messageLine.Text)
                            ? L.T("Continuer le texte :")
                            : L.F($"Continuer le texte : {messageLine.Text}")
                        : isRubyScript || details.Length == 0 ? commandName : $"{commandName} : {details}",
            Category = code == 0 ? "Insertion" : GetEventCommandCategory(code),
            ScriptText = scriptText,
            RouteCommands = routeCommands,
            StructureRole = GetEventCommandStructureRole(code),
            StructureLabel = GetEventCommandStructureLabel(code),
            IsInsertionSlot = code == 0 && indent > 0,
            IsNativeInsertionSlot = code == 0 && indent > 0
        };
    }

    private static IReadOnlyList<string> FormatMoveRouteCommands(RubyArray? parameters, ProjectDatabaseNames? names) =>
        parameters?.Elements.ElementAtOrDefault(1) is RubyObject route
            ? route.Arr("list").Elements.Where(step => EventCommandList.Code(step) != 0).Select(step => CommandSummary.DescribeMove(step, names)).ToArray()
            : [];

    private static string FormatMoveRouteSummary(RubyArray parameters)
    {
        var target = parameters.Elements.FirstOrDefault() is RubyFixnum id
            ? id.Value switch
            {
                -1 => L.T("Héros"),
                0 => L.T("Cet événement"),
                _ => L.F($"Événement #{id.Value}")
            }
            : L.T("Cible inconnue");
        var route = parameters.Elements.ElementAtOrDefault(1) as RubyObject;
        var steps = route?.GetInstanceVariable<RubyArray>("@list")?.Elements
            .OfType<RubyObject>()
            .Count(command => command.GetInstanceVariable<RubyFixnum>("@code")?.Value != 0) ?? 0;
        return L.F($"{target} · {steps} étape(s)");
    }

    private static string FormatEventCommandDetails(
        int code,
        RubyArray? parameters,
        ProjectDatabaseNames? databaseNames)
    {
        if (parameters == null)
            return string.Empty;

        if (code == 121)
            return FormatSwitchCommand(parameters, databaseNames);
        if (code == 122)
            return FormatVariableCommand(parameters, databaseNames);
        if (code == 209)
            return FormatMoveRouteSummary(parameters);

        return CommandSummary.Describe(code, parameters, databaseNames)
            ?? string.Join(", ", parameters.Elements.Select(FormatEventParameter).Where(text => text.Length > 0));
    }

    private static string FormatSwitchCommand(RubyArray parameters, ProjectDatabaseNames? databaseNames)
    {
        if (parameters.Count < 3)
            return string.Join(", ", parameters.Elements.Select(FormatEventParameter).Where(text => text.Length > 0));

        var target = FormatDatabaseRange(
            parameters, 0, 1, databaseNames?.Switches,
            databaseNames == null ? null : databaseNames.FormatSwitch, L.T("Interrupteur"));
        var state = GetParameterInt(parameters, 2) switch
        {
            0 => L.T("Activé"),
            1 => L.T("Désactivé"),
            var value => L.F($"État inconnu ({value})")
        };
        return $"{target} : {state}";
    }

    private static string FormatVariableCommand(RubyArray parameters, ProjectDatabaseNames? databaseNames)
    {
        if (parameters.Count < 5)
            return string.Join(", ", parameters.Elements.Select(FormatEventParameter).Where(text => text.Length > 0));

        var target = FormatDatabaseRange(
            parameters, 0, 1, databaseNames?.Variables,
            databaseNames == null ? null : databaseNames.FormatVariable, L.T("Variable"));
        var operation = GetParameterInt(parameters, 2) switch
        {
            0 => "=",
            1 => "+=",
            2 => "-=",
            3 => "*=",
            4 => "/=",
            5 => "%=",
            var value => L.F($"opération inconnue ({value})")
        };
        return $"{target} {operation} {FormatVariableOperand(parameters, databaseNames)}";
    }

    private static string FormatDatabaseRange(
        RubyArray parameters,
        int startIndex,
        int endIndex,
        IReadOnlyDictionary<int, string>? names,
        Func<int, string>? formatName,
        string kind)
    {
        var start = GetParameterInt(parameters, startIndex);
        var end = GetParameterInt(parameters, endIndex);
        if (start == end)
            return FormatDatabaseId(start, names, formatName, kind);
        return $"{FormatDatabaseId(start, names, formatName, kind)} à {FormatDatabaseId(end, names, formatName, kind)}";
    }

    private static string FormatVariableOperand(RubyArray parameters, ProjectDatabaseNames? databaseNames)
    {
        var operandType = GetParameterInt(parameters, 3);
        var first = GetParameterInt(parameters, 4);
        var second = parameters.Count > 5 ? GetParameterInt(parameters, 5) : 0;
        return operandType switch
        {
            0 => L.F($"Valeur {first}"),
            1 => L.F($"Variable {databaseNames?.FormatVariable(first) ?? $"#{first}"}"),
            2 => L.F($"Valeur aléatoire entre {first} et {second}"),
            3 => L.F($"Nombre d'objets {databaseNames?.FormatItem(first) ?? $"#{first}"}"),
            4 => $"{(databaseNames != null && databaseNames.Actors.ContainsKey(first) ? ProjectDatabaseNames.Format(databaseNames.Actors, first, L.T("Allié")) : L.F($"Allié #{first}"))} · {FormatActorParameter(second)}",
            5 => L.F($"Ennemi #{first} · {FormatBattlerParameter(second)}"),
            6 => $"{FormatCharacter(first)} · {FormatCharacterParameter(second)}",
            7 => L.F($"Autre · {FormatOtherVariable(first)}"),
            _ => L.F($"Opérande inconnu ({operandType})")
        };
    }

    private static string FormatActorParameter(int parameter) => Label(CommandSummary.ActorParameters, parameter);
    private static string Label(string[] labels, int index) => index >= 0 && index < labels.Length ? labels[index] : L.F($"caractéristique #{index}");

    private static string FormatBattlerParameter(int parameter) => Label(CommandSummary.EnemyParameters, parameter);

    private static string FormatCharacter(int characterId) => characterId switch
    {
        -1 => L.T("Héros"),
        0 => L.T("Cet événement"),
        _ => L.F($"Événement #{characterId}")
    };

    private static string FormatCharacterParameter(int parameter) => Label(CommandSummary.CharacterParameters, parameter);

    private static string FormatOtherVariable(int parameter) => Label(CommandSummary.OtherValues, parameter);

    private static int GetParameterInt(RubyArray parameters, int index) =>
        index < parameters.Count && parameters[index] is RubyFixnum number ? (int)number.Value : 0;

    private static string FormatDatabaseId(
        int id,
        IReadOnlyDictionary<int, string>? names,
        Func<int, string>? formatName,
        string kind) =>
        names != null && names.ContainsKey(id) && formatName != null
            ? formatName(id)
            : $"{kind} #{id}";

    private static string? GetEventCommandStructureRole(int code) => code switch
    {
        102 or 111 or 112 or 301 => "Start",
        402 or 403 or 411 or 601 or 602 or 603 => "Branch",
        404 or 412 or 413 or 604 => "End",
        113 => "LoopControl",
        _ => null
    };

    private static string? GetEventCommandStructureLabel(int code) => code switch
    {
        102 => L.T("CHOIX"),
        111 => L.T("CONDITION"),
        112 => L.T("BOUCLE"),
        402 => L.T("CAS"),
        403 => L.T("ANNULATION"),
        404 or 412 => L.T("FIN"),
        411 => L.T("SINON"),
        413 => L.T("RÉPÉTER"),
        113 => L.T("BOUCLE"),
        _ => null
    };

    private static string GetEventCommandCategory(int code) => code switch
    {
        355 or 655 => "Script",
        102 or 111 or 112 or 113 or 402 or 403 or 404 or 411 or 412 or 413 => "Structure",
        >= 101 and <= 105 or >= 401 and <= 408 => "Dialogue",
        106 or >= 111 and <= 119 or >= 411 and <= 413 => "Flow",
        >= 121 and <= 139 or 302 or 605 or >= 311 and <= 322 => "Data",
        >= 201 and <= 210 or 509 => "Movement",
        >= 221 and <= 240 => "Screen",
        >= 241 and <= 251 => "Audio",
        >= 301 and <= 340 or >= 601 and <= 604 => "Battle",
        _ => "Other"
    };

    private static string FormatEventParameter(RubyValue value) => value switch
    {
        RubyString text => text.Text,
        RubyFixnum number => number.Value.ToString(),
        RubyFloat number => number.RawString,
        RubyBool boolean => boolean.Value ? L.T("Oui") : L.T("Non"),
        RubySymbol symbol => symbol.Name,
        RubyArray array => string.Join(", ", array.Elements.Select(FormatEventParameter).Where(text => text.Length > 0)),
        RubyObject obj => FormatRubyObjectParameter(obj),
        RubyNil => string.Empty,
        _ => value.ToString() ?? string.Empty
    };

    // RGSS serializes audio files (RPG::AudioFile) as Ruby objects. Calling ToString()
    // on these objects only exposed the CLR type and hid the most useful information.
    // Keep this formatter deliberately read-only: it affects presentation only.
    private static string FormatRubyObjectParameter(RubyObject value)
    {
        var className = value.ClassName;
        if (className == "RPG::AudioFile" || value.InstanceVariables.ContainsKey("@name"))
        {
            var name = value.GetInstanceVariable<RubyString>("name")?.Text ?? string.Empty;
            var volume = value.GetInstanceVariable<RubyFixnum>("volume")?.Value;
            var pitch = value.GetInstanceVariable<RubyFixnum>("pitch")?.Value;
            if (name.Length == 0 && volume is null && pitch is null)
                return className;

            var parts = new List<string>();
            if (name.Length > 0)
                parts.Add($"« {name} »");
            if (volume is not null)
                parts.Add(L.F($"volume {volume}"));
            if (pitch is not null)
                parts.Add(L.F($"tonalité {pitch}"));
            return string.Join(" · ", parts);
        }

        // For unknown Ruby objects, show useful scalar fields instead of the opaque
        // default type name, while avoiding a recursive dump of arbitrary object graphs.
        var scalarFields = value.InstanceVariables
            .Where(pair => pair.Value is RubyString or RubyFixnum or RubyBool or RubySymbol)
            .Select(pair => $"{pair.Key.TrimStart('@')}={FormatEventParameter(pair.Value)}")
            .Take(4)
            .ToArray();
        return scalarFields.Length > 0
            ? $"{className} ({string.Join(", ", scalarFields)})"
            : className;
    }

    private static int GetInt(RubyValue? value, string name, int defaultValue = 0) =>
        (int)(value?.GetInstanceVariable<RubyFixnum>(name)?.Value ?? defaultValue);

    private static bool GetBool(RubyValue? value, string name, bool defaultValue = false) =>
        value?.GetInstanceVariable<RubyBool>(name)?.Value ?? defaultValue;

    private static string GetString(RubyValue? value, string name, string defaultValue = "") =>
        value?.GetInstanceVariable<RubyString>(name)?.Text ?? defaultValue;

    private static readonly IReadOnlyDictionary<int, string> EventCommandNames = new Dictionary<int, string>
    {
        [0] = "",
        [101] = "Message",
        [102] = "Choix",
        [103] = "Saisie de nombre",
        [104] = "Options de texte",
        [105] = "Entrée de touche",
        [106] = "Attendre",
        [108] = "Commentaire",
        [111] = "Condition",
        [112] = "Boucle",
        [113] = "Sortir de la boucle",
        [115] = "Arrêter l'événement",
        [116] = "Effacer l'événement",
        [117] = "Appeler un événement commun",
        [118] = "Étiquette",
        [119] = "Aller à l'étiquette",
        [121] = "Interrupteurs",
        [122] = "Variables",
        [123] = "Interrupteur local",
        [124] = "Chronomètre",
        [125] = "Argent",
        [126] = "Objets",
        [127] = "Armes",
        [128] = "Armures",
        [129] = "Membre d'équipe",
        [131] = "Changer le skin",
        [132] = "BGM de combat",
        [133] = "ME de victoire",
        [134] = "Accès sauvegarde",
        [135] = "Accès menu",
        [136] = "Rencontres",
        [201] = "Téléportation",
        [202] = "Position d'événement",
        [203] = "Défilement de carte",
        [204] = "Options de carte",
        [205] = "Teinte du brouillard",
        [206] = "Opacité du brouillard",
        [207] = "Animation",
        [208] = "Transparence",
        [209] = "Déplacement",
        [210] = "Attendre la fin des déplacements",
        [221] = "Préparer une transition",
        [222] = "Exécuter une transition",
        [223] = "Teinte écran",
        [224] = "Flash écran",
        [225] = "Secouer écran",
        [231] = "Afficher une image",
        [232] = "Déplacer une image",
        [233] = "Tourner une image",
        [234] = "Teinte d'image",
        [235] = "Effacer une image",
        [236] = "Météo",
        [241] = "Lire BGM",
        [242] = "Fondu BGM",
        [245] = "Lire BGS",
        [246] = "Fondu BGS",
        [247] = "Mémoriser BGM/BGS",
        [248] = "Restaurer BGM/BGS",
        [249] = "Lire ME",
        [250] = "Lire SE",
        [251] = "Arrêter SE",
        [301] = "Combat",
        [302] = "Boutique",
        [303] = "Saisie du nom",
        [311] = "Modifier les PV",
        [312] = "Modifier les PM",
        [313] = "Modifier les états",
        [314] = "Récupération totale",
        [315] = "Modifier l'expérience",
        [316] = "Modifier le niveau",
        [317] = "Modifier les caractéristiques",
        [318] = "Modifier les compétences",
        [319] = "Modifier l'équipement",
        [320] = "Modifier le nom",
        [321] = "Modifier la classe",
        [322] = "Modifier l'apparence",
        [331] = "Modifier les PV ennemis",
        [332] = "Modifier les PM ennemis",
        [333] = "Modifier les états ennemis",
        [334] = "Récupérer les ennemis",
        [335] = "Faire apparaître un ennemi",
        [336] = "Transformer un ennemi",
        [337] = "Animation de combat",
        [338] = "Infliger des dégâts",
        [339] = "Forcer une action",
        [340] = "Fin du combat",
        [351] = "Menu principal",
        [352] = "Menu sauvegarde",
        [353] = "Game Over",
        [354] = "Écran titre",
        [401] = "Suite du message",
        [402] = "Choix",
        [403] = "Annulation du choix",
        [404] = "Fin des choix",
        [405] = "Suite de la saisie",
        [408] = "Suite du commentaire",
        [411] = "Sinon",
        [412] = "Fin de condition",
        [413] = "Répéter la boucle",
        [601] = "Si victoire",
        [602] = "Si fuite",
        [603] = "Si défaite",
        [604] = "Fin des branches de combat",
        [605] = "Suite de la boutique",
        [509] = "Commande de déplacement",
        [355] = "Script Ruby",
        [655] = "Suite du script Ruby"
    };

    public static Dictionary<int, TilesetData> DecodeTilesets(byte[] data)
    {
        var root = RubyMarshalReader.Read(data);
        if (root is not RubyArray arr)
            throw new InvalidOperationException(L.F($"Tilesets.rxdata : un RubyArray était attendu, reçu : {root.GetType().Name}"));

        var result = new Dictionary<int, TilesetData>();
        for (var i = 0; i < arr.Count; i++)
        {
            if (arr[i] is not RubyObject obj) continue;

            var id = (int)(obj.GetInstanceVariable<RubyFixnum>("id")?.Value ?? i);
            var name = obj.GetInstanceVariable<RubyString>("name")?.Text ?? $"Tileset {id}";
            var tilesetName = obj.GetInstanceVariable<RubyString>("tileset_name")?.Text ?? string.Empty;

            var autotiles = new string[7];
            var autotilesArr = obj.GetInstanceVariable<RubyArray>("autotile_names");
            if (autotilesArr != null)
            {
                for (var a = 0; a < Math.Min(7, autotilesArr.Count); a++)
                {
                    if (autotilesArr[a] is RubyString atStr)
                        autotiles[a] = atStr.Text;
                    else
                        autotiles[a] = string.Empty;
                }
            }

            var panoName = obj.GetInstanceVariable<RubyString>("panorama_name")?.Text ?? string.Empty;
            var fogName = obj.GetInstanceVariable<RubyString>("fog_name")?.Text ?? string.Empty;
            var bbName = obj.GetInstanceVariable<RubyString>("battleback_name")?.Text ?? string.Empty;

            RgssTable? passages = null;
            if (obj.GetInstanceVariable("passages") is RubyUserDefined pUd && pUd.Data != null)
            {
                passages = RgssTable.FromBytes(pUd.Data);
            }

            RgssTable? priorities = null;
            if (obj.GetInstanceVariable("priorities") is RubyUserDefined prUd && prUd.Data != null)
            {
                priorities = RgssTable.FromBytes(prUd.Data);
            }

            result[id] = new TilesetData
            {
                Id = id,
                Name = name,
                TilesetName = tilesetName,
                AutotileNames = autotiles,
                PanoramaName = panoName,
                FogName = fogName,
                BattlebackName = bbName,
                Passages = passages,
                Priorities = priorities
            };
        }

        return result;
    }

    public static ProjectDatabaseNames DecodeDatabaseNames(
        byte[]? systemData,
        byte[]? itemsData,
        byte[]? weaponsData,
        byte[]? armorsData,
        byte[]? skillsData,
        byte[]? statesData,
        Func<string, byte[]?>? readOther = null)
    {
        IReadOnlyDictionary<int, string> elements = new Dictionary<int, string>();
        IReadOnlyDictionary<int, string> Other(string name) => DecodeDatabaseNames(readOther?.Invoke(name + ".rxdata"), name + ".rxdata");
        IReadOnlyDictionary<int, string> switches = new Dictionary<int, string>();
        IReadOnlyDictionary<int, string> variables = new Dictionary<int, string>();

        if (systemData != null)
        {
            var system = RubyMarshalReader.Read(systemData);
            if (system is not RubyObject systemObject)
                throw new InvalidOperationException(L.F($"System.rxdata : un RubyObject était attendu à la racine, reçu : {system.GetType().Name}"));

            switches = DecodeIndexedNames(systemObject.GetInstanceVariable<RubyArray>("switches"));
            variables = DecodeIndexedNames(systemObject.GetInstanceVariable<RubyArray>("variables"));
            elements = DecodeIndexedNames(systemObject.GetInstanceVariable<RubyArray>("elements"));
        }

        return new ProjectDatabaseNames
        {
            Switches = switches,
            Variables = variables,
            Items = DecodeDatabaseNames(itemsData, "Items.rxdata"),
            Weapons = DecodeDatabaseNames(weaponsData, "Weapons.rxdata"),
            Armors = DecodeDatabaseNames(armorsData, "Armors.rxdata"),
            Skills = DecodeDatabaseNames(skillsData, "Skills.rxdata"),
            States = DecodeDatabaseNames(statesData, "States.rxdata"),
            Elements = elements,
            Actors = Other("Actors"),
            Classes = Other("Classes"),
            Enemies = Other("Enemies"),
            Troops = Other("Troops"),
            Animations = Other("Animations"),
            CommonEvents = Other("CommonEvents"),
            Tilesets = Other("Tilesets")
        };
    }

    private static IReadOnlyDictionary<int, string> DecodeDatabaseNames(byte[]? data, string fileName)
    {
        if (data == null)
            return new Dictionary<int, string>();

        var root = RubyMarshalReader.Read(data);
        if (root is not RubyArray array)
            throw new InvalidOperationException(L.F($"{fileName} : un RubyArray était attendu à la racine, reçu : {root.GetType().Name}"));

        var names = new Dictionary<int, string>();
        for (var id = 0; id < array.Count; id++)
        {
            if (array[id] is RubyObject item &&
                item.GetInstanceVariable<RubyString>("name") is { } name)
                names[id] = name.Text;
        }

        return names;
    }

    private static IReadOnlyDictionary<int, string> DecodeIndexedNames(RubyArray? array)
    {
        var names = new Dictionary<int, string>();
        if (array == null)
            return names;

        for (var id = 0; id < array.Count; id++)
        {
            // Les entrées sans nom restent sélectionnables, comme dans RMXP.
            if (array[id] is RubyString name)
                names[id] = name.Text;
        }

        return names;
    }
}
