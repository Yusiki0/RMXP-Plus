using System.Text;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class EventEditingTests
{
    [Fact]
    public void MarshalWriter_PreservesObjectReferencesAndFixnums()
    {
        var sharedString = new RubyString("shared");
        var root = new RubyArray();
        root.Elements.Add(sharedString);
        root.Elements.Add(sharedString);
        root.Elements.Add(root);
        foreach (var value in new long[] { -123, -122, -1, 0, 1, 122, 123, 255, 32768, -32769, int.MaxValue, int.MinValue })
            root.Elements.Add(new RubyFixnum(value));

        var decoded = Assert.IsType<RubyArray>(RubyMarshalReader.Read(RubyMarshalWriter.Write(root)));

        Assert.Same(decoded[0], decoded[1]);
        Assert.Same(decoded, decoded[2]);
        Assert.Equal(
            new long[] { -123, -122, -1, 0, 1, 122, 123, 255, 32768, -32769, int.MaxValue, int.MinValue },
            decoded.Elements.Skip(3).Cast<RubyFixnum>().Select(value => value.Value));
    }

    [Fact]
    public void DecodeMap_ClassifiesCommandsAndExtractsRubyScript()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));
        commands.Elements.Add(CreateCommand(101, "Dialogue text"));
        commands.Elements.Add(CreateCommand(355, "puts \"Hello\""));
        commands.Elements.Add(CreateCommand(655, ""));
        commands.Elements.Add(CreateCommand(655, "puts :world"));
        commands.Elements.Add(CreateCommand(355, "puts :separate"));

        var map = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1);
        var decodedCommands = map.Events[7].Pages[0].Commands;

        Assert.Equal("Dialogue", decodedCommands[0].Category);
        var scripts = decodedCommands.Skip(1).ToArray();
        Assert.Equal(2, scripts.Length);
        var scriptCommand = scripts[0];
        Assert.Equal(355, scriptCommand.Code);
        Assert.Equal("Script", scriptCommand.Category);
        Assert.Equal("Script Ruby", scriptCommand.DisplayText);
        Assert.Equal($"puts \"Hello\"{Environment.NewLine}{Environment.NewLine}puts :world", scriptCommand.ScriptText);
        Assert.Equal("puts :separate", scripts[1].ScriptText);
    }

    [Fact]
    public void DecodeMap_UsesShortNamesForLabelAndAudioCommands()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));
        foreach (var code in new[] { 108, 118, 119, 225, 241, 242, 245, 246, 249, 250, 251, 408 })
            commands.Elements.Add(CreateCommand(code));

        var decodedCommands = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1)
            .Events[7].Pages[0].Commands;

        Assert.Equal(
            new[]
            {
                "Commentaire", "Étiquette", "Aller à l'étiquette", "Secouer écran",
                "Lire BGM", "Fondu BGM", "Lire BGS", "Fondu BGS", "Lire ME", "Lire SE", "Arrêter SE",
                "Suite du commentaire"
            },
            decodedCommands.Select(command => command.DisplayText));
        Assert.DoesNotContain(decodedCommands, command => command.DisplayText.StartsWith("Commande ", StringComparison.Ordinal));
    }

    [Fact]
    public void DecodeCommandRows_GroupsContinuationLinesAndSeparatesNameFromSettings()
    {
        RubyObject Line(int code, string text)
        {
            var command = CreateCommand(code);
            Assert.IsType<RubyArray>(command.GetInstanceVariable("parameters")).Elements.Add(new RubyString(text));
            return command;
        }
        var list = new RubyArray();
        list.Elements.AddRange([Line(101, "Un"), Line(401, "Deux"), Line(101, "Trois"), Line(108, "Note"), Line(408, "suite"), CreateCommand(0)]);

        var rows = RpgMakerDecoder.DecodeCommandRows(list, null);

        Assert.Equal(new[] { ("Message", "Un\nDeux", 0), ("Message", "Trois", 2), ("Commentaire", "Note\nsuite", 3), ("", "", 5) },
            rows.Select(r => (r.Title, r.Details, r.RawIndex)));
    }

    [Fact]
    public void DecodeMap_ShowsAudioFileNameVolumeAndPitch()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));

        var audio = new RubyObject("RPG::AudioFile");
        audio.InstanceVariables["@name"] = new RubyString("TownTheme");
        audio.InstanceVariables["@volume"] = new RubyFixnum(80);
        audio.InstanceVariables["@pitch"] = new RubyFixnum(100);
        var playBgm = CreateCommand(241);
        Assert.IsType<RubyArray>(playBgm.GetInstanceVariable("parameters")).Elements.Add(audio);
        commands.Elements.Add(playBgm);

        var decoded = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1).Events[7].Pages[0].Commands;
        var command = Assert.Single(decoded.Where(item => item.Code == 241));

        Assert.Contains("TownTheme", command.DisplayText);
        Assert.Contains("volume 80", command.DisplayText);
        Assert.Contains("tonalité 100", command.DisplayText);
        Assert.DoesNotContain("Object(RPG::AudioFile)", command.DisplayText);
    }

    [Fact]
    public void DecodeMap_ShowsSwitchAndVariableNamesInCommands()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));

        commands.Elements.Add(CreateCommandWithParameters(121, 1, 1, 0));
        commands.Elements.Add(CreateCommandWithParameters(121, 1, 1, 1));
        commands.Elements.Add(CreateCommandWithParameters(122, 1, 1, 0, 0, 50));
        commands.Elements.Add(CreateCommandWithParameters(111, 0, 1, 0));

        var names = new ProjectDatabaseNames
        {
            Switches = new Dictionary<int, string> { [1] = "Porte ouverte" },
            Variables = new Dictionary<int, string> { [1] = "Or" }
        };
        var decodedCommands = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1, names)
            .Events[7].Pages[0].Commands;

        Assert.Contains("Porte ouverte", decodedCommands[0].DisplayText);
        Assert.Contains("Activé", decodedCommands[0].DisplayText);
        Assert.Equal(1, decodedCommands[0].DisplayText.Split("Porte ouverte").Length - 1);
        Assert.Contains("Porte ouverte", decodedCommands[1].DisplayText);
        Assert.Contains("Désactivé", decodedCommands[1].DisplayText);
        Assert.Contains("Or (#1) = Valeur 50", decodedCommands[2].DisplayText);
        Assert.Contains("Porte ouverte", decodedCommands[3].DisplayText);
    }

    [Fact]
    public void DecodeMap_FormatsVariableOperationsAndOperandTypes()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));
        foreach (var operation in Enumerable.Range(0, 6))
            commands.Elements.Add(CreateCommandWithParameters(122, 2, 2, operation, 0, 7));
        var operandsByType = new[]
        {
            new[] { 0, 7 }, new[] { 1, 2 }, new[] { 2, 3, 4 }, new[] { 3, 3 },
            new[] { 4, 3, 4 }, new[] { 5, 3, 3 }, new[] { 6, 3, 4 }, new[] { 7, 1 }
        };
        foreach (var operand in operandsByType)
            commands.Elements.Add(CreateCommandWithParameters(122, [2, 2, 0, .. operand]));

        var names = new ProjectDatabaseNames
        {
            Variables = new Dictionary<int, string> { [2] = "Compteur" },
            Items = new Dictionary<int, string> { [3] = "Potion" }
        };
        var decodedCommands = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1, names)
            .Events[7].Pages[0].Commands;

        Assert.Equal(
            new[] { "=", "+=", "-=", "*=", "/=", "%=" },
            decodedCommands.Take(6).Select(command => command.DisplayText.Split(')')[1].Trim().Split(' ')[0]));
        var operands = decodedCommands.Skip(6).Select(command => command.DisplayText).ToArray();
        Assert.Contains("Valeur 7", operands[0]);
        Assert.Contains("Variable Compteur (#2)", operands[1]);
        Assert.Contains("Valeur aléatoire entre 3 et 4", operands[2]);
        Assert.Contains("Nombre d'objets Potion (#3)", operands[3]);
        Assert.Contains("Allié #3 · PV max", operands[4]);
        Assert.Contains("Ennemi #3 · PM max", operands[5]);
        Assert.Contains("Événement #3 · Coordonnée écran Y", operands[6]);
        Assert.Contains("Autre · Nombre d'alliés", operands[7]);
    }

    [Fact]
    public void DecodeMap_MarksAndIndentsStructuredEventCommands()
    {
        var root = CreateMapGraph(withPage: true);
        var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
        var eventObject = Assert.IsType<RubyObject>(events[7L]);
        var page = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
        var commands = Assert.IsType<RubyArray>(page.GetInstanceVariable("list"));
        commands.Elements.Add(CreateCommand(111, indent: 0));
        commands.Elements.Add(CreateCommand(101, indent: 1));
        commands.Elements.Add(CreateCommand(411, indent: 0));
        commands.Elements.Add(CreateCommand(112, indent: 1));
        commands.Elements.Add(CreateCommand(113, indent: 2));
        commands.Elements.Add(CreateCommand(413, indent: 1));
        commands.Elements.Add(CreateCommand(412, indent: 0));
        commands.Elements.Add(CreateCommand(102, indent: 0));
        commands.Elements.Add(CreateCommand(402, indent: 1));
        commands.Elements.Add(CreateCommand(403, indent: 1));
        commands.Elements.Add(CreateCommand(404, indent: 0));

        var decodedCommands = RpgMakerDecoder.DecodeMap(RubyMarshalWriter.Write(root), 1)
            .Events[7].Pages[0].Commands;

        Assert.Equal(("Start", "CONDITION", 0), (
            decodedCommands[0].StructureRole,
            decodedCommands[0].StructureLabel,
            decodedCommands[0].Indent));
        Assert.True(decodedCommands[1].HasIndent);
        Assert.Equal(("Branch", "SINON"), (decodedCommands[2].StructureRole, decodedCommands[2].StructureLabel));
        Assert.Equal(("Start", "BOUCLE"), (decodedCommands[3].StructureRole, decodedCommands[3].StructureLabel));
        Assert.Equal(("LoopControl", "BOUCLE"), (decodedCommands[4].StructureRole, decodedCommands[4].StructureLabel));
        Assert.Equal(("End", "RÉPÉTER"), (decodedCommands[5].StructureRole, decodedCommands[5].StructureLabel));
        Assert.Equal(("End", "FIN"), (decodedCommands[6].StructureRole, decodedCommands[6].StructureLabel));
        Assert.Equal(("Start", "CHOIX"), (decodedCommands[7].StructureRole, decodedCommands[7].StructureLabel));
        Assert.Equal(("Branch", "CAS"), (decodedCommands[8].StructureRole, decodedCommands[8].StructureLabel));
        Assert.True(decodedCommands[9].IsInsertionSlot);
        Assert.Equal(("Branch", "ANNULATION"), (decodedCommands[10].StructureRole, decodedCommands[10].StructureLabel));
        Assert.True(decodedCommands[11].IsInsertionSlot);
        Assert.Equal(("End", "FIN"), (decodedCommands[12].StructureRole, decodedCommands[12].StructureLabel));
    }

    [Fact]
    public void SaveEventChanges_CreatesBackupAndPreservesUneditedData()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), $"RpgMakerXP-event-edit-{Guid.NewGuid():N}");
        var dataDirectory = Path.Combine(projectRoot, "Data");
        Directory.CreateDirectory(dataDirectory);

        try
        {
            var mapPath = Path.Combine(dataDirectory, "Map001.rxdata");
            var originalBytes = RubyMarshalWriter.Write(CreateMapGraph());
            File.WriteAllBytes(mapPath, originalBytes);

            var backupPath = ProjectService.SaveEventChanges(projectRoot, 1, 7, "Café", 2, 1);

            Assert.True(File.Exists(backupPath));
            Assert.Equal(originalBytes, File.ReadAllBytes(backupPath));

            var updatedBytes = File.ReadAllBytes(mapPath);
            var updated = ProjectService.LoadMap(projectRoot, 1);
            var editedEvent = updated.Events[7];
            Assert.Equal("Café", editedEvent.Name);
            Assert.Equal(2, editedEvent.X);
            Assert.Equal(1, editedEvent.Y);
            Assert.Equal(3, updated.Width);
            Assert.Equal(2, updated.Height);

            var root = Assert.IsType<RubyObject>(RubyMarshalReader.Read(updatedBytes));
            var unknownValues = Assert.IsType<RubyArray>(root.GetInstanceVariable("project_specific_data"));
            Assert.Equal("keep this", Assert.IsType<RubyString>(unknownValues[0]).Text);
            Assert.Equal(12345, Assert.IsType<RubyFixnum>(unknownValues[1]).Value);

            var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
            var eventObject = Assert.IsType<RubyObject>(events[7L]);
            Assert.Equal("untouched", Assert.IsType<RubyString>(eventObject.GetInstanceVariable("custom_field")).Text);
        }
        finally
        {
            if (Directory.Exists(projectRoot))
                Directory.Delete(projectRoot, recursive: true);
        }
    }

    [Fact]
    public void SaveEventChanges_RejectsOutOfBoundsPositionWithoutChangingMap()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), $"RpgMakerXP-event-edit-{Guid.NewGuid():N}");
        var dataDirectory = Path.Combine(projectRoot, "Data");
        Directory.CreateDirectory(dataDirectory);

        try
        {
            var mapPath = Path.Combine(dataDirectory, "Map001.rxdata");
            var originalBytes = RubyMarshalWriter.Write(CreateMapGraph());
            File.WriteAllBytes(mapPath, originalBytes);

            Assert.Throws<ArgumentOutOfRangeException>(
                () => ProjectService.SaveEventChanges(projectRoot, 1, 7, "Changed", 3, 1));

            Assert.Equal(originalBytes, File.ReadAllBytes(mapPath));
            Assert.Empty(Directory.EnumerateFiles(dataDirectory, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(projectRoot))
                Directory.Delete(projectRoot, recursive: true);
        }
    }

    [Fact]
    public void SaveEventEdits_UpdatesMultipleEventsInOneMapSave()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), $"RpgMakerXP-event-edit-{Guid.NewGuid():N}");
        var dataDirectory = Path.Combine(projectRoot, "Data");
        Directory.CreateDirectory(dataDirectory);

        try
        {
            var mapPath = Path.Combine(dataDirectory, "Map001.rxdata");
            var root = CreateMapGraph();
            var events = Assert.IsType<RubyHash>(root.GetInstanceVariable("events"));
            var secondEvent = new RubyObject("RPG::Event");
            secondEvent.InstanceVariables["@id"] = new RubyFixnum(8);
            secondEvent.InstanceVariables["@name"] = new RubyString("Second");
            secondEvent.InstanceVariables["@x"] = new RubyFixnum(0);
            secondEvent.InstanceVariables["@y"] = new RubyFixnum(0);
            secondEvent.InstanceVariables["@pages"] = new RubyArray();
            events.Entries.Add(new KeyValuePair<RubyValue, RubyValue>(new RubyFixnum(8), secondEvent));
            File.WriteAllBytes(mapPath, RubyMarshalWriter.Write(root));

            var backupPath = ProjectService.SaveEventEdits(projectRoot, 1, new Dictionary<int, EventEdit>
            {
                [7] = new() { Name = "First edited", X = 1, Y = 0 },
                [8] = new() { Name = "Second edited", X = 2, Y = 1 }
            });

            Assert.True(File.Exists(backupPath));
            var map = ProjectService.LoadMap(projectRoot, 1);
            Assert.Equal(("First edited", 1, 0), (map.Events[7].Name, map.Events[7].X, map.Events[7].Y));
            Assert.Equal(("Second edited", 2, 1), (map.Events[8].Name, map.Events[8].X, map.Events[8].Y));
        }
        finally
        {
            if (Directory.Exists(projectRoot))
                Directory.Delete(projectRoot, recursive: true);
        }
    }

    [Fact]
    public void SaveEventChanges_EditsPageSettingsAndPreservesUnknownPageData()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), $"RpgMakerXP-event-edit-{Guid.NewGuid():N}");
        var dataDirectory = Path.Combine(projectRoot, "Data");
        Directory.CreateDirectory(dataDirectory);

        try
        {
            var mapPath = Path.Combine(dataDirectory, "Map001.rxdata");
            var originalBytes = RubyMarshalWriter.Write(CreateMapGraph(withPage: true));
            File.WriteAllBytes(mapPath, originalBytes);
            var edit = new EventPageEdit
            {
                Switch1Valid = true,
                Switch1Id = 12,
                Switch2Valid = true,
                Switch2Id = 23,
                VariableValid = true,
                VariableId = 34,
                VariableValue = 56,
                SelfSwitchValid = true,
                SelfSwitch = "C",
                TileId = 0,
                CharacterName = "NewSprite",
                CharacterHue = 90,
                Direction = 8,
                Pattern = 2,
                Opacity = 200,
                BlendType = 1,
                MoveType = 2,
                MoveSpeed = 4,
                MoveFrequency = 5,
                WalkAnime = false,
                StepAnime = true,
                DirectionFix = true,
                Through = true,
                AlwaysOnTop = true,
                Trigger = 4
            };

            ProjectService.SaveEventChanges(projectRoot, 1, 7, "Edited event", 1, 1, 1, edit);

            var map = ProjectService.LoadMap(projectRoot, 1);
            var page = Assert.Single(map.Events[7].Pages);
            Assert.Equal(edit.Switch1Id, page.Switch1Id);
            Assert.Equal(edit.Switch2Id, page.Switch2Id);
            Assert.Equal(edit.VariableId, page.VariableId);
            Assert.Equal(edit.VariableValue, page.VariableValue);
            Assert.Equal(edit.SelfSwitch, page.SelfSwitch);
            Assert.Equal(edit.CharacterName, page.CharacterName);
            Assert.Equal(edit.CharacterHue, page.CharacterHue);
            Assert.Equal(edit.Direction, page.Direction);
            Assert.Equal(edit.Pattern, page.Pattern);
            Assert.Equal(edit.Opacity, page.Opacity);
            Assert.Equal(edit.BlendType, page.BlendType);
            Assert.Equal(edit.MoveType, page.MoveType);
            Assert.Equal(edit.MoveSpeed, page.MoveSpeed);
            Assert.Equal(edit.MoveFrequency, page.MoveFrequency);
            Assert.Equal(edit.WalkAnime, page.WalkAnime);
            Assert.Equal(edit.StepAnime, page.StepAnime);
            Assert.Equal(edit.DirectionFix, page.DirectionFix);
            Assert.Equal(edit.Through, page.Through);
            Assert.Equal(edit.AlwaysOnTop, page.AlwaysOnTop);
            Assert.Equal(edit.Trigger, page.Trigger);

            var root = Assert.IsType<RubyObject>(RubyMarshalReader.Read(File.ReadAllBytes(mapPath)));
            var eventObject = Assert.IsType<RubyObject>(Assert.IsType<RubyHash>(root.GetInstanceVariable("events"))[7L]);
            var pageObject = Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(eventObject.GetInstanceVariable("pages"))[0]);
            Assert.Equal("preserve page field", Assert.IsType<RubyString>(pageObject.GetInstanceVariable("extension_data")).Text);
            Assert.Equal("preserve condition field",
                Assert.IsType<RubyString>(Assert.IsType<RubyObject>(pageObject.GetInstanceVariable("condition"))
                    .GetInstanceVariable("extension_data")).Text);
            Assert.Equal("preserve graphic field",
                Assert.IsType<RubyString>(Assert.IsType<RubyObject>(pageObject.GetInstanceVariable("graphic"))
                    .GetInstanceVariable("extension_data")).Text);
        }
        finally
        {
            if (Directory.Exists(projectRoot))
                Directory.Delete(projectRoot, recursive: true);
        }
    }

    private static RubyObject CreateMapGraph(bool withPage = false)
    {
        var pageArray = new RubyArray();
        if (withPage)
        {
            var condition = new RubyObject("RPG::Event::Page::Condition");
            condition.InstanceVariables["@switch1_valid"] = RubyBool.False;
            condition.InstanceVariables["@switch1_id"] = new RubyFixnum(1);
            condition.InstanceVariables["@switch2_valid"] = RubyBool.False;
            condition.InstanceVariables["@switch2_id"] = new RubyFixnum(1);
            condition.InstanceVariables["@variable_valid"] = RubyBool.False;
            condition.InstanceVariables["@variable_id"] = new RubyFixnum(1);
            condition.InstanceVariables["@variable_value"] = new RubyFixnum(0);
            condition.InstanceVariables["@self_switch_valid"] = RubyBool.False;
            condition.InstanceVariables["@self_switch_ch"] = new RubyString("A");
            condition.InstanceVariables["@extension_data"] = new RubyString("preserve condition field");

            var graphic = new RubyObject("RPG::Event::Page::Graphic");
            graphic.InstanceVariables["@tile_id"] = new RubyFixnum(0);
            graphic.InstanceVariables["@character_name"] = new RubyString("OldSprite");
            graphic.InstanceVariables["@character_hue"] = new RubyFixnum(0);
            graphic.InstanceVariables["@direction"] = new RubyFixnum(2);
            graphic.InstanceVariables["@pattern"] = new RubyFixnum(0);
            graphic.InstanceVariables["@opacity"] = new RubyFixnum(255);
            graphic.InstanceVariables["@blend_type"] = new RubyFixnum(0);
            graphic.InstanceVariables["@extension_data"] = new RubyString("preserve graphic field");

            var page = new RubyObject("RPG::Event::Page");
            page.InstanceVariables["@condition"] = condition;
            page.InstanceVariables["@graphic"] = graphic;
            page.InstanceVariables["@move_type"] = new RubyFixnum(0);
            page.InstanceVariables["@move_speed"] = new RubyFixnum(3);
            page.InstanceVariables["@move_frequency"] = new RubyFixnum(3);
            page.InstanceVariables["@walk_anime"] = RubyBool.True;
            page.InstanceVariables["@step_anime"] = RubyBool.False;
            page.InstanceVariables["@direction_fix"] = RubyBool.False;
            page.InstanceVariables["@through"] = RubyBool.False;
            page.InstanceVariables["@always_on_top"] = RubyBool.False;
            page.InstanceVariables["@trigger"] = new RubyFixnum(0);
            page.InstanceVariables["@list"] = new RubyArray();
            page.InstanceVariables["@extension_data"] = new RubyString("preserve page field");
            pageArray.Elements.Add(page);
        }

        var eventObject = new RubyObject("RPG::Event");
        eventObject.InstanceVariables["@id"] = new RubyFixnum(7);
        eventObject.InstanceVariables["@name"] = new RubyString("Old name");
        eventObject.InstanceVariables["@x"] = new RubyFixnum(0);
        eventObject.InstanceVariables["@y"] = new RubyFixnum(1);
        eventObject.InstanceVariables["@pages"] = pageArray;
        eventObject.InstanceVariables["@custom_field"] = new RubyString("untouched");

        var events = new RubyHash();
        events.Entries.Add(new KeyValuePair<RubyValue, RubyValue>(new RubyFixnum(7), eventObject));

        var projectSpecificData = new RubyArray();
        projectSpecificData.Elements.Add(new RubyString("keep this"));
        projectSpecificData.Elements.Add(new RubyFixnum(12345));

        var map = new RubyObject("RPG::Map");
        map.InstanceVariables["@tileset_id"] = new RubyFixnum(1);
        map.InstanceVariables["@width"] = new RubyFixnum(3);
        map.InstanceVariables["@height"] = new RubyFixnum(2);
        map.InstanceVariables["@data"] = new RubyUserDefined("Table", CreateRgssTablePayload(3, 2, 3));
        map.InstanceVariables["@events"] = events;
        map.InstanceVariables["@project_specific_data"] = projectSpecificData;
        return map;
    }

    private static RubyObject CreateCommand(int code, string parameter = "", int indent = 0)
    {
        var parameters = new RubyArray();
        if (parameter.Length > 0)
            parameters.Elements.Add(new RubyString(parameter));
        var command = new RubyObject("RPG::EventCommand");
        command.InstanceVariables["@code"] = new RubyFixnum(code);
        command.InstanceVariables["@indent"] = new RubyFixnum(indent);
        command.InstanceVariables["@parameters"] = parameters;
        return command;
    }

    private static RubyObject CreateCommandWithParameters(int code, params int[] values)
    {
        var command = CreateCommand(code);
        var parameters = Assert.IsType<RubyArray>(command.GetInstanceVariable("parameters"));
        parameters.Elements.AddRange(values.Select(value => (RubyValue)new RubyFixnum(value)));
        return command;
    }

    private static byte[] CreateRgssTablePayload(int width, int height, int depth)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(3);
        writer.Write(width);
        writer.Write(height);
        writer.Write(depth);
        writer.Write(width * height * depth);
        for (var i = 0; i < width * height * depth; i++)
            writer.Write((short)0);
        return stream.ToArray();
    }
}
