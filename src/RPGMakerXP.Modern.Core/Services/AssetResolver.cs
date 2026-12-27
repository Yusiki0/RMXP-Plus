using Microsoft.Win32;

namespace RPGMakerXP.Modern.Core.Services;

public sealed class AssetResolver
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp"];

    public static readonly string[] AudioExtensions = [".ogg", ".mp3", ".wav", ".mid", ".midi", ".wma"];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, List<string>>> _directories = new(StringComparer.OrdinalIgnoreCase);

    public string ProjectRoot { get; }
    public string? RtpPath { get; set; }

    public AssetResolver(string projectRoot, string? explicitRtpPath = null)
    {
        ProjectRoot = projectRoot ?? throw new ArgumentNullException(nameof(projectRoot));
        RtpPath = explicitRtpPath ?? FindRtpPath(projectRoot);
    }

    /// <summary>
    /// Recherche le chemin d'accès au RTP standard à partir du Game.ini ou de la base de registre Windows.
    /// </summary>
    public static string? FindRtpPath(string projectRoot, string defaultRtpName = "Standard")
    {
        var rtpName = GetRtpNameFromIni(projectRoot) ?? defaultRtpName;

        // 1. Recherche dans le registre Windows (64-bit et 32-bit)
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var regPaths = new[]
                {
                    @"SOFTWARE\WOW6432Node\Enterbrain\RGSS\RTP",
                    @"SOFTWARE\Enterbrain\RGSS\RTP"
                };

                foreach (var regKey in regPaths)
                {
                    using var hklmKey = Registry.LocalMachine.OpenSubKey(regKey);
                    if (hklmKey?.GetValue(rtpName) is string pathFromReg && Directory.Exists(pathFromReg))
                        return pathFromReg;

                    using var hkcuKey = Registry.CurrentUser.OpenSubKey(regKey);
                    if (hkcuKey?.GetValue(rtpName) is string pathFromHkcu && Directory.Exists(pathFromHkcu))
                        return pathFromHkcu;
                }
            }
        }
        catch
        {
            // Ignorer silencieusement les erreurs d'accès au registre
        }

        // 2. Vérification des chemins d'installation standards connus
        var standardCandidates = new[]
        {
            @"C:\Program Files (x86)\RPG Maker XP\Standard",
            @"C:\Program Files\RPG Maker XP\Standard",
            @"C:\Program Files (x86)\Common Files\Enterbrain\RGSS\Standard",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "RPG Maker XP", "Standard"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RPG Maker XP", "Standard")
        };

        foreach (var candidate in standardCandidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
                return candidate;
        }

        return null;
    }

    public static string? GetRtpNameFromIni(string projectRoot)
    {
        var iniPath = Path.Combine(projectRoot, "Game.ini");
        if (!File.Exists(iniPath)) return null;

        try
        {
            var lines = File.ReadAllLines(iniPath);
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("RTP1=", StringComparison.OrdinalIgnoreCase))
                {
                    var val = trimmed["RTP1=".Length..].Trim();
                    if (!string.IsNullOrEmpty(val)) return val;
                }
            }
        }
        catch
        {
            // Ne pas lever d'exception en lecture de configuration
        }

        return null;
    }

    /// <summary>
    /// Résout le fichier graphique d'un tileset (Graphics/Tilesets/name).
    /// Recherche d'abord dans le dossier du projet, puis dans le RTP.
    /// </summary>
    public string? ResolveTilesetImage(string tilesetName)
    {
        if (string.IsNullOrWhiteSpace(tilesetName)) return null;
        return ResolveAsset("Graphics", "Tilesets", tilesetName);
    }

    /// <summary>
    /// Résout le fichier graphique d'un autotile (Graphics/Autotiles/name).
    /// </summary>
    public string? ResolveAutotileImage(string autotileName)
    {
        if (string.IsNullOrWhiteSpace(autotileName)) return null;
        return ResolveAsset("Graphics", "Autotiles", autotileName);
    }

    /// <summary>
    /// Recherche un fichier d'asset dans le dossier du projet puis dans le RTP,
    /// avec insensibilité à la casse et support de plusieurs extensions.
    /// </summary>
    public string? ResolveAsset(string category, string subCategory, string fileNameWithoutExt)
    {
        // 1. Chercher dans le projet local
        var localDir = Path.Combine(ProjectRoot, category, subCategory);
        var localMatch = FindFileWithExtensions(localDir, fileNameWithoutExt);
        if (localMatch != null) return localMatch;

        // 2. Chercher dans le RTP si disponible
        if (!string.IsNullOrEmpty(RtpPath))
        {
            var rtpDir = Path.Combine(RtpPath, category, subCategory);
            var rtpMatch = FindFileWithExtensions(rtpDir, fileNameWithoutExt);
            if (rtpMatch != null) return rtpMatch;
        }

        return null;
    }

    public IReadOnlyList<(string Name, string Path)> EnumerateAssets(string category, string subCategory)
    {
        var projectAssets = GetAssets(Path.Combine(ProjectRoot, category, subCategory));
        if (projectAssets.Count > 0 || string.IsNullOrWhiteSpace(RtpPath))
            return projectAssets;

        return GetAssets(Path.Combine(RtpPath, category, subCategory));

        static IReadOnlyList<(string Name, string Path)> GetAssets(string directory)
        {
            if (!Directory.Exists(directory))
                return [];

            return Directory.EnumerateFiles(directory)
                .Where(path => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Select(path => (Name: Path.GetFileNameWithoutExtension(path), Path: path))
                .DistinctBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    /// <summary>Ressources du projet puis du RTP, comme dans le gestionnaire de RMXP (une ressource locale masque celle du RTP).</summary>
    public IReadOnlyList<(string Name, string Path, bool IsProject)> EnumerateAll(string category, string subCategory, bool audio = false)
    {
        var extensions = audio ? AudioExtensions : ImageExtensions;
        IEnumerable<(string, string, bool)> From(string? root, bool project)
        {
            if (string.IsNullOrWhiteSpace(root)) return [];
            var directory = Path.Combine(root, category, subCategory);
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory)
                    .Where(p => extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
                    .Select(p => (Path.GetFileNameWithoutExtension(p), p, project))
                : [];
        }
        return From(ProjectRoot, true).Concat(From(RtpPath, false))
            .DistinctBy(a => a.Item1, StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a.Item1, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string? ResolveAudio(string section, string name) => string.IsNullOrWhiteSpace(name) ? null :
        FindFile(Path.Combine(ProjectRoot, "Audio", section), name, AudioExtensions) ??
        (string.IsNullOrEmpty(RtpPath) ? null : FindFile(Path.Combine(RtpPath, "Audio", section), name, AudioExtensions));

    private string? FindFileWithExtensions(string directory, string baseName) => FindFile(directory, baseName, ImageExtensions);

    // Chaque dossier est indexé une fois : résoudre des centaines d'événements ne relit plus le disque.
    private string? FindFile(string directory, string baseName, string[] extensions)
    {
        var relativeFolder = Path.GetDirectoryName(baseName.Replace('/', '\\'));
        if (!string.IsNullOrEmpty(relativeFolder)) directory = Path.Combine(directory, relativeFolder);
        var name = Path.GetFileName(baseName);
        var index = _directories.GetOrAdd(directory, static path =>
        {
            var files = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Directory.Exists(path))
                    foreach (var file in Directory.EnumerateFiles(path))
                    {
                        var key = Path.GetFileNameWithoutExtension(file);
                        if (!files.TryGetValue(key, out var list)) files[key] = list = [];
                        list.Add(file);
                    }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Dossier inaccessible : aucune ressource. */ }
            return files;
        });
        string? Match(string key) => index.TryGetValue(key, out var list)
            ? list.FirstOrDefault(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) : null;
        return Match(name) ?? Match(Path.GetFileNameWithoutExtension(name));
    }
}
