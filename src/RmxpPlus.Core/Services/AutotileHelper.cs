namespace RmxpPlus.Core.Services;

/// <summary>
/// Autotile support for RPG Maker XP.
/// Implements the standard table of the 48 32x32 composition patterns
/// built from the four 16x16 sub-tiles cut from a 96x128 pixel template.
/// </summary>
public static class AutotileHelper
{
    public const int AutotilePatternCount = 48;
    public const int SubTileSize = 16;
    public const int TileSize = 32;

    public readonly record struct SubTileCoords(int X, int Y);

    public readonly record struct AutotilePattern(
        SubTileCoords TopLeft,
        SubTileCoords TopRight,
        SubTileCoords BottomLeft,
        SubTileCoords BottomRight);

    // Canonical table of RPG Maker XP 16x16 sub-blocks (6x8 grid)
    // Each coordinate is given in columns (0..5) and rows (0..7) of 16 pixels.
    public static readonly AutotilePattern[] Patterns = InitializePatterns();

    private static AutotilePattern[] InitializePatterns()
    {
        // The sub-blocks of a 96x128 autotile (6 columns x 8 rows) are referenced by (col, row).
        // Table of the 48 RPG Maker XP configurations:
        int[][] patternIndices =
        [
            [26, 27, 32, 33], [04, 27, 32, 33], [26, 05, 32, 33], [04, 05, 32, 33],
            [26, 27, 32, 11], [04, 27, 32, 11], [26, 05, 32, 11], [04, 05, 32, 11],
            [26, 27, 10, 33], [04, 27, 10, 33], [26, 05, 10, 33], [04, 05, 10, 33],
            [26, 27, 10, 11], [04, 27, 10, 11], [26, 05, 10, 11], [04, 05, 10, 11],
            [24, 25, 30, 31], [24, 05, 30, 31], [24, 25, 30, 11], [24, 05, 30, 11],
            [14, 15, 20, 21], [14, 15, 20, 11], [14, 15, 10, 21], [14, 15, 10, 11],
            [28, 29, 34, 35], [28, 29, 10, 35], [04, 29, 34, 35], [04, 29, 10, 35],
            [38, 39, 44, 45], [04, 39, 44, 45], [38, 05, 44, 45], [04, 05, 44, 45],
            [24, 29, 30, 35], [14, 15, 44, 45], [12, 13, 18, 19], [12, 13, 18, 11],
            [16, 17, 22, 23], [16, 17, 10, 23], [40, 41, 46, 47], [04, 41, 46, 47],
            [36, 37, 42, 43], [36, 05, 42, 43], [12, 17, 18, 23], [12, 13, 42, 43],
            [36, 41, 42, 47], [16, 17, 46, 47], [12, 17, 42, 47], [00, 01, 06, 07]
        ];

        var result = new AutotilePattern[48];
        for (var i = 0; i < 48; i++)
        {
            var p = patternIndices[i];
            result[i] = new AutotilePattern(
                IndexToCoords(p[0]),
                IndexToCoords(p[1]),
                IndexToCoords(p[2]),
                IndexToCoords(p[3])
            );
        }
        return result;
    }

    private static SubTileCoords IndexToCoords(int index)
    {
        // 6 sub-blocks of 16px per row
        var col = index % 6;
        var row = index / 6;
        return new SubTileCoords(col * SubTileSize, row * SubTileSize);
    }

    /// <summary>
    /// Shape (0 to 47) of an autotile from its eight neighbors of the same family, in the order used by RMXP.
    /// </summary>
    public static int ShapeFor(bool topLeft, bool top, bool topRight, bool left, bool right, bool bottomLeft, bool bottom, bool bottomRight)
    {
        // An inner corner only exists if both adjacent sides are connected.
        var tl = left && top && !topLeft ? 1 : 0;
        var tr = top && right && !topRight ? 1 : 0;
        var br = right && bottom && !bottomRight ? 1 : 0;
        var bl = left && bottom && !bottomLeft ? 1 : 0;
        return (left, top, right, bottom) switch
        {
            (true, true, true, true) => tl + tr * 2 + br * 4 + bl * 8,
            (false, true, true, true) => 16 + tr + br * 2,
            (true, false, true, true) => 20 + br + bl * 2,
            (true, true, false, true) => 24 + bl + tl * 2,
            (true, true, true, false) => 28 + tl + tr * 2,
            (false, true, false, true) => 32,
            (true, false, true, false) => 33,
            (false, false, true, true) => 34 + br,
            (true, false, false, true) => 36 + bl,
            (true, true, false, false) => 38 + tl,
            (false, true, true, false) => 40 + tr,
            (false, false, false, true) => 42,
            (false, false, true, false) => 43,
            (false, true, false, false) => 44,
            (true, false, false, false) => 45,
            (false, false, false, false) => 46
        };
    }

    /// <summary>
    /// Tells whether a tile identifier is an autotile.
    /// In RPG Maker XP: 0 = empty, 1..383 = autotiles, 384+ = regular tileset.
    /// </summary>
    public static bool IsAutotile(short tileId) => tileId is > 0 and < 384;

    /// <summary>
    /// Splits an autotile ID into its slot (0 to 6) and pattern (0 to 47).
    /// </summary>
    public static (int Slot, int Pattern) GetAutotileSlotAndPattern(short tileId)
    {
        if (tileId < 48)
        {
            return (0, tileId % 48);
        }

        var slot = (tileId / 48) - 1;
        var pattern = tileId % 48;
        return (slot, pattern);
    }
}
