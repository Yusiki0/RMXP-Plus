using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class EventMapEditorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rpgxp-event-editor-" + Guid.NewGuid().ToString("N"));
    public EventMapEditorTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Data"));
        File.WriteAllBytes(Path.Combine(_root, "Data", "Map001.rxdata"), RubyMarshalWriter.Write(CreateMap()));
    }
    [Fact]
    public void CreatesDuplicatesPagesAndCommandsAndRoundTrips()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Café \\V[1]", 1, 1);
        EventMapEditor.AddPage(_root, 1, id);
        EventMapEditor.DuplicatePage(_root, 1, id, 1);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, new EventCommandEdit { Code = 101, Parameters = [new RubyString("Bonjour\n世界")] });
        EventMapEditor.InsertCommand(_root, 1, id, 1, 2, new EventCommandEdit { Code = 777, Parameters = [new RubyString("non pris en charge"), new RubyFixnum(42)] });
        EventMapEditor.DuplicateCommand(_root, 1, id, 1, 2);

        var map = ProjectService.LoadMap(_root, 1);
        var ev = map.Events[id];
        Assert.Equal(("Café \\V[1]", 1, 1), (ev.Name, ev.X, ev.Y));
        Assert.Equal(3, ev.Pages.Count);
        // Edits remain in memory until the explicit save operation.
        EventMapEditor.SavePendingMaps(_root);
        var root = Assert.IsType<RubyObject>(RubyMarshalReader.Read(File.ReadAllBytes(Path.Combine(_root, "Data", "Map001.rxdata"))));
        var commands = Assert.IsType<RubyArray>(Assert.IsType<RubyObject>(Assert.IsType<RubyArray>(Assert.IsType<RubyObject>(Assert.IsType<RubyHash>(root.GetInstanceVariable("events"))[id]).GetInstanceVariable("pages"))[0]).GetInstanceVariable("list"));
        Assert.Equal(new[] { 101, 401, 777, 777, 0 }, commands.Elements.Select(EventCommandList.Code));
        Assert.Equal(777, Assert.IsType<RubyFixnum>(Assert.IsType<RubyObject>(commands[2]).GetInstanceVariable("code")).Value);
        Assert.Equal("non pris en charge", Assert.IsType<RubyString>(Assert.IsType<RubyArray>(Assert.IsType<RubyObject>(commands[3]).GetInstanceVariable("parameters"))[0]).Text);
    }
    [Fact]
    public void EventMutationsAreStagedUntilExplicitSaveAndSupportUndoRedo()
    {
        var originalBytes = File.ReadAllBytes(Path.Combine(_root, "Data", "Map001.rxdata"));
        var id = EventMapEditor.CreateEvent(_root, 1, "En attente", 1, 1);
        Assert.Equal(originalBytes, File.ReadAllBytes(Path.Combine(_root, "Data", "Map001.rxdata")));
        Assert.True(ProjectService.LoadMap(_root, 1).Events.ContainsKey(id));
        Assert.True(EventMapEditor.Undo(_root, 1));
        Assert.False(ProjectService.LoadMap(_root, 1).Events.ContainsKey(id));
        Assert.True(EventMapEditor.Redo(_root, 1));
        Assert.True(ProjectService.LoadMap(_root, 1).Events.ContainsKey(id));
        EventMapEditor.SavePendingMaps(_root);
        Assert.True(ProjectService.LoadMap(_root, 1).Events.ContainsKey(id));
    }

    [Fact]
    public void RejectsOutOfBoundsAndIncompleteControlBlockWithoutWriting()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EventMapEditor.CreateEvent(_root, 1, "Bad", 3, 0));
        var id = EventMapEditor.CreateEvent(_root, 1, "OK", 0, 0);
        Assert.Throws<InvalidDataException>(() => EventMapEditor.InsertCommandBlock(_root, 1, id, 1, 0, [EventCommandRegistry.CreateDefault(111)]));
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(111));
        Assert.Equal(new[] { 111, 0, 412, 0 }, ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands.Select(c => c.Code));
    }

    [Fact]
    public void EmptyTerminalCommandRemainsAnAddPlaceholderAfterInsertion()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Nouvel événement", 0, 0);
        var initial = ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands;

        Assert.Single(initial);
        Assert.Equal(0, initial[0].Code);
        Assert.Contains("ajouter", initial[0].DisplayText, StringComparison.OrdinalIgnoreCase);

        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(101));

        var commands = ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands;
        Assert.Equal(new[] { 101, 0 }, commands.Select(command => command.Code));
        Assert.Contains("ajouter", commands[^1].DisplayText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ChoicesDecodeWithAnIndentedInsertionSlotAfterEveryBranch()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Choix", 0, 0);
        var options = new RubyArray();
        options.Elements.Add(new RubyString("Oui"));
        options.Elements.Add(new RubyString("Non"));
        var choices = EventCommandRegistry.CreateDefault(102) with
        {
            Parameters =
            [
                options,
                new RubyFixnum(0)
            ]
        };

        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, choices);

        var nativeCommands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 404, 0 }, nativeCommands.Select(command => command.Code));
        Assert.Equal(new[] { (0L, "Oui"), (1L, "Non") }, nativeCommands
            .Where(command => command.Code == 402)
            .Select(command =>
                (Assert.IsType<RubyFixnum>(command.Parameters[0]).Value,
                    Assert.IsType<RubyString>(command.Parameters[1]).Text)));

        EventMapEditor.InsertCommand(_root, 1, id, 1, 2, new EventCommandEdit
        {
            Code = 101,
            Indent = 1,
            Parameters = [new RubyString("Réponse")]
        });

        var commands = ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands;
        var branchMarkers = commands.Where(command => command.Code == 402).ToArray();
        var insertionSlots = commands.Where(command => command.Category == "Insertion" && command.Code == 0 && command.Indent == 1).ToArray();

        Assert.Equal(2, branchMarkers.Length);
        Assert.Equal(2, insertionSlots.Length);
        Assert.All(branchMarkers, marker => Assert.Equal(0, marker.Indent));
        Assert.All(insertionSlots, slot =>
        {
            Assert.Equal(1, slot.Indent);
            Assert.True(slot.IsNativeInsertionSlot);
        });
        Assert.Equal(new[] { 102, 402, 101, 0, 402, 0, 404, 0 }, commands.Select(command => command.Code));
    }

    [Fact]
    public void DecodesMoveRouteStepsAsAnEventCommandList()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Route", 0, 0);
        var route = new RubyObject("RPG::MoveRoute");
        route.InstanceVariables["@list"] = new RubyArray
        {
            Elements =
            {
                CreateMoveCommand(1),
                CreateMoveCommand(16),
                CreateMoveCommand(0)
            }
        };
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, new EventCommandEdit
        {
            Code = 209,
            Parameters = [new RubyFixnum(0), route]
        });

        var rawCommands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 209, 509, 509, 0 }, rawCommands.Select(command => command.Code));
        Assert.Equal(1, Assert.IsType<RubyFixnum>(
            Assert.IsType<RubyObject>(rawCommands[1].Parameters[0]).GetInstanceVariable("code")).Value);

        var commands = ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands;

        Assert.Equal(new[] { "Un pas vers le bas", "Regarde vers le bas" }, commands[0].RouteCommands);
        Assert.Equal(0, commands[^1].Code);
        Assert.Equal(new[] { 209, 0 }, commands.Select(command => command.Code));

        EventMapEditor.SavePendingMaps(_root);
        Assert.Equal(new[] { 209, 509, 509, 0 }, EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));
        commands = ProjectService.LoadMap(_root, 1).Events[id].Pages.Single().Commands;

        Assert.Equal(new[] { "Un pas vers le bas", "Regarde vers le bas" }, commands[0].RouteCommands);
    }

    [Fact]
    public void MoveRouteContinuationsAreKeptTogetherWhenEditedDuplicatedMovedAndDeleted()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Route lifecycle", 0, 0);
        var routeCommand = CreateMoveRouteCommand(1, 16);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, routeCommand);

        EventMapEditor.ReplaceCommand(_root, 1, id, 1, 0, CreateMoveRouteCommand(2));
        Assert.Equal(new[] { 209, 509, 0 }, EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));
        Assert.Equal(2, Assert.IsType<RubyFixnum>(
            Assert.IsType<RubyObject>(EventMapEditor.ReadCommand(_root, 1, id, 1, 1).Parameters[0])
                .GetInstanceVariable("code")).Value);

        EventMapEditor.InsertCommand(_root, 1, id, 1, 2, new EventCommandEdit { Code = 101, Parameters = [new RubyString("Après")] });
        EventMapEditor.DuplicateCommand(_root, 1, id, 1, 0);
        Assert.Equal(new[] { 209, 509, 209, 509, 101, 0 }, EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));

        EventMapEditor.MoveCommand(_root, 1, id, 1, 0, 4);
        Assert.Equal(new[] { 209, 509, 101, 209, 509, 0 }, EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));

        EventMapEditor.DeleteCommand(_root, 1, id, 1, 3);
        Assert.Equal(new[] { 209, 509, 101, 0 }, EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));
    }

    private static EventCommandEdit CreateMoveRouteCommand(params int[] moveCodes)
    {
        var route = new RubyObject("RPG::MoveRoute");
        route.InstanceVariables["@repeat"] = RubyBool.False;
        route.InstanceVariables["@skippable"] = RubyBool.False;
        var routeCommands = new RubyArray();
        routeCommands.Elements.AddRange(moveCodes.Select(CreateMoveCommand));
        routeCommands.Elements.Add(CreateMoveCommand(0));
        route.InstanceVariables["@list"] = routeCommands;
        return new EventCommandEdit { Code = 209, Parameters = [new RubyFixnum(0), route] };
    }

    private static RubyObject CreateMoveCommand(int code)
    {
        var command = new RubyObject("RPG::MoveCommand");
        command.InstanceVariables["@code"] = new RubyFixnum(code);
        command.InstanceVariables["@parameters"] = new RubyArray();
        return command;
    }
    [Fact]
    public void InsertsChoiceBranchesAndMatchingEndMarker()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Choix", 0, 0);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(102));

        var commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 404, 0 }, commands.Select(command => command.Code));
        Assert.Equal(new[] { 0, 0, 1, 0, 1, 0, 0 }, commands.Select(command => command.Indent));
    }

    [Fact]
    public void ReplacingChoicesUpdatesBranchLabelsAndCancelMarker()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Choix", 0, 0);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(102));
        var replacement = EventCommandRegistry.CreateDefault(102) with
        {
            Parameters =
            [
                new RubyArray
                {
                    Elements =
                    {
                        new RubyString("Oui"),
                        new RubyString("Non"),
                        new RubyString("Plus tard")
                    }
                },
                new RubyFixnum(5)
            ]
        };

        EventMapEditor.ReplaceCommand(_root, 1, id, 1, 0, replacement);

        var commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 102, 402, 402, 402, 403, 404 }, commands.Where(command => command.Code != 0).Select(command => command.Code));
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 402, 0, 403, 0, 404, 0 }, commands.Select(command => command.Code));
        var addedChoice = commands.Single(command =>
            command.Code == 402 &&
            command.Parameters[0] is RubyFixnum { Value: 2 });
        Assert.Equal("Plus tard", Assert.IsType<RubyString>(addedChoice.Parameters[1]).Text);

        var shorter = replacement with
        {
            Parameters =
            [
                new RubyArray { Elements = { new RubyString("Oui"), new RubyString("Non") } },
                new RubyFixnum(2)
            ]
        };
        EventMapEditor.ReplaceCommand(_root, 1, id, 1, 0, shorter);
        commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 102, 402, 402, 404 }, commands.Where(command => command.Code != 0).Select(command => command.Code));
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 404, 0 }, commands.Select(command => command.Code));
    }

    [Fact]
    public void EditingChoiceLabelsPreservesBranchCommandsAndNativeInsertionSlots()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Choix avec réponses", 0, 0);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(102));
        EventMapEditor.InsertCommand(_root, 1, id, 1, 2, new EventCommandEdit
        {
            Code = 101,
            Indent = 1,
            Parameters = [new RubyString("Réponse déjà configurée")]
        });
        var editedChoices = EventCommandRegistry.CreateDefault(102) with
        {
            Parameters =
            [
                new RubyArray { Elements = { new RubyString("Valider"), new RubyString("Retour") } },
                new RubyFixnum(2)
            ]
        };

        EventMapEditor.ReplaceCommand(_root, 1, id, 1, 0, editedChoices);

        var commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 102, 402, 101, 0, 402, 0, 404, 0 }, commands.Select(command => command.Code));
        Assert.Equal("Réponse déjà configurée", Assert.IsType<RubyString>(commands[2].Parameters[0]).Text);
        Assert.Equal(2, commands.Count(command => command.Code == 0 && command.Indent == 1));
    }

    [Fact]
    public void ScriptCommandsUseNativeContinuationLinesAndReplaceAsOneBlock()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Script", 0, 0);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, new EventCommandEdit
        {
            Code = 355,
            Parameters = [new RubyString("if true\n\n  puts 'ok'\nend")]
        });

        var commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 355, 655, 655, 655, 0 }, commands.Select(command => command.Code));
        Assert.Equal("if true\n\n  puts 'ok'\nend", EventMapEditor.ReadScriptText(_root, 1, id, 1, 0));
        Assert.Equal(string.Empty, Assert.IsType<RubyString>(commands[1].Parameters[0]).Text);

        EventMapEditor.ReplaceCommand(_root, 1, id, 1, 0, new EventCommandEdit
        {
            Code = 355,
            Parameters = [new RubyString("puts 'remplacé'")]
        });

        commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 355, 0 }, commands.Select(command => command.Code));
        Assert.Equal("puts 'remplacé'", EventMapEditor.ReadScriptText(_root, 1, id, 1, 0));
    }

    [Fact]
    public void CommandClipboardReadsAndInsertsCompleteNativeBlocks()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Copier bloc", 0, 0);
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, EventCommandRegistry.CreateDefault(102));

        var choiceBlock = EventMapEditor.ReadCommandBlock(_root, 1, id, 1, 0);
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 404 }, choiceBlock.Select(command => command.Code));

        EventMapEditor.InsertCommandBlock(_root, 1, id, 1, 6, choiceBlock);
        Assert.Equal(new[] { 102, 402, 0, 402, 0, 404, 102, 402, 0, 402, 0, 404, 0 },
            EventMapEditor.ReadCommands(_root, 1, id, 1).Select(command => command.Code));
    }
    [Fact]
    public void InsertsEnabledBattleBranchesAndMatchingEndMarker()
    {
        var id = EventMapEditor.CreateEvent(_root, 1, "Combat", 0, 0);
        var battle = EventCommandRegistry.CreateDefault(301) with
        {
            Parameters = [new RubyFixnum(1), RubyBool.True, RubyBool.False]
        };
        EventMapEditor.InsertCommand(_root, 1, id, 1, 0, battle);

        var commands = EventMapEditor.ReadCommands(_root, 1, id, 1);
        Assert.Equal(new[] { 301, 601, 0, 602, 0, 604, 0 }, commands.Select(command => command.Code));
        Assert.Equal(new[] { 0, 0, 1, 0, 1, 0, 0 }, commands.Select(command => command.Indent));
    }
    private static RubyObject CreateMap()
    {
        var map = new RubyObject("RPG::Map"); map.InstanceVariables["@width"] = new RubyFixnum(3); map.InstanceVariables["@height"] = new RubyFixnum(2); map.InstanceVariables["@tileset_id"] = new RubyFixnum(1); map.InstanceVariables["@events"] = new RubyHash(); map.InstanceVariables["@data"] = new RubyUserDefined("Table", Table()); map.InstanceVariables["@untouched"] = new RubyString("preserve me"); return map;
    }
    private static byte[] Table() { using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream); writer.Write(3); writer.Write(3); writer.Write(2); writer.Write(3); writer.Write(18); for (var i = 0; i < 18; i++) writer.Write((short)0); return stream.ToArray(); }
    public void Dispose() { EventMapEditor.DiscardPendingMaps(_root); if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
