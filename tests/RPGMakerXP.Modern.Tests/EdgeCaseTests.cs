using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public class EdgeCaseTests
{
    [Fact]
    public void RubyMarshal_Rejects_UnknownTag()
    {
        // 04 08 suivi d'un tag '?' (0x3F)
        var data = new byte[] { 0x04, 0x08, 0x3F };
        Assert.Throws<RubyMarshalException>(() => RubyMarshalReader.Read(data));
    }

    [Fact]
    public void RubyMarshal_Rejects_TruncatedStream()
    {
        // 04 08 'i' 0x02 mais il manque les 2 octets du Fixnum
        var data = new byte[] { 0x04, 0x08, (byte)'i', 0x02 };
        Assert.Throws<RubyMarshalException>(() => RubyMarshalReader.Read(data));
    }

    [Fact]
    public void RubyMarshal_Rejects_ExcessiveDepth()
    {
        // Créer un array imbriqué à plus de 10 niveaux avec une limite configurée à 5
        // [ [ [ ... ] ] ]
        var list = new List<byte> { 0x04, 0x08 };
        for (var i = 0; i < 15; i++)
        {
            list.Add((byte)'[');
            list.Add(0x06); // len 1
        }
        list.Add(0x30); // nil

        var reader = new RubyMarshalReader(list.ToArray()) { MaxDepth = 5 };
        Assert.Throws<RubyMarshalException>(() => reader.Parse());
    }

    [Fact]
    public void RgssTable_Rejects_InvalidDimensions()
    {
        Assert.Throws<ArgumentException>(() => new RgssTable(0, 10, 1));
        Assert.Throws<ArgumentException>(() => new RgssTable(-5, 10, 1));
        Assert.Throws<ArgumentException>(() => RgssTable.FromBytes(new byte[10])); // trop court
    }

    [Fact]
    public void AssetResolver_CaseInsensitive_And_Missing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempDir, "Graphics", "Tilesets"));
        try
        {
            var testFilePath = Path.Combine(tempDir, "Graphics", "Tilesets", "001-Grassland01.PNG");
            File.WriteAllBytes(testFilePath, [1, 2, 3]);

            var resolver = new AssetResolver(tempDir);
            var found = resolver.ResolveTilesetImage("001-grassland01");
            Assert.NotNull(found);
            Assert.Equal(testFilePath, found);

            var notFound = resolver.ResolveTilesetImage("non_existent_tileset");
            Assert.Null(notFound);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void AssetResolver_EnumeratesOnlyProjectCharacterGraphicsWhenPresent()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var rtpRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var projectCharacters = Path.Combine(projectRoot, "Graphics", "Characters");
        var rtpCharacters = Path.Combine(rtpRoot, "Graphics", "Characters");
        Directory.CreateDirectory(projectCharacters);
        Directory.CreateDirectory(rtpCharacters);

        try
        {
            var projectHero = Path.Combine(projectCharacters, "Hero.png");
            var rtpHero = Path.Combine(rtpCharacters, "Hero.bmp");
            var rtpNpc = Path.Combine(rtpCharacters, "Npc.jpeg");
            File.WriteAllBytes(projectHero, [1]);
            File.WriteAllBytes(rtpHero, [2]);
            File.WriteAllBytes(rtpNpc, [3]);

            var resolver = new AssetResolver(projectRoot, rtpRoot);
            var graphics = resolver.EnumerateAssets("Graphics", "Characters");

            Assert.Equal(new[] { "Hero" }, graphics.Select(graphic => graphic.Name));
            Assert.Equal(projectHero, graphics.Single(graphic => graphic.Name == "Hero").Path);
        }
        finally
        {
            Directory.Delete(projectRoot, true);
            Directory.Delete(rtpRoot, true);
        }
    }

    [Fact]
    public void AssetResolver_UsesRtpCharacterGraphicsWhenProjectHasNone()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var rtpRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(projectRoot, "Graphics", "Characters"));
        var rtpCharacters = Path.Combine(rtpRoot, "Graphics", "Characters");
        Directory.CreateDirectory(rtpCharacters);

        try
        {
            var rtpHero = Path.Combine(rtpCharacters, "Hero.png");
            File.WriteAllBytes(rtpHero, [1]);

            var resolver = new AssetResolver(projectRoot, rtpRoot);
            var graphics = resolver.EnumerateAssets("Graphics", "Characters");

            var graphic = Assert.Single(graphics);
            Assert.Equal("Hero", graphic.Name);
            Assert.Equal(rtpHero, graphic.Path);
        }
        finally
        {
            Directory.Delete(projectRoot, true);
            Directory.Delete(rtpRoot, true);
        }
    }
}
