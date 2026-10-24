using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Services;

/// <summary>
/// Découpe et assemble les 48 tuiles 32x32 d'un autotile RPG Maker XP (gabarit 96x128).
/// </summary>
public static class AutotileRenderer
{
    public static BitmapSource[] Generate48Patterns(BitmapSource autotileSource)
    {
        var patterns = new BitmapSource[AutotileHelper.AutotilePatternCount];

        // Format standardisé 32-bit pour les opérations de découpage et rendu
        var formattedSource = new FormatConvertedBitmap(autotileSource, PixelFormats.Bgra32, null, 0);
        var srcWidth = formattedSource.PixelWidth;
        var srcHeight = formattedSource.PixelHeight;

        // Si l'autotile est animé (largeur multiple de 96, ex: 384x128), on utilise la première frame (96x128)
        var frameWidth = Math.Min(96, srcWidth);
        var frameHeight = Math.Min(128, srcHeight);

        // Pré-découper les sous-blocs de 16x16 nécessaires
        // 6 colonnes x 8 lignes
        var subTiles = new CroppedBitmap[6, 8];
        for (var col = 0; col < 6; col++)
        {
            for (var row = 0; row < 8; row++)
            {
                var x = col * AutotileHelper.SubTileSize;
                var y = row * AutotileHelper.SubTileSize;
                if (x + 16 <= srcWidth && y + 16 <= srcHeight)
                {
                    subTiles[col, row] = new CroppedBitmap(formattedSource, new Int32Rect(x, y, 16, 16));
                }
            }
        }

        // Assembler chacune des 48 tuiles 32x32
        for (var i = 0; i < AutotileHelper.AutotilePatternCount; i++)
        {
            var p = AutotileHelper.Patterns[i];

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                DrawSubTile(dc, subTiles, p.TopLeft, 0, 0);
                DrawSubTile(dc, subTiles, p.TopRight, 16, 0);
                DrawSubTile(dc, subTiles, p.BottomLeft, 0, 16);
                DrawSubTile(dc, subTiles, p.BottomRight, 16, 16);
            }

            var rtb = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            patterns[i] = rtb;
        }

        return patterns;
    }

    private static void DrawSubTile(DrawingContext dc, CroppedBitmap[,] subTiles, AutotileHelper.SubTileCoords coords, int destX, int destY)
    {
        var col = coords.X / 16;
        var row = coords.Y / 16;
        if (col >= 0 && col < 6 && row >= 0 && row < 8)
        {
            var sub = subTiles[col, row];
            if (sub != null)
            {
                dc.DrawImage(sub, new Rect(destX, destY, 16, 16));
            }
        }
    }
}
