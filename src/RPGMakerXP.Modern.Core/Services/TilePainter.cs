using RPGMakerXP.Modern.Core.Rgss;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Sélection rectangulaire de tuiles (palette ou carte). Un autotile y est représenté par l'identifiant de sa famille.</summary>
/// <param name="Raw">Pose les identifiants tels quels, sans raccord d'autotile.</param>
public sealed record TilePattern(int Width, int Height, short[] Tiles, bool Raw = false)
{
    public static readonly TilePattern Empty = new(1, 1, [0]);
    public short At(int x, int y) => Tiles[Mod(x, Width) + Mod(y, Height) * Width];
    private static int Mod(int value, int size) => ((value % size) + size) % size;
}

/// <summary>Zone copiée sur les trois couches.</summary>
public sealed record TileRegion(int Width, int Height, short[] Tiles);

/// <summary>Dessin sur une couche de la carte, avec raccord automatique des autotiles.</summary>
public static class TilePainter
{
    public static int Family(int tileId) => tileId is >= 48 and < 384 ? tileId / 48 * 48 : 0;

    /// <summary>
    /// Pose le pinceau sur les cases indiquées. L'origine aligne le motif ; avec <paramref name="raw"/> (touche Maj) les
    /// identifiants sont posés tels quels, sans raccord. Renvoie les cases réellement modifiées.
    /// </summary>
    public static HashSet<(int X, int Y)> Paint(RgssTable table, int layer, IEnumerable<(int X, int Y)> cells, TilePattern brush, int originX, int originY, bool raw = false)
    {
        var changed = new HashSet<(int, int)>();
        var touched = new HashSet<(int X, int Y)>();
        foreach (var (x, y) in cells)
        {
            if (x < 0 || y < 0 || x >= table.XSize || y >= table.YSize) continue;
            var tile = brush.At(x - originX, y - originY);
            var before = table[x, y, layer];
            if (!raw && Family(tile) != 0) tile = (short)Family(tile);
            if (!raw && Family(tile) != 0 && Family(before) == tile) { touched.Add((x, y)); continue; }
            if (before != tile) { table[x, y, layer] = tile; changed.Add((x, y)); }
            touched.Add((x, y));
        }
        if (raw) return changed;

        // Les cases posées et leurs voisines d'autotile recalculent leur forme.
        var refresh = new HashSet<(int X, int Y)>();
        foreach (var (x, y) in touched)
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                    refresh.Add((x + dx, y + dy));
        foreach (var (x, y) in refresh)
        {
            if (x < 0 || y < 0 || x >= table.XSize || y >= table.YSize) continue;
            var family = Family(table[x, y, layer]);
            if (family == 0) continue;
            // Le bord de la carte prolonge l'autotile.
            bool Same(int dx, int dy)
            {
                int nx = x + dx, ny = y + dy;
                return nx < 0 || ny < 0 || nx >= table.XSize || ny >= table.YSize || Family(table[nx, ny, layer]) == family;
            }
            var shape = AutotileHelper.ShapeFor(Same(-1, -1), Same(0, -1), Same(1, -1), Same(-1, 0), Same(1, 0), Same(-1, 1), Same(0, 1), Same(1, 1));
            var tile = (short)(family + shape);
            if (table[x, y, layer] == tile) continue;
            table[x, y, layer] = tile;
            changed.Add((x, y));
        }
        return changed;
    }

