using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class NativeFidelityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rmxp-native-" + Guid.NewGuid().ToString("N"));
    public NativeFidelityTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Data"));
        MapTreeEditor.Create(_root, 0, "Village", 1, 20, 15);
        ProjectStaging.Save(_root);
    }
    public void Dispose() { EventMapEditor.DiscardPendingMaps(_root); Directory.Delete(_root, true); }

    // Dispositions lues par Interpreter 3 à 7 des scripts RGSS d'origine.
    [Theory]
    [InlineData(101, 1)] [InlineData(103, 2)] [InlineData(104, 2)] [InlineData(105, 1)] [InlineData(106, 1)] [InlineData(124, 2)]
    [InlineData(125, 3)] [InlineData(126, 4)] [InlineData(127, 4)] [InlineData(128, 4)] [InlineData(129, 3)] [InlineData(131, 1)]
    [InlineData(201, 6)] [InlineData(202, 5)] [InlineData(203, 3)] [InlineData(205, 2)] [InlineData(206, 2)] [InlineData(207, 2)]
    [InlineData(208, 1)] [InlineData(209, 2)] [InlineData(221, 0)] [InlineData(222, 1)] [InlineData(223, 2)] [InlineData(224, 2)]
    [InlineData(225, 3)] [InlineData(231, 10)] [InlineData(232, 10)] [InlineData(233, 2)] [InlineData(234, 3)] [InlineData(235, 1)]
    [InlineData(236, 3)] [InlineData(301, 3)] [InlineData(302, 2)] [InlineData(303, 2)] [InlineData(311, 5)] [InlineData(312, 4)]
    [InlineData(313, 3)] [InlineData(314, 1)] [InlineData(315, 4)] [InlineData(316, 4)] [InlineData(317, 5)] [InlineData(318, 3)]
    [InlineData(319, 3)] [InlineData(320, 2)] [InlineData(321, 2)] [InlineData(322, 5)] [InlineData(331, 5)] [InlineData(332, 4)]
    [InlineData(333, 3)] [InlineData(334, 1)] [InlineData(335, 1)] [InlineData(336, 2)] [InlineData(337, 3)] [InlineData(338, 4)] [InlineData(339, 6)]
    public void DefaultParametersMatchTheRgssInterpreter(int code, int count) =>
        Assert.Equal(count, EventCommandRegistry.CreateDefault(code).Parameters.Count);

    [Fact]
    public void EveryRegisteredCommandInsertsAndHasAReadableSummary()
    {
        foreach (var definition in EventCommandRegistry.Supported)
        {
            var list = RpgFactory.A(RpgFactory.Command(0));
            EventCommandList.Insert(list, 0, definition.CreateDefault());
            var row = RpgMakerDecoder.DecodeEventCommands(list, null)[0];
            Assert.Equal(definition.Code, row.Code);
            Assert.DoesNotContain("Commande ", row.DisplayText);
            Assert.DoesNotContain("UserDefined", row.DisplayText);
        }
    }

    [Fact]
    public void MessagesLongerThanFourLinesOpenANewWindow()
    {
        var list = RpgFactory.A(RpgFactory.Command(0));
        EventCommandList.Insert(list, 0, new EventCommandEdit { Code = 101, Parameters = [new RubyString("1\n2\n3\n4\n5")] });
        Assert.Equal([101, 401, 401, 401, 101, 0], list.Elements.Select(EventCommandList.Code));
        Assert.Equal("1\n2\n3\n4", EventCommandList.ReadText(list, 0));
    }

    [Fact]
    public void TogglingElseKeepsBranchContentAndRefusesToDropIt()
    {
        var list = RpgFactory.A(RpgFactory.Command(0));
        var condition = EventCommandRegistry.CreateDefault(111);
        EventCommandList.Insert(list, 0, condition with { HasElse = true });
        Assert.Equal([111, 0, 411, 0, 412, 0], list.Elements.Select(EventCommandList.Code));
        EventCommandList.Insert(list, 1, EventCommandRegistry.CreateDefault(106) with { Indent = 1 });
        EventCommandList.Replace(list, 0, condition);
        Assert.Equal([111, 106, 0, 412, 0], list.Elements.Select(EventCommandList.Code));
        EventCommandList.Replace(list, 0, condition with { HasElse = true });
        EventCommandList.Insert(list, 4, EventCommandRegistry.CreateDefault(106) with { Indent = 1 });
        Assert.Throws<InvalidOperationException>(() => EventCommandList.Replace(list, 0, condition));
        Assert.Equal([111, 106, 0, 411, 106, 0, 412, 0], list.Elements.Select(EventCommandList.Code));
    }

    [Fact]
    public void ShopGoodsUse302Then605()
    {
        var list = RpgFactory.A(RpgFactory.Command(0));
        EventCommandList.Insert(list, 0, EventCommandRegistry.CreateDefault(302) with { Goods = [(0, 1), (1, 2), (2, 3)] });
        Assert.Equal([302, 605, 605, 0], list.Elements.Select(EventCommandList.Code));
        Assert.Equal([(0, 1), (1, 2), (2, 3)], EventCommandList.ReadGoods(list, 0));
    }

    [Fact]
    public void LegacyMessageHeaderIsRepairedToNativeText()
    {
        var list = RpgFactory.A(
            RpgFactory.Command(101, 0, new RubyString(""), new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(2)),
            RpgFactory.Command(401, 0, new RubyString("Bonjour")), RpgFactory.Command(401, 0, new RubyString("toi")), RpgFactory.Command(0));
        Assert.Equal(1, EventCommandList.RepairLegacy(list));
        Assert.Equal([101, 401, 0], list.Elements.Select(EventCommandList.Code));
        Assert.Equal("Bonjour\ntoi", EventCommandList.ReadText(list, 0));
    }

    [Fact]
    public void WriterUsesCanonicalRubyFixnums()
    {
        byte[] Tail(long n) => RubyMarshalWriter.Write(new RubyFixnum(n))[3..];
        Assert.Equal([1, 200], Tail(200));
        Assert.Equal([2, 0, 1], Tail(256));
        Assert.Equal([0xFF, 0x84], Tail(-124));
        Assert.Equal([0xFE, 0xFF, 0xFE], Tail(-257));
        foreach (var n in new long[] { 0, 122, 123, 255, 65535, 1073741823, -123, -124, -256, -257, -65536, -1073741824 })
            Assert.Equal(n, ((RubyFixnum)RubyMarshalReader.Read(RubyMarshalWriter.Write(new RubyFixnum(n)))).Value);
    }

    [Fact]
    public void AccentsTypedIntoAnAsciiNameAreStoredAsUtf8()
    {
        var edited = RubyValueExtensions.EditString(new RubyString("Cafe"), "Café");
        Assert.Equal("Café"u8.ToArray(), edited.RawBytes);
    }

    [Fact]
    public void AutotilesConnectLikeRmxp()
    {
        var table = new RgssTable(7, 7, 3);
        var water = new TilePattern(1, 1, [48]);
        TilePainter.Paint(table, 0, TilePainter.Rectangle(2, 2, 4, 4), water, 2, 2);
        Assert.Equal(new[] { 34, 20, 36, 16, 0, 24, 40, 28, 38 }.Select(s => (short)(48 + s)),
            TilePainter.Rectangle(2, 2, 4, 4).Select(c => table[c.X, c.Y, 0]));
        TilePainter.Paint(table, 0, [(3, 3)], TilePattern.Empty, 3, 3);
        Assert.Equal((short)(48 + 35), table[2, 2, 0]); // coin haut-gauche avec coin rentrant
        TilePainter.Paint(table, 0, [(0, 0)], water, 0, 0);
        Assert.Equal((short)(48 + 38), table[0, 0, 0]); // le bord de carte prolonge l'autotile
    }

    [Fact]
    public void MapTreeSupportsCreateMoveCopyDeleteAndSave()
    {
        var child = MapTreeEditor.Create(_root, 1, "Maison", 2, 25, 20);
        var copy = MapTreeEditor.Duplicate(_root, 1, 0);
        MapTreeEditor.Move(_root, copy, 0, beforeId: 1);
        Assert.Equal(new[] { copy, 1, child }, MapTreeEditor.Load(_root).Select(m => m.Id));
        Assert.Throws<InvalidOperationException>(() => MapTreeEditor.Move(_root, 1, child));
        Assert.False(File.Exists(EventMapEditor.MapPath(_root, child)));
        ProjectStaging.Save(_root);
        Assert.True(File.Exists(EventMapEditor.MapPath(_root, child)));
        Assert.Equal(new[] { 1, child }, MapTreeEditor.Delete(_root, 1));
        ProjectStaging.Save(_root);
        Assert.False(File.Exists(EventMapEditor.MapPath(_root, 1)));
        Assert.Equal(new[] { copy }, MapTreeEditor.Load(_root).Select(m => m.Id));
    }

    [Fact]
    public void ResizingAMapKeepsTilesAndDropsOutsideEvents()
    {
        var tiles = EventMapEditor.LoadPendingMap(_root, 1).TileData;
        tiles[3, 4, 1] = 400;
        EventMapEditor.SetTiles(_root, 1, tiles);
        EventMapEditor.CreateEvent(_root, 1, "Dedans", 5, 5);
        EventMapEditor.UpdateMap(_root, 1, m => { m.Set("width", 40); m.Set("height", 30); });
        EventMapEditor.CreateEvent(_root, 1, "Dehors", 35, 25);
        Assert.Equal(1, EventMapEditor.UpdateMap(_root, 1, m => { m.Set("width", 20); m.Set("height", 15); }));
        var map = EventMapEditor.LoadPendingMap(_root, 1);
        Assert.Equal((short)400, map.TileData[3, 4, 1]);
        Assert.Single(map.Events);
        Assert.Throws<ArgumentOutOfRangeException>(() => EventMapEditor.UpdateMap(_root, 1, m => m.Set("width", 501)));
    }

    [Fact]
    public void UndoingEverythingClearsThePendingState()
    {
        EventMapEditor.CreateEvent(_root, 1, "A", 1, 1);
        Assert.True(EventMapEditor.HasPendingChanges(_root, 1));
        Assert.True(EventMapEditor.Undo(_root, 1));
        Assert.False(EventMapEditor.HasPendingChanges(_root, 1));
        Assert.True(EventMapEditor.Redo(_root, 1));
        Assert.True(EventMapEditor.HasPendingChanges(_root, 1));
    }
}
