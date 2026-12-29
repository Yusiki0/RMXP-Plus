namespace RmxpPlus.Core.Services;

/// <summary>
/// Pending changes for all files (maps, MapInfos, database, scripts).
/// Nothing is written to disk before <see cref="Save"/>, which replaces each file atomically
/// after keeping a backup of it.
/// </summary>
public static class ProjectStaging
{
    // null = pending deletion
    private static readonly Dictionary<string, byte[]?> Pending = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static string DataPath(string root, string fileName) => Path.GetFullPath(Path.Combine(root, "Data", fileName));
    private static string Prefix(string root) => Path.GetFullPath(Path.Combine(root, "Data")) + Path.DirectorySeparatorChar;

    public static bool Exists(string path)
    {
        lock (Gate)
            if (Pending.TryGetValue(Path.GetFullPath(path), out var bytes)) return bytes != null;
        return File.Exists(path);
    }

    /// <summary>Current content (staged, otherwise from disk). The returned array must not be modified.</summary>
    public static byte[] Read(string path)
    {
        lock (Gate)
            if (Pending.TryGetValue(Path.GetFullPath(path), out var bytes))
                return bytes ?? throw new FileNotFoundException(L.F($"Le fichier « {Path.GetFileName(path)} » est marqué pour suppression."), path);
        return File.ReadAllBytes(path);
    }

    public static byte[]? ReadOptional(string path) => Exists(path) ? Read(path) : null;

    /// <summary>Stages some content. If it is identical to the file on disk, the staging is cleared.</summary>
    public static void Stage(string path, byte[] bytes)
    {
        path = Path.GetFullPath(path);
        var unchanged = File.Exists(path) && new FileInfo(path).Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        lock (Gate)
        {
            if (unchanged) Pending.Remove(path);
            else Pending[path] = bytes;
        }
    }

    public static void StageDelete(string path)
    {
        path = Path.GetFullPath(path);
        lock (Gate)
        {
            if (File.Exists(path)) Pending[path] = null;
            else Pending.Remove(path);
        }
    }

    public static bool IsPending(string path) { lock (Gate) return Pending.ContainsKey(Path.GetFullPath(path)); }

    public static IReadOnlyList<string> PendingFiles(string root)
    {
        var prefix = Prefix(root);
        lock (Gate) return Pending.Keys.Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void Discard(string root)
    {
        foreach (var path in PendingFiles(root)) lock (Gate) Pending.Remove(path);
    }

    /// <summary>Writes the staged files and returns the backups created.</summary>
    public static IReadOnlyList<string> Save(string root, Func<string, bool>? filter = null)
    {
        var backups = new List<string>();
        foreach (var path in PendingFiles(root))
        {
            if (filter != null && !filter(path)) continue;
            byte[]? bytes;
            lock (Gate) bytes = Pending[path];
            if (bytes != null) _ = RubyMarshal.RubyMarshalReader.Read(bytes); // refuses to write an unreadable stream
            var backup = Replace(path, bytes);
            if (backup != null) backups.Add(backup);
            lock (Gate) Pending.Remove(path);
        }
        return backups;
    }

    private static string? Replace(string path, byte[]? bytes)
    {
        var backup = $"{path}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.bak";
        if (bytes == null)
        {
            if (!File.Exists(path)) return null;
            File.Move(path, backup);
            return backup;
        }
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (!File.Exists(path)) { File.Move(temp, path); return null; }
            File.Replace(temp, path, backup);
            return backup;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
