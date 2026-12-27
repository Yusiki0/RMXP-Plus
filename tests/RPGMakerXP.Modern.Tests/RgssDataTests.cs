using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public class RgssDataTests
{
    [Fact]
    public void RgssTable_Index_And_Bounds()
    {
        var table = new RgssTable(20, 15, 3);
        Assert.Equal(20, table.XSize);
        Assert.Equal(15, table.YSize);
        Assert.Equal(3, table.ZSize);
        Assert.Equal(900, table.TotalElements);

        table[0, 0, 0] = 384;
        table[19, 14, 2] = 450;

        Assert.Equal(384, table[0, 0, 0]);
        Assert.Equal(450, table[19, 14, 2]);

        // Hors bornes -> retourne 0 de manière sécurisée
        Assert.Equal(0, table[-1, 0, 0]);
        Assert.Equal(0, table[20, 0, 0]);
        Assert.Equal(0, table[0, 15, 0]);
        Assert.Equal(0, table[0, 0, 3]);
    }

    [Fact]
    public void RgssTable_Decode_BinaryPayload()
    {
        // Encodage binaire d'une Table 2x2x1
        // dim=2, x=2, y=2, z=1, total=4, data=[10, 20, 30, 40]
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(2); // dim
        writer.Write(2); // x
        writer.Write(2); // y
        writer.Write(1); // z
        writer.Write(4); // total
        writer.Write((short)10);
        writer.Write((short)20);
        writer.Write((short)30);
        writer.Write((short)40);

        var payload = ms.ToArray();
        var table = RgssTable.FromBytes(payload);

        Assert.Equal(2, table.XSize);
        Assert.Equal(2, table.YSize);
        Assert.Equal(1, table.ZSize);
        Assert.Equal(10, table[0, 0, 0]);
        Assert.Equal(20, table[1, 0, 0]);
        Assert.Equal(30, table[0, 1, 0]);
        Assert.Equal(40, table[1, 1, 0]);
    }

    [Fact]
    public void AutotileHelper_Calculates_Slots_And_Patterns()
    {
        Assert.False(AutotileHelper.IsAutotile(0)); // Vide
        Assert.False(AutotileHelper.IsAutotile(384)); // Début tileset normal
        Assert.True(AutotileHelper.IsAutotile(48)); // Autotile slot 0, pattern 0
        Assert.True(AutotileHelper.IsAutotile(96)); // Autotile slot 1, pattern 0

        var (slot0, pat0) = AutotileHelper.GetAutotileSlotAndPattern(48);
        Assert.Equal(0, slot0);
        Assert.Equal(0, pat0);

        var (slot1, pat7) = AutotileHelper.GetAutotileSlotAndPattern(96 + 7);
        Assert.Equal(1, slot1);
        Assert.Equal(7, pat7);

        Assert.Equal(48, AutotileHelper.Patterns.Length);
    }

    [Fact]
    public void ProjectService_Loads_Real_Project_If_Present()
    {
        const string samplePath = @"C:\Users\Pavilion\Documents\RPGXP\Project1";
        if (!Directory.Exists(samplePath)) return;

        var project = ProjectService.LoadProject(samplePath);
        Assert.NotNull(project);
        Assert.True(project.Maps.Count > 0, "Le projet devrait contenir au moins une map.");
        Assert.Equal(1, project.Maps[0].Id);
        Assert.Equal("MAP001", project.Maps[0].Name);

        // Vérifier le chargement de la carte 1
        var map1 = ProjectService.LoadMap(samplePath, 1);
        Assert.NotNull(map1);
        Assert.Equal(20, map1.Width);
        Assert.Equal(15, map1.Height);
        Assert.Equal(3, map1.TileData.ZSize);
        Assert.Equal(384, map1.TileData[0, 0, 0]); // Le tile de base 384 !
    }
}
