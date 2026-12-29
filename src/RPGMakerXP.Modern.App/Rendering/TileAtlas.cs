using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Rendering;

/// <summary>
/// Pixels prémultipliés de toutes les tuiles d'un tileset (autotiles assemblés compris), à quatre niveaux de détail :
/// 32, 16, 8 et 4 pixels. Construit hors du thread d'interface, puis immuable.
/// </summary>
public sealed class TileAtlas
{
    public const int Levels = 4;
    private const int AutotileTiles = 7 * 48;
    private const byte Transparent = 0, Opaque = 1, Mixed = 2;

    private readonly int[][] _pixels = new int[Levels][];
    private readonly byte[] _kinds;
    public int TileCount { get; }
    public IReadOnlyList<string> Problems { get; }

    private static readonly object Gate = new();
    private static readonly LinkedList<(string Key, TileAtlas Atlas)> Recent = new();

    public static int TilePixels(int level) => 32 >> level;

    /// <summary>Index dans l'atlas, ou -1 pour une case vide.</summary>
    public static int IndexOf(int tileId) => tileId < 48 ? -1 : tileId < 384 ? tileId - 48 : AutotileTiles + tileId - 384;

    public static TileAtlas For(TilesetData? tileset, AssetResolver resolver)
    {
        var tilesetPath = tileset == null ? null : resolver.ResolveTilesetImage(tileset.TilesetName);
        var autotilePaths = Enumerable.Range(0, 7).Select(i => tileset?.AutotileNames.ElementAtOrDefault(i) is { Length: > 0 } name ? resolver.ResolveAutotileImage(name) : null).ToArray();
        var key = string.Join("|", autotilePaths.Prepend(tilesetPath).Select(p => p == null ? "-" : ImageStore.KeyOf(p))) + "|" + tileset?.TilesetName + "|" + string.Join("|", tileset?.AutotileNames ?? []);
        lock (Gate)
        {
            for (var node = Recent.First; node != null; node = node.Next)
                if (node.Value.Key == key) { Recent.Remove(node); Recent.AddFirst(node); return node.Value.Atlas; }
        }
        var atlas = new TileAtlas(tileset, tilesetPath, autotilePaths);
        lock (Gate)
        {
            Recent.AddFirst((key, atlas));
            while (Recent.Count > 6) Recent.RemoveLast();
        }
        return atlas;
    }

    private TileAtlas(TilesetData? tileset, string? tilesetPath, string?[] autotilePaths)
    {
        var problems = new List<string>();
        var sheet = ImageStore.TryLoad(tilesetPath);
        if (sheet == null && !string.IsNullOrWhiteSpace(tileset?.TilesetName))
            problems.Add(tilesetPath == null ? L.F($"Tileset introuvable : {tileset.TilesetName}") : L.F($"Échec de lecture de l'image de tileset : {tileset.TilesetName}"));
        var sheetTiles = sheet == null ? 0 : sheet.PixelHeight / 32 * 8;
        TileCount = AutotileTiles + sheetTiles;
        var full = _pixels[0] = new int[TileCount * 1024];

        if (sheet != null)
        {
            var source = Premultiplied(sheet, out var width);
            var columns = Math.Min(8, width / 32);
            for (var i = 0; i < sheetTiles; i++)
                if (i % 8 < columns)
                    for (var y = 0; y < 32; y++)
                        Array.Copy(source, (i / 8 * 32 + y) * width + i % 8 * 32, full, (AutotileTiles + i) * 1024 + y * 32, 32);
        }

        for (var slot = 0; slot < 7; slot++)
        {
            var name = tileset?.AutotileNames.ElementAtOrDefault(slot);
            if (string.IsNullOrWhiteSpace(name)) continue;
            var image = ImageStore.TryLoad(autotilePaths[slot]);
            if (image == null || image.PixelWidth < 32 || image.PixelHeight < 32)
            {
                problems.Add(autotilePaths[slot] == null ? L.F($"Autotile introuvable : {name}") : L.F($"Échec de lecture de l'autotile : {name}"));
                continue;
            }
            var source = Premultiplied(image, out var width);
            var simple = image.PixelHeight < 128 || width < 96; // autotile d'une seule case (32 px), toutes formes identiques
            for (var shape = 0; shape < 48; shape++)
            {
                var target = (slot * 48 + shape) * 1024;
                if (simple) { for (var y = 0; y < 32; y++) Array.Copy(source, y * width, full, target + y * 32, 32); continue; }
                var p = AutotileHelper.Patterns[shape];
                Quarter(p.TopLeft, 0, 0); Quarter(p.TopRight, 16, 0); Quarter(p.BottomLeft, 0, 16); Quarter(p.BottomRight, 16, 16);
                void Quarter(AutotileHelper.SubTileCoords c, int dx, int dy)
                {
                    for (var y = 0; y < 16; y++) Array.Copy(source, (c.Y + y) * width + c.X, full, target + (dy + y) * 32 + dx, 16);
                }
            }
        }
        Problems = problems;

        _kinds = new byte[TileCount];
        Parallel.For(0, TileCount, i =>
        {
            bool any = false, all = true;
            foreach (var pixel in full.AsSpan(i * 1024, 1024))
            {
                var alpha = pixel >>> 24;
                any |= alpha != 0;
                all &= alpha == 255;
            }
            _kinds[i] = all ? Opaque : any ? Mixed : Transparent;
        });
        for (var level = 1; level < Levels; level++) _pixels[level] = Halve(_pixels[level - 1], TilePixels(level - 1));
    }

