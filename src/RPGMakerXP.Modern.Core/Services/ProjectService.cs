using System.Text.RegularExpressions;
using System.Text;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public sealed class ProjectService
{
    public static RpgMakerProject LoadProject(string inputPath, string? explicitRtpPath = null)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
            throw new ArgumentException("Le chemin du projet ne peut pas être vide.", nameof(inputPath));

        var rootPath = ResolveRootDirectory(inputPath);
        if (!Directory.Exists(rootPath))
            throw new DirectoryNotFoundException($"Le dossier racine spécifié n'existe pas : {rootPath}");

        var diagnostics = new List<string>();
        var missingAssets = new List<string>();

        var rxprojPath = Path.Combine(rootPath, "Game.rxproj");
        var iniPath = Path.Combine(rootPath, "Game.ini");
        var dataDir = Path.Combine(rootPath, "Data");

        if (!File.Exists(rxprojPath))
            diagnostics.Add("AVERTISSEMENT : 'Game.rxproj' est introuvable à la racine.");
        if (!File.Exists(iniPath))
            diagnostics.Add("AVERTISSEMENT : 'Game.ini' est introuvable à la racine.");
        if (!Directory.Exists(dataDir))
            diagnostics.Add("AVERTISSEMENT : Le dossier 'Data' est introuvable à la racine.");

        // Détection du nom du projet
        var projectName = Path.GetFileName(rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (File.Exists(iniPath))
        {
            try
            {
                var lines = File.ReadAllLines(iniPath);
                foreach (var line in lines)
                {
                    if (line.Trim().StartsWith("Title=", StringComparison.OrdinalIgnoreCase))
                    {
                        var t = line.Trim()["Title=".Length..].Trim();
                        if (!string.IsNullOrEmpty(t)) projectName = t;
                    }
                }
            }
            catch { }
        }

        // Détection de la version
        var version = DetectVersion(rxprojPath, iniPath);

        // Détection du RTP
        var resolver = new AssetResolver(rootPath, explicitRtpPath);
        var rtpPath = resolver.RtpPath;
        var rtpName = AssetResolver.GetRtpNameFromIni(rootPath) ?? "Standard";

        if (!string.IsNullOrEmpty(rtpPath))
        {
            diagnostics.Add($"RTP détecté : {rtpName} à '{rtpPath}'.");
        }
        else
        {
            diagnostics.Add($"AVERTISSEMENT : RTP '{rtpName}' non résolu. Les ressources du projet local seront prioritaires.");
        }

        // Chargement de MapInfos.rxdata
        var mapInfosPath = Path.Combine(dataDir, "MapInfos.rxdata");
        var maps = new List<MapInfo>();
        if (File.Exists(mapInfosPath))
        {
            try
            {
                var data = File.ReadAllBytes(mapInfosPath);
                maps = RpgMakerDecoder.DecodeMapInfos(data);
                diagnostics.Add($"{maps.Count} carte(s) répertoriée(s) dans MapInfos.rxdata.");
            }
            catch (Exception ex)
            {
                diagnostics.Add($"ERREUR lors de la lecture de MapInfos.rxdata : {ex.Message}");
            }
        }
        else
        {
            diagnostics.Add("AVERTISSEMENT : 'Data/MapInfos.rxdata' est introuvable.");
        }

        // Chargement de Tilesets.rxdata
        var tilesets = new Dictionary<int, TilesetData>();
        var tilesetsPath = Path.Combine(dataDir, "Tilesets.rxdata");
        if (File.Exists(tilesetsPath))
        {
            try
            {
                var data = File.ReadAllBytes(tilesetsPath);
                tilesets = RpgMakerDecoder.DecodeTilesets(data);
                diagnostics.Add($"{tilesets.Count} tileset(s) chargé(s) depuis Tilesets.rxdata.");
            }
            catch (Exception ex)
            {
                diagnostics.Add($"ERREUR lors de la lecture de Tilesets.rxdata : {ex.Message}");
            }
        }
        else
        {
            diagnostics.Add("AVERTISSEMENT : 'Data/Tilesets.rxdata' est introuvable.");
        }

        ProjectDatabaseNames databaseNames;
        try
        {
            byte[]? ReadOptional(string name)
            {
                var path = Path.Combine(dataDir, name);
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            databaseNames = RpgMakerDecoder.DecodeDatabaseNames(
                ReadOptional("System.rxdata"),
                ReadOptional("Items.rxdata"),
                ReadOptional("Weapons.rxdata"),
                ReadOptional("Armors.rxdata"),
                ReadOptional("Skills.rxdata"),
                ReadOptional("States.rxdata"));
            diagnostics.Add($"Noms de base chargés : {databaseNames.Switches.Count} interrupteur(s), {databaseNames.Variables.Count} variable(s), {databaseNames.Items.Count} objet(s).");
        }
        catch (Exception ex)
        {
            databaseNames = new ProjectDatabaseNames();
            diagnostics.Add($"AVERTISSEMENT : impossible de charger les noms de la base : {ex.Message}");
        }

        // Enrich database names with map titles from MapInfos for teleport / transfer selectors.
        if (maps.Count > 0)
        {
            databaseNames = new ProjectDatabaseNames
            {
                Switches = databaseNames.Switches,
                Variables = databaseNames.Variables,
                Items = databaseNames.Items,
                Weapons = databaseNames.Weapons,
                Armors = databaseNames.Armors,
                Skills = databaseNames.Skills,
                States = databaseNames.States,
                Maps = maps.ToDictionary(m => m.Id, m => m.Name)
            };
        }

        return new RpgMakerProject
        {
            RootPath = rootPath,
            ProjectFilePath = File.Exists(rxprojPath) ? rxprojPath : (File.Exists(iniPath) ? iniPath : rootPath),
            ProjectName = projectName,
            DetectedVersion = version,
            RtpName = rtpName,
            RtpPath = rtpPath,
            Maps = maps,
            Tilesets = tilesets,
            DatabaseNames = databaseNames,
            Diagnostics = diagnostics,
            MissingAssets = missingAssets
        };
    }

    public static MapData LoadMap(string projectRoot, int mapId, ProjectDatabaseNames? databaseNames = null)
    {
        // During an editing session, return the staged in-memory map rather than the on-disk copy.
        if (EventMapEditor.HasPendingChanges(projectRoot, mapId))
            return EventMapEditor.LoadPendingMap(projectRoot, mapId, databaseNames);

        var mapFileName = $"Map{mapId:D3}.rxdata";
        var mapPath = Path.Combine(projectRoot, "Data", mapFileName);

        if (!File.Exists(mapPath))
            throw new FileNotFoundException($"Le fichier de carte est introuvable : {mapPath}", mapPath);

        var data = File.ReadAllBytes(mapPath);
        return RpgMakerDecoder.DecodeMap(data, mapId, databaseNames);
    }

    public static string SaveEventChanges(
        string projectRoot,
        int mapId,
        int eventId,
        string name,
        int x,
        int y,
        int? pageIndex = null,
        EventPageEdit? pageEdit = null,
        IReadOnlyDictionary<int, EventPageEdit>? pageEdits = null)
    {
        var edits = new Dictionary<int, EventPageEdit>();
        if (pageEdit != null)
        {
            if (pageIndex is null or < 1)
                throw new ArgumentOutOfRangeException(nameof(pageIndex), "L'index de page doit être supérieur ou égal à 1.");
            edits[pageIndex.Value] = pageEdit;
        }
        if (pageEdits != null)
        {
            foreach (var (index, edit) in pageEdits)
                edits[index] = edit;
        }

        return SaveEventEdits(projectRoot, mapId, new Dictionary<int, EventEdit>
        {
            [eventId] = new EventEdit
            {
                Name = name,
                X = x,
                Y = y,
                PageEdits = edits
            }
        });
    }

    public static string SaveEventEdits(
        string projectRoot,
        int mapId,
        IReadOnlyDictionary<int, EventEdit> eventEdits)
    {
        if (eventEdits.Count == 0)
            throw new ArgumentException("Au moins un événement modifié est nécessaire.", nameof(eventEdits));

        var mapPath = Path.Combine(projectRoot, "Data", $"Map{mapId:D3}.rxdata");
        if (!File.Exists(mapPath))
            throw new FileNotFoundException($"Le fichier de carte est introuvable : {mapPath}", mapPath);

        var originalBytes = File.ReadAllBytes(mapPath);
        var root = RubyMarshalReader.Read(originalBytes) as RubyObject
            ?? throw new InvalidOperationException($"Map{mapId:D3}.rxdata : un RPG::Map était attendu.");
        var map = RpgMakerDecoder.DecodeMap(originalBytes, mapId);

        if (root.GetInstanceVariable("events") is not RubyHash events)
            throw new InvalidDataException($"Map{mapId:D3}.rxdata : la table des événements est absente ou invalide.");

        foreach (var (eventId, edit) in eventEdits)
        {
            if (edit.X < 0 || edit.X >= map.Width)
                throw new ArgumentOutOfRangeException(nameof(eventEdits), $"X de l'événement EV{eventId:D3} doit être compris entre 0 et {map.Width - 1}.");
            if (edit.Y < 0 || edit.Y >= map.Height)
                throw new ArgumentOutOfRangeException(nameof(eventEdits), $"Y de l'événement EV{eventId:D3} doit être compris entre 0 et {map.Height - 1}.");
            if (events[(long)eventId] is not RubyObject eventObject)
                throw new KeyNotFoundException($"L'événement EV{eventId:D3} est introuvable dans Map{mapId:D3}.");

            var oldName = eventObject.GetInstanceVariable<RubyString>("name")
                ?? throw new InvalidOperationException($"Le nom de l'événement EV{eventId:D3} est absent ou invalide.");
            if (string.IsNullOrWhiteSpace(edit.Name) && oldName.Text != edit.Name)
                throw new ArgumentException($"Le nom de l'événement EV{eventId:D3} ne peut pas être vide.", nameof(eventEdits));

            eventObject.InstanceVariables["@name"] = CreateEditedString(oldName, edit.Name);
            eventObject.InstanceVariables["@x"] = new RubyFixnum(edit.X);
            eventObject.InstanceVariables["@y"] = new RubyFixnum(edit.Y);

            foreach (var (editedPageIndex, editedPage) in edit.PageEdits)
                ApplyPageEdit(eventObject, editedPageIndex, editedPage, mapId, eventId);
        }

        var updatedBytes = RubyMarshalWriter.Write(root);
        var verifiedMap = RpgMakerDecoder.DecodeMap(updatedBytes, mapId);
        foreach (var (eventId, edit) in eventEdits)
        {
            if (!verifiedMap.Events.TryGetValue(eventId, out var verifiedEvent) ||
                verifiedEvent.Name != edit.Name || verifiedEvent.X != edit.X || verifiedEvent.Y != edit.Y)
                throw new InvalidDataException($"La vérification après sérialisation a échoué pour l'événement EV{eventId:D3}.");

            foreach (var (editedPageIndex, editedPage) in edit.PageEdits)
            {
                if (verifiedEvent.Pages.Count < editedPageIndex ||
                    !PageMatches(verifiedEvent.Pages[editedPageIndex - 1], editedPage))
                {
                    throw new InvalidDataException($"La vérification après sérialisation a échoué pour la page {editedPageIndex} de l'événement EV{eventId:D3}.");
                }
            }
        }

        var directory = Path.GetDirectoryName(mapPath)!;
        var tempPath = Path.Combine(directory, $".Map{mapId:D3}.{Guid.NewGuid():N}.tmp");
        var backupPath = Path.Combine(directory, $"Map{mapId:D3}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.{Guid.NewGuid():N}.bak");
        try
        {
            File.WriteAllBytes(tempPath, updatedBytes);
            File.Replace(tempPath, mapPath, backupPath);
            return backupPath;
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    private static void ApplyPageEdit(RubyObject eventObject, int pageIndex, EventPageEdit edit, int mapId, int eventId)
    {
        if (eventObject.GetInstanceVariable("pages") is not RubyArray pages ||
            pageIndex < 1 ||
            pageIndex > pages.Elements.Count ||
            pages.Elements[pageIndex - 1] is not RubyObject page)
        {
            throw new KeyNotFoundException($"La page {pageIndex} de l'événement EV{eventId:D3} est introuvable dans Map{mapId:D3}.");
        }

        if (edit.Switch1Id < 0 || edit.Switch2Id < 0 || edit.VariableId < 0 ||
            edit.VariableValue < 0 || edit.TileId < 0 || edit.CharacterHue < 0 ||
            edit.Pattern is < 0 or > 255 ||
            edit.Opacity is < 0 or > 255 || edit.BlendType is < 0 or > 255 ||
            edit.MoveType is < 0 or > 255 || edit.MoveSpeed is < 0 or > 255 ||
            edit.MoveFrequency is < 0 or > 255 || edit.Trigger is < 0 or > 255 ||
            edit.Direction is < 0 or > 255 || edit.SelfSwitch.Length != 1)
        {
            throw new ArgumentOutOfRangeException(nameof(edit), "Un ou plusieurs paramètres de page sont hors limites.");
        }

        SetBoolean(page, "condition", "switch1_valid", edit.Switch1Valid);
        SetInteger(page, "condition", "switch1_id", edit.Switch1Id);
        SetBoolean(page, "condition", "switch2_valid", edit.Switch2Valid);
        SetInteger(page, "condition", "switch2_id", edit.Switch2Id);
        SetBoolean(page, "condition", "variable_valid", edit.VariableValid);
        SetInteger(page, "condition", "variable_id", edit.VariableId);
        SetInteger(page, "condition", "variable_value", edit.VariableValue);
        SetBoolean(page, "condition", "self_switch_valid", edit.SelfSwitchValid);
        SetString(page, "condition", "self_switch_ch", edit.SelfSwitch);

        SetInteger(page, "graphic", "tile_id", edit.TileId);
        SetString(page, "graphic", "character_name", edit.CharacterName);
        SetInteger(page, "graphic", "character_hue", edit.CharacterHue);
        SetInteger(page, "graphic", "direction", edit.Direction);
        SetInteger(page, "graphic", "pattern", edit.Pattern);
        SetInteger(page, "graphic", "opacity", edit.Opacity);
        SetInteger(page, "graphic", "blend_type", edit.BlendType);

        SetInteger(page, null, "move_type", edit.MoveType);
        SetInteger(page, null, "move_speed", edit.MoveSpeed);
        SetInteger(page, null, "move_frequency", edit.MoveFrequency);
        SetBoolean(page, null, "walk_anime", edit.WalkAnime);
        SetBoolean(page, null, "step_anime", edit.StepAnime);
        SetBoolean(page, null, "direction_fix", edit.DirectionFix);
        SetBoolean(page, null, "through", edit.Through);
        SetBoolean(page, null, "always_on_top", edit.AlwaysOnTop);
        SetInteger(page, null, "trigger", edit.Trigger);
    }

    private static void SetInteger(RubyObject page, string? nestedObjectName, string propertyName, int value)
    {
        var target = GetPagePropertyTarget(page, nestedObjectName, propertyName);
        target.InstanceVariables["@" + propertyName] = new RubyFixnum(value);
    }

    private static void SetBoolean(RubyObject page, string? nestedObjectName, string propertyName, bool value)
    {
        var target = GetPagePropertyTarget(page, nestedObjectName, propertyName);
        target.InstanceVariables["@" + propertyName] = value ? RubyBool.True : RubyBool.False;
    }

    private static void SetString(RubyObject page, string? nestedObjectName, string propertyName, string value)
    {
        var target = GetPagePropertyTarget(page, nestedObjectName, propertyName);
        var original = target.GetInstanceVariable<RubyString>(propertyName);
        target.InstanceVariables["@" + propertyName] = original == null
            ? new RubyString(value)
            : CreateEditedString(original, value);
    }

    private static RubyObject GetPagePropertyTarget(RubyObject page, string? nestedObjectName, string propertyName)
    {
        if (nestedObjectName == null)
            return page;

        return page.GetInstanceVariable<RubyObject>(nestedObjectName)
            ?? throw new InvalidOperationException($"Le conteneur « {nestedObjectName} » de la page est absent ({propertyName}).");
    }

    private static bool PageMatches(MapEventPage page, EventPageEdit edit) =>
        page.Switch1Valid == edit.Switch1Valid && page.Switch1Id == edit.Switch1Id &&
        page.Switch2Valid == edit.Switch2Valid && page.Switch2Id == edit.Switch2Id &&
        page.VariableValid == edit.VariableValid && page.VariableId == edit.VariableId &&
        page.VariableValue == edit.VariableValue && page.SelfSwitchValid == edit.SelfSwitchValid &&
        page.SelfSwitch == edit.SelfSwitch && page.TileId == edit.TileId &&
        page.CharacterName == edit.CharacterName && page.CharacterHue == edit.CharacterHue &&
        page.Direction == edit.Direction && page.Pattern == edit.Pattern &&
        page.Opacity == edit.Opacity && page.BlendType == edit.BlendType &&
        page.MoveType == edit.MoveType && page.MoveSpeed == edit.MoveSpeed &&
        page.MoveFrequency == edit.MoveFrequency && page.WalkAnime == edit.WalkAnime &&
        page.StepAnime == edit.StepAnime && page.DirectionFix == edit.DirectionFix &&
        page.Through == edit.Through && page.AlwaysOnTop == edit.AlwaysOnTop &&
        page.Trigger == edit.Trigger;

    private static RubyString CreateEditedString(RubyString original, string value)
    {
        var isUtf8 = original.InstanceVariables.TryGetValue("@E", out var encodingFlag) &&
            encodingFlag is RubyBool { Value: true };
        if (!isUtf8)
        {
            try
            {
                _ = new System.Text.UTF8Encoding(false, true).GetString(original.RawBytes);
                isUtf8 = original.RawBytes.Any(b => b >= 0x80);
            }
            catch (System.Text.DecoderFallbackException)
            {
                isUtf8 = false;
            }
        }

        byte[] bytes;
        if (isUtf8)
        {
            bytes = System.Text.Encoding.UTF8.GetBytes(value);
        }
        else
        {
            try
            {
                bytes = System.Text.Encoding.GetEncoding(
                    System.Text.Encoding.Latin1.CodePage,
                    EncoderFallback.ExceptionFallback,
                    DecoderFallback.ExceptionFallback).GetBytes(value);
            }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidOperationException(
                    "Le nom contient des caractères impossibles à encoder avec le jeu de caractères du projet.",
                    ex);
            }
        }

        var edited = new RubyString(bytes);
        foreach (var (name, instanceValue) in original.InstanceVariables)
            edited.InstanceVariables[name] = instanceValue;
        return edited;
    }

    public static string ResolveRootDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath))
        {
            return fullPath;
        }

        if (File.Exists(fullPath))
        {
            var dir = Path.GetDirectoryName(fullPath);
            return dir ?? fullPath;
        }

        return fullPath;
    }

    private static string DetectVersion(string rxprojPath, string iniPath)
    {
        if (File.Exists(rxprojPath))
        {
            try
            {
                var text = File.ReadAllText(rxprojPath);
                var match = Regex.Match(text, @"RPGXP\s+([0-9]+(?:\.[0-9]+)*)", RegexOptions.IgnoreCase);
                if (match.Success) return $"RPGXP {match.Groups[1].Value}";
            }
            catch { }
        }

        if (File.Exists(iniPath))
        {
            try
            {
                var text = File.ReadAllText(iniPath);
                if (text.Contains("RGSS104", StringComparison.OrdinalIgnoreCase)) return "RPGXP 1.03 / RGSS104";
                if (text.Contains("RGSS", StringComparison.OrdinalIgnoreCase)) return "RPGXP / RGSS";
            }
            catch { }
        }

        return "RPGXP (version standard)";
    }
}
