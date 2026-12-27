using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RPGMakerXP.Modern.Services;

/// <summary>Images décodées, gelées et partagées par toutes les fenêtres (cache borné), avec rotation de teinte RGSS.</summary>
public static class ImageStore
{
    private const int MaxEntries = 256;
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> Order = new();
    private static readonly object Gate = new();

    public static string KeyOf(string path) => $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}";

    public static BitmapSource? TryLoad(string? path, int hue = 0)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try { return Load(path, hue); }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { return null; }
    }

    public static BitmapSource Load(string path, int hue = 0)
    {
        hue = ((hue % 360) + 360) % 360;
        var key = $"{KeyOf(path)}|{hue}";
        lock (Gate) if (Cache.TryGetValue(key, out var cached)) return cached;

        BitmapSource bitmap;
        using (var stream = File.OpenRead(path))
            bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        // 96 ppp imposés : un PNG à 72 ppp ne doit pas changer de taille à l'écran.
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int width = converted.PixelWidth, height = converted.PixelHeight;
        var pixels = new int[width * height];
        converted.CopyPixels(pixels, width * 4, 0);
        if (hue != 0) RotateHue(pixels, hue);
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        result.Freeze();

        lock (Gate)
        {
            if (Cache.TryAdd(key, result)) Order.AddLast(key);
            while (Cache.Count > MaxEntries) { Cache.Remove(Order.First!.Value); Order.RemoveFirst(); }
        }
        return result;
    }

    private static void RotateHue(int[] pixels, int hue)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if ((p >>> 24) == 0) continue;
            double r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
            if (delta == 0) continue;
            var h = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
            h = ((h * 60 + hue) % 360 + 360) % 360 / 60;
            var sector = (int)h;
            var f = h - sector;
            double q = max - delta * f, t = min + delta * f;
            (r, g, b) = sector switch { 0 => (max, t, min), 1 => (q, max, min), 2 => (min, max, t), 3 => (min, q, max), 4 => (t, min, max), _ => (max, min, q) };
            pixels[i] = (p & unchecked((int)0xFF000000)) | ((int)Math.Round(r) << 16) | ((int)Math.Round(g) << 8) | (int)Math.Round(b);
        }
    }

    public static BitmapSource? Crop(BitmapSource? source, int x, int y, int width, int height)
    {
        if (source == null || width <= 0 || height <= 0 || x < 0 || y < 0 || x + width > source.PixelWidth || y + height > source.PixelHeight) return null;
        var crop = new CroppedBitmap(source, new Int32Rect(x, y, width, height));
        crop.Freeze();
        return crop;
    }

    /// <summary>Image d'un charset 4 × 4 (direction 2/4/6/8, motif 0 à 3).</summary>
    public static BitmapSource? CharacterFrame(BitmapSource? charset, int direction, int pattern)
    {
        if (charset == null) return null;
        int w = charset.PixelWidth / 4, h = charset.PixelHeight / 4;
        var row = direction switch { 4 => 1, 6 => 2, 8 => 3, _ => 0 };
        return Crop(charset, Math.Clamp(pattern, 0, 3) * w, row * h, w, h);
    }
}
