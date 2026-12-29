using System.Diagnostics;
using System.IO;
using RmxpPlus.Core.RubyMarshal;
using RmxpPlus.Core.Services;

namespace RmxpPlus.Services;

/// <summary>Starts Game.exe for a playtest or battle test, with the same arguments as RPG Maker XP.</summary>
public static class GameLauncher
{
    private static void Start(string root, string argument)
    {
        var executable = Path.Combine(root, "Game.exe");
        if (!File.Exists(executable)) throw new InvalidOperationException(L.T("Game.exe est introuvable à la racine du projet."));
        var start = new ProcessStartInfo(executable, argument) { WorkingDirectory = root, UseShellExecute = false };
        // The RGSS library may only exist in the RPG Maker XP folder: make it visible to the game.
        if (ProjectFactory.FindLibrary(root) is not { } library)
            throw new InvalidOperationException(L.F($"La bibliothèque {ProjectFactory.LibraryName(root)} est introuvable. Installez RPG Maker XP ou copiez-la à côté de Game.exe."));
        start.Environment["PATH"] = Path.GetDirectoryName(library) + ";" + Environment.GetEnvironmentVariable("PATH");
        try { Process.Start(start)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { throw new InvalidOperationException(L.F($"Le jeu n'a pas pu démarrer : {ex.Message}"), ex); }
    }

    public static void Playtest(string root) => Start(root, "debug");

    /// <summary>The "btest" mode of the original scripts reads BT_*.rxdata copies: the project is not modified.</summary>
    public static void BattleTest(ProjectDatabase data)
    {
        foreach (var name in ProjectDatabase.ListFiles.Append("System"))
            File.WriteAllBytes(Path.Combine(data.Root, "Data", $"BT_{name}.rxdata"), RubyMarshalWriter.Write(name == "System" ? data.System : data.List(name)));
        Start(data.Root, "btest");
    }
}
