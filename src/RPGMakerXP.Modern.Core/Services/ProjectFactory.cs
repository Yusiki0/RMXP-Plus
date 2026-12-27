using System.IO.Compression;
using System.Text;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Opérations sur le dossier du projet : création, titre du jeu, archive de distribution.</summary>
public static class ProjectFactory
{
    private static readonly string[] Folders =
    [
        "Audio/BGM", "Audio/BGS", "Audio/ME", "Audio/SE", "Graphics/Animations", "Graphics/Autotiles", "Graphics/Battlebacks", "Graphics/Battlers", "Graphics/Characters", "Graphics/Fogs",
        "Graphics/Gameovers", "Graphics/Icons", "Graphics/Panoramas", "Graphics/Pictures", "Graphics/Tilesets", "Graphics/Titles", "Graphics/Transitions", "Graphics/Windowskins"
    ];

    /// <param name="template">Dossier « System » de RPG Maker XP (Game.exe et Data).</param>
    public static void Create(string target, string title, string template)
    {
        foreach (var folder in Folders) Directory.CreateDirectory(Path.Combine(target, folder));
        var data = Directory.CreateDirectory(Path.Combine(target, "Data")).FullName;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(template, "Data"), "*.rxdata")) File.Copy(file, Path.Combine(data, Path.GetFileName(file)), false);
        var executable = Path.Combine(template, "Game.exe");
        if (File.Exists(executable)) File.Copy(executable, Path.Combine(target, "Game.exe"), false);
        File.WriteAllText(Path.Combine(target, "Game.ini"), $"[Game]\r\nLibrary=RGSS104E.dll\r\nScripts=Data\\Scripts.rxdata\r\nTitle={title}\r\nRTP1=Standard\r\nRTP2=\r\nRTP3=\r\n", IniEncoding);
        File.WriteAllText(Path.Combine(target, "Game.rxproj"), "RPGXP 1.03", Encoding.ASCII);
    }

    // Game.exe lit l'ini avec l'API ANSI de Windows ; Latin-1 couvre les titres d'Europe occidentale.
    private static readonly Encoding IniEncoding = Encoding.Latin1;

    public static string ReadIniText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return IniEncoding.GetString(bytes); }
    }

    /// <summary>Remplace la ligne Title= sans toucher au reste du fichier.</summary>
    public static void SetTitle(string root, string title)
    {
        var path = Path.Combine(root, "Game.ini");
        var lines = File.Exists(path) ? ReadIniText(path).Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList() : ["[Game]", "Library=RGSS104E.dll", "Scripts=Data\\Scripts.rxdata", "RTP1=Standard"];
        var index = lines.FindIndex(l => l.TrimStart().StartsWith("Title=", StringComparison.OrdinalIgnoreCase));
        if (index >= 0) lines[index] = "Title=" + title;
        else lines.Insert(Math.Min(1, lines.Count), "Title=" + title);
        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", IniEncoding);
    }

    /// <summary>Bibliothèque RGSS déclarée par Game.ini.</summary>
    public static string LibraryName(string root)
    {
        var ini = Path.Combine(root, "Game.ini");
        var line = File.Exists(ini) ? ReadIniText(ini).Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("Library=", StringComparison.OrdinalIgnoreCase)) : null;
        return line?.Trim()["Library=".Length..].Trim() is { Length: > 0 } name ? name : "RGSS104E.dll";
    }

    /// <summary>Emplacement de cette bibliothèque : projet, installation de RPG Maker XP, puis Windows.</summary>
    public static string? FindLibrary(string root)
    {
        var name = LibraryName(root);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var folders = new List<string?>
        {
            root, Path.GetDirectoryName(AssetResolver.FindRtpPath(root)?.TrimEnd('\\', '/')), Path.Combine(programs, "RPG Maker XP"),
            Environment.GetFolderPath(Environment.SpecialFolder.SystemX86)
        };
        return folders.Where(f => !string.IsNullOrEmpty(f)).Select(f => Path.Combine(f!, name)).FirstOrDefault(File.Exists);
    }

    /// <summary>Archive jouable : sans sauvegardes, copies de secours ni fichiers de test.</summary>
    public static int Export(string root, string zipPath)
    {
        var count = 0;
        var target = Path.GetFullPath(zipPath);
        var temporary = target + ".tmp";
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                // Sans la bibliothèque RGSS, le jeu ne démarrerait pas chez les joueurs.
                if (FindLibrary(root) is { } library && !File.Exists(Path.Combine(root, Path.GetFileName(library))))
                {
                    archive.CreateEntryFromFile(library, Path.GetFileName(library), CompressionLevel.Optimal);
                    count++;
                }
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(root, file);
                    var top = relative.Split(Path.DirectorySeparatorChar)[0];
                    var name = Path.GetFileName(file);
                    var isGame = top is "Audio" or "Data" or "Graphics" or "Fonts" || (top == name && Path.GetExtension(name).ToLowerInvariant() is ".exe" or ".ini" or ".dll" or ".rgssad");
                    if (!isGame || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.StartsWith("BT_", StringComparison.Ordinal)) continue;
                    archive.CreateEntryFromFile(file, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                    count++;
                }
            }
            File.Move(temporary, target, true);
            return count;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