    private static int[] Premultiplied(BitmapSource image, out int width)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        width = converted.PixelWidth;
        var pixels = new int[width * converted.PixelHeight];
        converted.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    private int[] Halve(int[] source, int size)
    {
        var half = size / 2;
        var result = new int[TileCount * half * half];
        Parallel.For(0, TileCount, i =>
        {
            int from = i * size * size, to = i * half * half;
            for (var y = 0; y < half; y++)
                for (var x = 0; x < half; x++)
                {
                    var at = from + y * 2 * size + x * 2;
                    uint a = (uint)source[at], b = (uint)source[at + 1], c = (uint)source[at + size], d = (uint)source[at + size + 1];
                    var rb = ((a & 0xFF00FF) + (b & 0xFF00FF) + (c & 0xFF00FF) + (d & 0xFF00FF) + 0x20002) >> 2 & 0xFF00FF;
                    var ag = ((a >> 8 & 0xFF00FF) + (b >> 8 & 0xFF00FF) + (c >> 8 & 0xFF00FF) + (d >> 8 & 0xFF00FF) + 0x20002) >> 2 & 0xFF00FF;
                    result[to + y * half + x] = (int)(rb | ag << 8);
                }
        });
        return result;
    }

    /// <summary>Superpose une tuile. <paramref name="opacity"/> : 0 à 256.</summary>
    public void Blend(int index, int level, int[] target, int stride, int offset, int opacity = 256)
    {
        if (index < 0) return;
        var size = TilePixels(level);
        if (index >= TileCount) { Missing(target, stride, offset, size); return; }
        var kind = _kinds[index];
        if (kind == Transparent) return;
        var source = _pixels[level];
        var from = index * size * size;
        if (kind == Opaque && opacity == 256)
        {
            for (var y = 0; y < size; y++, from += size, offset += stride) Array.Copy(source, from, target, offset, size);
            return;
        }
        for (var y = 0; y < size; y++, offset += stride - size)
            for (var x = 0; x < size; x++, offset++)
            {
                var s = (uint)source[from++];
                if (s == 0) continue;
                if (opacity != 256) s = Scale(s, (uint)opacity);
                var alpha = s >> 24;
                target[offset] = alpha == 255 ? (int)s : (int)(s + Scale((uint)target[offset], 256 - alpha - (alpha >> 7)));
            }
    }

    private static uint Scale(uint pixel, uint factor) =>
        ((pixel & 0xFF00FF) * factor >> 8 & 0xFF00FF) | ((pixel >> 8 & 0xFF00FF) * factor & 0xFF00FF00);

    // Tuile hors du tileset : damier discret, comme un repère de ressource manquante.
    private static void Missing(int[] target, int stride, int offset, int size)
    {
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                target[offset + y * stride + x] = ((x * 2 / size + y * 2 / size) & 1) == 0 ? unchecked((int)0xFF7C2D5B) : unchecked((int)0xFF3B1530);
    }

    public static void Darken(int[] buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var p = (uint)buffer[i];
            if (p != 0) buffer[i] = (int)((p & 0xFF000000) | (p >> 1 & 0x7F7F7F));
        }
    }
}
