using System.IO.Compression;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class ProjectDataTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rmxp-data-" + Guid.NewGuid().ToString("N"));
    private string Data(string name) => Path.Combine(_root, "Data", name + ".rxdata");

    public ProjectDataTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Data"));
        void Write(string name, RubyValue value) => File.WriteAllBytes(Data(name), RubyMarshalWriter.Write(value));
        var system = new RubyObject("RPG::System");
        system.Set("switches", RpgFactory.A(RubyNil.Instance, new RubyString("Porte")));
        system.Set("variables", RpgFactory.A(RubyNil.Instance, new RubyString("Or")));
        system.Set("elements", RpgFactory.A(new RubyString(""), new RubyString("Feu")));
        Write("System", system);
        Write("States", RpgFactory.A(RubyNil.Instance, RpgFactory.State(1)));
        Write("Classes", RpgFactory.A(RubyNil.Instance, RpgFactory.Class(1, 2, 2)));
        Write("Enemies", RpgFactory.A(RubyNil.Instance, RpgFactory.Enemy(1, 2, 2)));
        Write("Items", RpgFactory.A(RubyNil.Instance, RpgFactory.Item(1)));
        Write("Scripts", RpgFactory.A(RpgFactory.A(new RubyFixnum(7), new RubyString("Main"), new RubyString(Zlib("begin\r\nend\r\n")))));
    }
    public void Dispose() { ProjectStaging.Discard(_root); Directory.Delete(_root, true); }

    private static byte[] Zlib(string text)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Fastest)) zlib.Write(System.Text.Encoding.UTF8.GetBytes(text));
        return output.ToArray();
    }

    [Fact]
    public void DatabaseStagesOnlyModifiedFilesAndDiscardsNothingElse()
    {
        var database = new ProjectDatabase(_root);
        _ = database.List("Items");
        Assert.False(database.HasChanges);
        Assert.False(database.Commit());
        database.List("Items")[1].Set("name", "Potion");
        Assert.True(database.Commit());
        Assert.Equal([Path.GetFullPath(Data("Items"))], ProjectStaging.PendingFiles(_root));
        Assert.Equal("Potion", new ProjectDatabase(_root).Names().Items[1]);
        Assert.Equal("", ((RubyArray)RubyMarshalReader.Read(File.ReadAllBytes(Data("Items"))))[1].Str("name"));
    }

    [Fact]
    public void AddingStatesExtendsRankTables()
    {
        var database = new ProjectDatabase(_root);
        database.Resize("States", 5);
        foreach (var owner in new[] { database.List("Classes")[1], database.List("Enemies")[1] })
        {
            var ranks = RgssTable.FromBytes(((RubyUserDefined)owner.GetInstanceVariable("state_ranks")!).Data);
            Assert.Equal(6, ranks.XSize);
            Assert.Equal((short)3, ranks[5]); // rang C par défaut
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => database.Resize("States", 1000));
    }

    [Fact]
    public void UntouchedScriptsKeepTheirCompressedBytes()
    {
        var before = File.ReadAllBytes(Data("Scripts"));
        var scripts = ScriptArchive.Load(_root);
        Assert.Equal("begin\r\nend\r\n", scripts[0].Code);
        Assert.False(ScriptArchive.Stage(_root, scripts));
        scripts.Add(new ScriptEntry { MagicNumber = ScriptArchive.NewMagicNumber(scripts), Name = "Accents", Code = "# é\nx = 1" });
        Assert.True(ScriptArchive.Stage(_root, scripts));
        Assert.Equal(before, File.ReadAllBytes(Data("Scripts")));
        ProjectStaging.Save(_root);
        var saved = (RubyArray)RubyMarshalReader.Read(File.ReadAllBytes(Data("Scripts")));
        var original = (RubyArray)RubyMarshalReader.Read(before);
        Assert.Equal(((RubyString)((RubyArray)original[0])[2]).RawBytes, ((RubyString)((RubyArray)saved[0])[2]).RawBytes);
        Assert.Equal("# é\r\nx = 1", ScriptArchive.Load(_root)[1].Code);
    }

    [Fact]
    public void ChangingTheTitleKeepsTheRestOfGameIni()
    {
        var ini = Path.Combine(_root, "Game.ini");
        File.WriteAllText(ini, "[Game]\r\nLibrary=RGSS102E.dll\r\nTitle=Avant\r\nRTP1=Standard\r\n");
        ProjectFactory.SetTitle(_root, "Légende");
        Assert.Equal("[Game]\r\nLibrary=RGSS102E.dll\r\nTitle=Légende\r\nRTP1=Standard\r\n", ProjectFactory.ReadIniText(ini));
        Assert.Equal("RGSS102E.dll", ProjectFactory.LibraryName(_root));
    }

    [Fact]
    public void RegionPasteCoversTheThreeLayersAndStaysInsideTheMap()
    {
        var table = new RgssTable(20, 15, 3);
        for (var z = 0; z < 3; z++) table[1, 1, z] = (short)(400 + z);
        var region = TilePainter.CopyRegion(table, 1, 1, 2, 2);
        var changed = TilePainter.PasteRegion(table, region, 19, 14);
        Assert.Equal([(19, 14)], changed);
        Assert.Equal((short)402, table[19, 14, 2]);
    }

    [Fact]
    public void FillFollowsAutotileFamiliesNotShapes()
    {
        var table = new RgssTable(20, 15, 3);
        TilePainter.Paint(table, 0, TilePainter.Rectangle(2, 2, 6, 6), new TilePattern(1, 1, [96]), 2, 2);
        Assert.Equal(25, TilePainter.FloodArea(table, 0, 4, 4).Count);
        Assert.Equal(300 - 25, TilePainter.FloodArea(table, 0, 0, 0).Count);
    }
}
