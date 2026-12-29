using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Rgss;

namespace RPGMakerXP.Modern.Rendering;

/// <summary>Petite image d'une carte, pour l'aperçu d'un projet.</summary>
public static class MapPicture
{
    /// <summary>
    /// Compose au plus <paramref name="columns"/> × <paramref name="rows"/> tuiles. Le cadre se place là où la carte est dessinée
    /// (une salle est souvent posée dans un grand fond noir), au plus près de la case donnée. Null si la carte est entièrement vide ou noire.
    /// </summary>
    public static BitmapSource? Compose(RgssTable table, TileAtlas atlas, int columns, int rows, int centerX, int centerY)
    {
        int mapWidth = table.XSize, mapHeight = table.YSize;
        if (mapWidth <= 0 || mapHeight <= 0) return null;

        // Nombre de tuiles visibles au-dessus et à gauche de chaque case : le contenu d'un cadre se lit en quatre accès.
        const int small = TileAtlas.Levels - 1;
        int size = TileAtlas.TilePixels(small), stride = mapWidth * size;
        var overview = Draw(table, atlas, small, 0, 0, mapWidth, mapHeight);
        var sum = new int[(mapWidth + 1) * (mapHeight + 1)];
        for (var y = 0; y < mapHeight; y++)
            for (var x = 0; x < mapWidth; x++)
            {
                var lit = 0;
                for (var i = 0; i < size * size; i++) if (Lit(overview[(y * size + i / size) * stride + x * size + i % size])) lit++;
                sum[(y + 1) * (mapWidth + 1) + x + 1] = (lit * 2 > size * size ? 1 : 0) + sum[y * (mapWidth + 1) + x + 1] + sum[(y + 1) * (mapWidth + 1) + x] - sum[y * (mapWidth + 1) + x];
            }
        int Count(int x, int y, int w, int h) => sum[(y + h) * (mapWidth + 1) + x + w] - sum[y * (mapWidth + 1) + x + w] - sum[(y + h) * (mapWidth + 1) + x] + sum[y * (mapWidth + 1) + x];
        if (Count(0, 0, mapWidth, mapHeight) == 0) return null;

        columns = Math.Min(columns, mapWidth);
        rows = Math.Min(rows, mapHeight);
        var best = (Count: -1, Distance: 0, X: 0, Y: 0);
        for (var y = 0; y <= mapHeight - rows; y++)
            for (var x = 0; x <= mapWidth - columns; x++)
            {
                var candidate = (Count: Count(x, y, columns, rows), Distance: Math.Abs(x + columns / 2 - centerX) + Math.Abs(y + rows / 2 - centerY), X: x, Y: y);
                if (candidate.Count > best.Count || candidate.Count == best.Count && candidate.Distance < best.Distance) best = candidate;
            }

        // Les rangées noires qui restent au bord sont coupées, sans descendre sous une taille lisible.
        int left = best.X, top = best.Y, right = left + columns, bottom = top + rows;
        while (right - left > 10 && Count(left, top, 1, bottom - top) == 0) left++;
        while (right - left > 10 && Count(right - 1, top, 1, bottom - top) == 0) right--;
        while (bottom - top > 5 && Count(left, top, right - left, 1) == 0) top++;
        while (bottom - top > 5 && Count(left, bottom - 1, right - left, 1) == 0) bottom--;

        var tile = TileAtlas.TilePixels(0);
        var pixels = Draw(table, atlas, 0, left, top, right - left, bottom - top);
        var image = BitmapSource.Create((right - left) * tile, (bottom - top) * tile, 96, 96, PixelFormats.Pbgra32, null, pixels, (right - left) * tile * 4);
        image.Freeze();
        return image;
    }

    private static bool Lit(int pixel) => (pixel >>> 24) > 128 && (pixel & 0xF0F0F0) != 0;

    private static int[] Draw(RgssTable table, TileAtlas atlas, int level, int left, int top, int columns, int rows)
    {
        int tile = TileAtlas.TilePixels(level), width = columns * tile, plane = table.XSize * table.YSize;
        var pixels = new int[width * rows * tile];
        var data = table.RawData;
        for (var z = 0; z < Math.Min(3, table.ZSize); z++)
            for (var y = 0; y < rows; y++)
                for (var x = 0; x < columns; x++)
                    atlas.Blend(TileAtlas.IndexOf(data[z * plane + (top + y) * table.XSize + left + x]), level, pixels, width, y * tile * width + x * tile);
        return pixels;
    }
}
