namespace RPGMakerXP.Modern.Core.Services;

/// <summary>
/// Gestionnaire d'autotiles pour RPG Maker XP.
/// Implémente la table standard des 48 patterns de recomposition 32x32
/// à partir des 4 sous-tuiles 16x16 découpées dans un gabarit de 96x128 pixels.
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

    // Table standard canonique des sous-blocs 16x16 de RPG Maker XP (grille 6x8)
    // Chaque coordonnée est exprimée en colonnes (0..5) et lignes (0..7) de 16 pixels.
    public static readonly AutotilePattern[] Patterns = InitializePatterns();

    private static AutotilePattern[] InitializePatterns()
    {
        // Les sous-blocs d'un autotile 96x128 (6 colonnes x 8 lignes) sont référencés par (col, row).
        // Table des 48 configurations de RPG Maker XP :
        int[][] patternIndices =
        [
            [26, 27, 32, 33], [04, 27, 32, 33], [26, 05, 32, 33], [04, 05, 32, 33],
            [26, 27, 32, 11], [04, 27, 32, 11], [26, 05, 32, 11], [04, 05, 32, 11],
            [26, 27, 10, 33], [04, 27, 10, 33], [26, 05, 10, 33], [04, 05, 10, 33],
            [26, 27, 10, 11], [04, 27, 10, 11], [26, 05, 10, 11], [04, 05, 10, 11],
            [24, 25, 30, 31], [24, 05, 30, 31], [24, 25, 30, 11], [24, 05, 30, 11],
            [14, 15, 20, 21], [14, 15, 20, 11], [14, 05, 20, 21], [14, 05, 20, 11],
            [28, 29, 34, 35], [04, 29, 34, 35], [28, 29, 10, 35], [04, 29, 10, 35],
            [38, 39, 44, 45], [04, 39, 44, 45], [38, 05, 44, 45], [04, 05, 44, 45],
            [24, 29, 30, 35], [14, 15, 44, 45], [38, 39, 20, 21], [16, 17, 22, 23],
            [16, 17, 22, 11], [16, 05, 22, 23], [16, 05, 22, 11], [12, 13, 18, 19],
            [12, 13, 10, 19], [04, 13, 18, 19], [04, 13, 10, 19], [36, 37, 42, 43],
            [36, 27, 42, 33], [36, 27, 42, 11], [04, 27, 42, 33], [40, 41, 46, 47]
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
        // 6 sous-blocs de 16px par ligne
        var col = index % 6;
        var row = index / 6;
        return new SubTileCoords(col * SubTileSize, row * SubTileSize);
    }

    /// <summary>
    /// Détermine si un identifiant de tuile correspond à un autotile.
    /// Dans RPG Maker XP : 0 = vide, 1..383 = autotiles, 384+ = tileset normal.
    /// </summary>
    public static bool IsAutotile(short tileId) => tileId is > 0 and < 384;

    /// <summary>
    /// Décompose un ID d'autotile en numéro de slot (0 à 6) et numéro de pattern (0 à 47).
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