    public static IEnumerable<(int X, int Y)> Rectangle(int x1, int y1, int x2, int y2)
    {
        for (var y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
            for (var x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
                yield return (x, y);
    }

    public static IEnumerable<(int X, int Y)> Ellipse(int x1, int y1, int x2, int y2)
    {
        int left = Math.Min(x1, x2), top = Math.Min(y1, y2);
        double rx = (Math.Abs(x2 - x1) + 1) / 2.0, ry = (Math.Abs(y2 - y1) + 1) / 2.0;
        foreach (var (x, y) in Rectangle(x1, y1, x2, y2))
        {
            double dx = (x + 0.5 - left - rx) / rx, dy = (y + 0.5 - top - ry) / ry;
            if (dx * dx + dy * dy <= 1.0) yield return (x, y);
        }
    }

    /// <summary>Segment discret : évite les trous quand la souris se déplace vite.</summary>
    public static IEnumerable<(int X, int Y)> Line(int x1, int y1, int x2, int y2)
    {
        var steps = Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        for (var i = 0; i <= steps; i++)
            yield return steps == 0 ? (x1, y1)
                : (x1 + (int)Math.Round((x2 - x1) * (double)i / steps), y1 + (int)Math.Round((y2 - y1) * (double)i / steps));
    }

    /// <summary>Zone contiguë de même tuile (ou de même famille d'autotile).</summary>
    public static List<(int X, int Y)> FloodArea(RgssTable table, int layer, int startX, int startY)
    {
        var result = new List<(int, int)>();
        if (startX < 0 || startY < 0 || startX >= table.XSize || startY >= table.YSize) return result;
        int Id(int x, int y) { var tile = table[x, y, layer]; var family = Family(tile); return family != 0 ? family : tile; }
        var target = Id(startX, startY);
        var seen = new bool[table.XSize * table.YSize];
        var queue = new Queue<(int X, int Y)>();
        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= table.XSize || y >= table.YSize || seen[x + y * table.XSize] || Id(x, y) != target) return;
            seen[x + y * table.XSize] = true;
            queue.Enqueue((x, y));
        }
        Visit(startX, startY);
        while (queue.TryDequeue(out var cell))
        {
            result.Add(cell);
            Visit(cell.X - 1, cell.Y); Visit(cell.X + 1, cell.Y); Visit(cell.X, cell.Y - 1); Visit(cell.X, cell.Y + 1);
        }
        return result;
    }

    public static TileRegion CopyRegion(RgssTable table, int x, int y, int width, int height)
    {
        var tiles = new short[width * height * 3];
        for (var z = 0; z < 3; z++)
            for (var dy = 0; dy < height; dy++)
                for (var dx = 0; dx < width; dx++)
                    tiles[dx + width * (dy + height * z)] = table[x + dx, y + dy, z];
        return new TileRegion(width, height, tiles);
    }

    /// <summary>Colle une zone (ou l'efface si <paramref name="region"/> est vide) et renvoie les cases modifiées.</summary>
    public static HashSet<(int X, int Y)> PasteRegion(RgssTable table, TileRegion region, int x, int y)
    {
        var changed = new HashSet<(int, int)>();
        for (var z = 0; z < 3; z++)
            for (var dy = 0; dy < region.Height; dy++)
                for (var dx = 0; dx < region.Width; dx++)
                {
                    int tx = x + dx, ty = y + dy;
                    if (tx < 0 || ty < 0 || tx >= table.XSize || ty >= table.YSize) continue;
                    var tile = region.Tiles[dx + region.Width * (dy + region.Height * z)];
                    if (table[tx, ty, z] == tile) continue;
                    table[tx, ty, z] = tile;
                    changed.Add((tx, ty));
                }
        return changed;
    }

    public static TilePattern Pick(RgssTable table, int layer, int x1, int y1, int x2, int y2)
    {
        int left = Math.Max(0, Math.Min(x1, x2)), top = Math.Max(0, Math.Min(y1, y2));
        int right = Math.Min(table.XSize - 1, Math.Max(x1, x2)), bottom = Math.Min(table.YSize - 1, Math.Max(y1, y2));
        if (right < left || bottom < top) return TilePattern.Empty;
        return new TilePattern(right - left + 1, bottom - top + 1, Rectangle(left, top, right, bottom).Select(c => table[c.X, c.Y, layer]).ToArray());
    }
}
