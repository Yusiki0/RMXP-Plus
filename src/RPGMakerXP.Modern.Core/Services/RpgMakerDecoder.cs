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
            throw new InvalidOperationException($"MapInfos.rxdata : un RubyHash était attendu à la racine, reçu : {root.GetType().Name}");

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
            throw new InvalidOperationException($"Map{mapId:D3}.rxdata : un RubyObject (RPG::Map) était attendu, reçu : {root.GetType().Name}");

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

    private static IReadOnlyList<EventCommand> DecodeEventCommands(RubyArray? commands, ProjectDatabaseNames? databaseNames)
    {
        if (commands == null)
            return [];

        var nativeCommands = commands.Elements.OfType<RubyObject>().ToArray();
        var decoded = nativeCommands
            .Select(command => DecodeEventCommand(command, databaseNames))
            .ToArray();
        var result = new List<EventCommand>(decoded.Length);

        for (var index = 0; index < decoded.Length; index++)
        {
            var command = decoded[index];
            // Afficher les commandes natives une par une, comme dans RMXP.
            // Chaque 401 reste une ligne indépendante au lieu d'être fusionnée au 101.

            if (command.Category != "Script")
            {
                result.Add(command);
                // Older event lists can omit RMXP's stored blank command after an empty branch.
                if (command.Code is 402 or 403)
                {
                    var hasNativeInsertionSlot = false;
                    for (var nextIndex = index + 1; nextIndex < decoded.Length; nextIndex++)
                    {
                        var next = decoded[nextIndex];
                        if ((next.Indent == command.Indent && next.Code is 402 or 403) ||
                            (next.Code == 404 && next.Indent == command.Indent))
                            break;
                        if (next.IsNativeInsertionSlot && next.Indent == command.Indent + 1)
                        {
                            hasNativeInsertionSlot = true;
                            break;
                        }
                    }
                    if (hasNativeInsertionSlot)
                        continue;

                    result.Add(new EventCommand
                    {
                        Code = 0,
                        Indent = command.Indent + 1,
                        DisplayText = string.Empty,
                        Category = "Insertion",
                        IsInsertionSlot = true
                    });
                }
                continue;
            }

            var hasScriptStart = command.Code == 355;
            var scriptLines = new List<string> { command.ScriptText ?? string.Empty };
            while (index + 1 < decoded.Length && decoded[index + 1].Code == 655)
            {
                index++;
                scriptLines.Add(decoded[index].ScriptText ?? string.Empty);
            }

            result.Add(new EventCommand
            {
                Code = command.Code,
                Indent = command.Indent,
                DisplayText = hasScriptStart ? "Script Ruby" : "Suite du script Ruby",
                Category = "Script",
                ScriptText = string.Join(Environment.NewLine, scriptLines)
            });
        }

        return result;
    }

    private static EventCommand DecodeEventCommand(RubyObject command, ProjectDatabaseNames? databaseNames)
    {
        var code = GetInt(command, "code");
        var parameters = command.GetInstanceVariable<RubyArray>("parameters");
        var details = FormatEventCommandDetails(code, parameters, databaseNames);
        var commandName = EventCommandNames.TryGetValue(code, out var name) ? name : $"Commande {code}";
        var isRubyScript = code is 355 or 655;
        var scriptText = isRubyScript && parameters?.Elements.FirstOrDefault() is RubyString script
            ? script.Text
            : null;
        var routeCommands = code == 209 ? FormatMoveRouteCommands(parameters) : [];
        var indent = GetInt(command, "indent");

        return new EventCommand
        {
            Code = code,
            Indent = indent,
            DisplayText = code == 0
                ? GetInt(command, "indent") == 0 ? "Double-cliquez ici pour ajouter une commande" : string.Empty
                : code == 401 && parameters?.Elements.FirstOrDefault() is RubyString messageLine
                    ? $"Continuer le texte : {messageLine.Text}"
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

    private static IReadOnlyList<string> FormatMoveRouteCommands(RubyArray? parameters)
    {
        if (parameters?.Elements.ElementAtOrDefault(1) is not RubyObject route ||
            route.GetInstanceVariable<RubyArray>("@list") is not { } commands)
            return [];

        return commands.Elements
            .OfType<RubyObject>()
            .Select(command =>
            {
                var code = command.GetInstanceVariable<RubyFixnum>("@code")?.AsInt32 ?? -1;
                var name = MoveRouteCommandNames.TryGetValue(code, out var commandName)
                    ? commandName
                    : $"Commande de déplacement {code}";
                var commandParameters = command.GetInstanceVariable<RubyArray>("@parameters");
                var values = commandParameters?.Elements
                    .Select(value => code == 44 && value is RubyObject audio && audio.ClassName == "RPG::AudioFile"
                        ? audio.GetInstanceVariable<RubyString>("@name")?.Text ?? "son"
                        : FormatEventParameter(value))
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToArray() ?? [];
                return (code, text: values.Length == 0 ? name : $"{name} · {string.Join(", ", values)}");
            })
            .Where(command => command.code != 0)
            .Select(command => command.text)
            .ToArray();
    }

    private static string FormatMoveRouteSummary(RubyArray parameters)
    {
        var target = parameters.Elements.FirstOrDefault() is RubyFixnum id
            ? id.Value switch
            {
                -1 => "Héros",
                0 => "Cet événement",
                _ => $"Événement #{id.Value}"
            }
            : "Cible inconnue";
        var route = parameters.Elements.ElementAtOrDefault(1) as RubyObject;
        var steps = route?.GetInstanceVariable<RubyArray>("@list")?.Elements
            .OfType<RubyObject>()
            .Count(command => command.GetInstanceVariable<RubyFixnum>("@code")?.Value != 0) ?? 0;
        return $"{target} · {steps} étape(s)";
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

        var formattedParameters = parameters.Elements.Select(FormatEventParameter).ToArray();
        if (databaseNames != null)
        {
            if (code == 111 && parameters.Count > 1 && parameters[0] is RubyFixnum conditionType)
            {
                if (conditionType.Value == 0)
                    FormatDatabaseId(formattedParameters, parameters, 1, databaseNames.Switches, databaseNames.FormatSwitch);
                else if (conditionType.Value == 1)
                {
                    FormatDatabaseId(formattedParameters, parameters, 1, databaseNames.Variables, databaseNames.FormatVariable);
                    if (parameters.Count > 4 && parameters[3] is RubyFixnum { Value: 1 })
                        FormatDatabaseId(formattedParameters, parameters, 4, databaseNames.Variables, databaseNames.FormatVariable);
                }
            }
        }

        return string.Join(", ", formattedParameters.Where(text => text.Length > 0));
    }

    private static string FormatSwitchCommand(RubyArray parameters, ProjectDatabaseNames? databaseNames)
    {
        if (parameters.Count < 3)
            return string.Join(", ", parameters.Elements.Select(FormatEventParameter).Where(text => text.Length > 0));

        var target = FormatDatabaseRange(
            parameters, 0, 1, databaseNames?.Switches,
            databaseNames == null ? null : databaseNames.FormatSwitch, "Interrupteur");
        var state = GetParameterInt(parameters, 2) switch
        {
            0 => "Activé",
            1 => "Désactivé",
            var value => $"État inconnu ({value})"
        };
        return $"{target} : {state}";
    }

    private static string FormatVariableCommand(RubyArray parameters, ProjectDatabaseNames? databaseNames)
    {
        if (parameters.Count < 5)
            return string.Join(", ", parameters.Elements.Select(FormatEventParameter).Where(text => text.Length > 0));

        var target = FormatDatabaseRange(
            parameters, 0, 1, databaseNames?.Variables,
            databaseNames == null ? null : databaseNames.FormatVariable, "Variable");
        var operation = GetParameterInt(parameters, 2) switch
        {
            0 => "=",
            1 => "+=",
            2 => "-=",
            3 => "*=",
            4 => "/=",
            5 => "%=",
            var value => $"opération inconnue ({value})"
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
            0 => $"Valeur {first}",
            1 => $"Variable {databaseNames?.FormatVariable(first) ?? $"#{first}"}",
            2 => $"Valeur aléatoire entre {first} et {second}",
            3 => $"Nombre d'objets {databaseNames?.FormatItem(first) ?? $"#{first}"}",
            4 => $"Allié #{first} · {FormatActorParameter(second)}",
            5 => $"Ennemi #{first} · {FormatBattlerParameter(second)}",
            6 => $"{FormatCharacter(first)} · {FormatCharacterParameter(second)}",
            7 => $"Autre · {FormatOtherVariable(first)}",
            _ => $"Opérande inconnu ({operandType})"
        };
    }

    private static string FormatActorParameter(int parameter) => parameter switch
    {
        0 => "Niveau",
        1 => "Expérience",
        2 => "PV",
        3 => "PM",
        4 => "PV max",
        5 => "PM max",
        6 => "Force",
        7 => "Dextérité",
        8 => "Agilité",
        9 => "Intelligence",
        _ => $"caractéristique #{parameter}"
    };

    private static string FormatBattlerParameter(int parameter) => parameter switch
    {
        0 => "PV",
        1 => "PM",
        2 => "PV max",
        3 => "PM max",
        4 => "Force",
        5 => "Dextérité",
        6 => "Agilité",
        7 => "Intelligence",
        _ => $"caractéristique #{parameter}"
    };

    private static string FormatCharacter(int characterId) => characterId switch
    {
        -1 => "Héros",
        0 => "Cet événement",
        _ => $"Événement #{characterId}"
    };

    private static string FormatCharacterParameter(int parameter) => parameter switch
    {
        0 => "Coordonnée X",
        1 => "Coordonnée Y",
        2 => "Direction",
        3 => "Coordonnée écran X",
        4 => "Coordonnée écran Y",
        5 => "Tag de terrain",
        _ => $"caractéristique #{parameter}"
    };

    private static string FormatOtherVariable(int parameter) => parameter switch
    {
        0 => "ID de la carte",
        1 => "Nombre d'alliés",
        2 => "Argent",
        3 => "Pas",
        4 => "Temps de jeu",
        5 => "Chronomètre",
        6 => "Nombre de sauvegardes",
        _ => $"donnée #{parameter}"
    };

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

    private static void FormatDatabaseId(
        string[] formattedParameters,
        RubyArray parameters,
        int index,
        IReadOnlyDictionary<int, string> names,
        Func<int, string> formatName)
    {
        if (index < parameters.Count && parameters[index] is RubyFixnum id)
            formattedParameters[index] = names.ContainsKey((int)id.Value) ? formatName((int)id.Value) : id.Value.ToString();
    }

    private static string? GetEventCommandStructureRole(int code) => code switch
    {
        102 or 111 or 112 => "Start",
        402 or 403 or 411 => "Branch",
        404 or 412 or 413 => "End",
        113 => "LoopControl",
        _ => null
    };

    private static string? GetEventCommandStructureLabel(int code) => code switch
    {
        102 => "CHOIX",
        111 => "CONDITION",
        112 => "BOUCLE",
        402 => "CAS",
        403 => "ANNULATION",
        404 or 412 => "FIN",
        411 => "SINON",
        413 => "RÉPÉTER",
        113 => "BOUCLE",
        _ => null
    };

    private static string GetEventCommandCategory(int code) => code switch
    {
        355 or 655 => "Script",
        102 or 111 or 112 or 113 or 402 or 403 or 404 or 411 or 412 or 413 => "Structure",
        >= 101 and <= 105 or >= 401 and <= 408 => "Dialogue",
        >= 111 and <= 119 or >= 411 and <= 413 => "Flow",
        >= 121 and <= 139 or >= 601 and <= 604 => "Data",
        >= 201 and <= 210 or 509 => "Movement",
        >= 221 and <= 240 => "Screen",
        >= 241 and <= 251 => "Audio",
        >= 301 and <= 339 => "Battle",
        _ => "Other"
    };

    private static string FormatEventParameter(RubyValue value) => value switch
    {
        RubyString text => text.Text,
        RubyFixnum number => number.Value.ToString(),
        RubyFloat number => number.RawString,
        RubyBool boolean => boolean.Value ? "Oui" : "Non",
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
                parts.Add($"volume {volume}");
            if (pitch is not null)
                parts.Add($"tonalité {pitch}");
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
        [115] = "Arrêter tous les événements",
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
        [205] = "Brouillard",
        [206] = "Teinte du brouillard",
        [207] = "Animation",
        [208] = "Transparence",
        [209] = "Déplacement",
        [210] = "Attendre la fin des déplacements",
        [221] = "Fondu écran",
        [222] = "Fin du fondu",
        [223] = "Teinte écran",
        [224] = "Flash écran",
        [225] = "Secouer écran",
        [231] = "Afficher une image",
        [232] = "Déplacer une image",
        [233] = "Tourner une image",
        [234] = "Teinte d'image",
        [235] = "Effacer une image",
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
        [338] = "Dégâts ennemis",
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

    private static readonly IReadOnlyDictionary<int, string> MoveRouteCommandNames = new Dictionary<int, string>
    {
        [1] = "Un pas vers le bas",
        [2] = "Un pas vers la gauche",
        [3] = "Un pas vers la droite",
        [4] = "Un pas vers le haut",
        [5] = "Un pas bas/gauche",
        [6] = "Un pas bas/droite",
        [7] = "Un pas haut/gauche",
        [8] = "Un pas haut/droite",
        [9] = "Un pas direction aléatoire",
        [10] = "Un pas vers le héros",
        [11] = "Fuit le héros",
        [12] = "Un pas en avant",
        [13] = "Un pas en arrière",
        [15] = "Attendre",
        [16] = "Regarde vers le bas",
        [17] = "Regarde vers la gauche",
        [18] = "Regarde vers la droite",
        [19] = "Regarde vers le haut",
        [20] = "Pivot de 90° à droite",
        [21] = "Pivot de 90° à gauche",
        [22] = "Pivot de 180°",
        [23] = "Pivot de 90° au hasard",
        [24] = "Regarde direction aléatoire",
        [25] = "Regarde le héros",
        [26] = "Tourne le dos au héros",
        [27] = "Activer un interrupteur",
        [28] = "Désactiver un interrupteur",
        [29] = "Modifier la vitesse",
        [30] = "Modifier la fréquence",
        [31] = "Marche animée ON",
        [32] = "Marche animée OFF",
        [33] = "Animé à l’arrêt ON",
        [34] = "Animé à l’arrêt OFF",
        [35] = "Direction fixe ON",
        [36] = "Direction fixe OFF",
        [37] = "Traverse tout ON",
        [38] = "Traverse tout OFF",
        [39] = "Au-dessus de tout ON",
        [40] = "Au-dessus de tout OFF",
        [41] = "Modifier l’apparence",
        [42] = "Modifier l’opacité",
        [43] = "Modifier le mode de fusion",
        [44] = "Jouer un effet sonore (SE)",
        [45] = "Insérer un script"
    };

    public static Dictionary<int, TilesetData> DecodeTilesets(byte[] data)
    {
        var root = RubyMarshalReader.Read(data);
        if (root is not RubyArray arr)
            throw new InvalidOperationException($"Tilesets.rxdata : un RubyArray était attendu, reçu : {root.GetType().Name}");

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
        byte[]? statesData)
    {
        IReadOnlyDictionary<int, string> switches = new Dictionary<int, string>();
        IReadOnlyDictionary<int, string> variables = new Dictionary<int, string>();

        if (systemData != null)
        {
            var system = RubyMarshalReader.Read(systemData);
            if (system is not RubyObject systemObject)
                throw new InvalidOperationException($"System.rxdata : un RubyObject était attendu à la racine, reçu : {system.GetType().Name}");

            switches = DecodeIndexedNames(systemObject.GetInstanceVariable<RubyArray>("switches"));
            variables = DecodeIndexedNames(systemObject.GetInstanceVariable<RubyArray>("variables"));
        }

        return new ProjectDatabaseNames
        {
            Switches = switches,
            Variables = variables,
            Items = DecodeDatabaseNames(itemsData, "Items.rxdata"),
            Weapons = DecodeDatabaseNames(weaponsData, "Weapons.rxdata"),
            Armors = DecodeDatabaseNames(armorsData, "Armors.rxdata"),
            Skills = DecodeDatabaseNames(skillsData, "Skills.rxdata"),
            States = DecodeDatabaseNames(statesData, "States.rxdata")
        };
    }

    private static IReadOnlyDictionary<int, string> DecodeDatabaseNames(byte[]? data, string fileName)
    {
        if (data == null)
            return new Dictionary<int, string>();

        var root = RubyMarshalReader.Read(data);
        if (root is not RubyArray array)
            throw new InvalidOperationException($"{fileName} : un RubyArray était attendu à la racine, reçu : {root.GetType().Name}");

        var names = new Dictionary<int, string>();
        for (var id = 0; id < array.Count; id++)
        {
            if (array[id] is RubyObject item &&
                item.GetInstanceVariable<RubyString>("name") is { Text.Length: > 0 } name)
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
            if (array[id] is RubyString { Text.Length: > 0 } name)
                names[id] = name.Text;
        }

        return names;
    }
}
