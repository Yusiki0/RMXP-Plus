using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using RmxpPlus.Core.RubyMarshal;
using RmxpPlus.Core.Services;
using RmxpPlus.Rendering;

namespace RmxpPlus.Services;

/// <summary>Name, map count and picture of a project, read without opening it. The picture is kept in %LOCALAPPDATA%\RMXP Plus\previews.</summary>
public sealed record ProjectPreview(string Name, int MapCount, BitmapSource? Image)
{
    private const int Columns = 30, Rows = 14;
    private static readonly string Folder = Path.Combine(UserSettings.Folder, "previews");

    /// <summary>Call off the UI thread. An unreadable project gives a card without a picture, never an error.</summary>
    public static ProjectPreview Load(string root, int? lastMap, string? rtpPath)
    {
        var name = Path.GetFileName(root.TrimEnd('\\', '/'));
        var count = 0;
        try
        {
            name = NameOf(root) ?? name;
            var maps = MapTreeEditor.Load(root).Select(m => m.Id).ToList();
            count = maps.Count;
            var system = new ProjectDatabase(root).System;
            var start = system.Int("start_map_id");
            // Same order as when opening the project: the preview shows the map you land on. The next ones are only used if it is entirely empty.
            var candidates = new[] { lastMap ?? 0, system.Int("edit_map_id"), start }.Concat(maps.Take(6)).Where(maps.Contains).Distinct().ToList();
            var cache = CachePath(root, candidates);
            if (File.Exists(cache)) return new(name, count, ImageStore.TryLoad(cache));

            var tilesets = RpgMakerDecoder.DecodeTilesets(File.ReadAllBytes(ProjectStaging.DataPath(root, "Tilesets.rxdata")));
            var resolver = new AssetResolver(root, rtpPath);
            foreach (var id in candidates)
            {
                var map = EventMapEditor.LoadPendingMap(root, id);
                if (map.TileData is not { } table) continue;
                var (x, y) = id == start ? (system.Int("start_x"), system.Int("start_y")) : (map.Width / 2, map.Height / 2);
                if (MapPicture.Compose(table, TileAtlas.For(tilesets.GetValueOrDefault(map.TilesetId), resolver), Columns, Rows, x, y) is not { } image) continue;
                Keep(cache, image);
                return new(name, count, image);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or UnauthorizedAccessException or RubyMarshalException or NotSupportedException or IndexOutOfRangeException or OverflowException) { /* The card remains usable without a preview. */ }
        return new(name, count, null);
    }

    private static string? NameOf(string root)
    {
        var ini = Path.Combine(root, "Game.ini");
        if (!File.Exists(ini)) return null;
        var line = ProjectFactory.ReadIniText(ini).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Title=", StringComparison.OrdinalIgnoreCase));
        return line?["Title=".Length..].Trim() is { Length: > 0 } title && !title.Equals("Untitled", StringComparison.OrdinalIgnoreCase) ? title : null; // without a real title, the folder name says more
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    // The leading number changes with the way pictures are composed; the rest, whenever a candidate map or the tilesets change.
    private static string CachePath(string root, List<int> maps)
    {
        var stamp = string.Join("|", maps.Select(id => $"Map{id:D3}.rxdata").Append("Tilesets.rxdata").Append("System.rxdata").Select(f => $"{f}:{File.GetLastWriteTimeUtc(ProjectStaging.DataPath(root, f)).Ticks}"));
        return Path.Combine(Folder, $"{Hash(root.ToUpperInvariant())}-{Hash("2|" + stamp)}.png");
    }

    private static void Keep(string path, BitmapSource image)
    {
        try
        {
            Forget(path);
            Directory.CreateDirectory(Folder);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(path);
            encoder.Save(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* The preview will be composed again next time. */ }
    }

    // One picture per project.
    private static void Forget(string path)
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var old in Directory.EnumerateFiles(Folder, Path.GetFileName(path)[..17] + "*.png").ToList()) File.Delete(old);
    }
    public static void Remove(string root)
    {
        try { Forget(Path.Combine(Folder, Hash(root.ToUpperInvariant()) + "-.png")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Harmless cache file. */ }
    }
}
