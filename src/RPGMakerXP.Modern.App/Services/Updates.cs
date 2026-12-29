using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Services;

public enum UpdateStage { None, Checking, UpToDate, Unreachable, Available, Downloading, Ready, Failed }

/// <summary>Recherche d'une nouvelle version, téléchargement et passage à l'installateur. À utiliser depuis le thread d'interface.</summary>
public static class Updates
{
    private static HttpClient _client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "RMXP Plus");
    private static string? _setupPath;

    public static UpdateStage Stage { get; private set; }
    public static ReleaseInfo? Release { get; private set; }
    public static double Progress { get; private set; }
    public static string Error { get; private set; } = "";
    public static event Action? Changed;

    public static Version Current { get; } = typeof(Updates).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);
    /// <summary>Vrai pour un éditeur posé par l'installateur : lui seul peut se remplacer. Sinon, la page de la version s'ouvre.</summary>
    private static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "Desinstaller.exe"));
    public static bool CanInstall => IsInstalled && Release?.Setup != null;

    private static void Set(UpdateStage stage) { Stage = stage; Changed?.Invoke(); }

    /// <param name="manual">Demandé par l'utilisateur : le résultat s'affiche toujours, même pour une version masquée.</param>
    public static async Task Check(bool manual)
    {
        if (Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Ready) return;
        if (manual) Set(UpdateStage.Checking);
        else RemoveOldSetups();
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            Release = await ReleaseFeed.LatestAsync(_client, limit.Token);
            var newer = Release != null && Release.Version > Current && (manual || Release.Version.ToString() != UserSettings.Current.IgnoredVersion);
            Set(newer ? UpdateStage.Available : manual ? UpdateStage.UpToDate : UpdateStage.None);
        }
        // Sans réseau, la recherche automatique reste silencieuse.
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or FormatException) { Set(manual ? UpdateStage.Unreachable : UpdateStage.None); }
    }

    // L'installateur de la mise à jour précédente ne sert plus ; s'il tourne encore, il partira au prochain démarrage.
    private static void RemoveOldSetups()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Fichier temporaire encore utilisé. */ }
    }

    public static void Ignore()
    {
        UserSettings.Current.IgnoredVersion = Release?.Version.ToString();
        UserSettings.Current.Save();
        Set(UpdateStage.None);
    }

    /// <summary>Télécharge et vérifie l'installateur. Renvoie vrai quand il est prêt à être lancé.</summary>
    public static async Task<bool> Download()
    {
        if (Release?.Setup is not { } setup || Stage == UpdateStage.Downloading) return false;
        Progress = 0;
        Set(UpdateStage.Downloading);
        try
        {
            var shown = 0;
            var progress = new Progress<double>(value =>
            {
                if (Stage != UpdateStage.Downloading || (int)(value * 100) == shown) return;
                shown = (int)(value * 100);
                Progress = value;
                Changed?.Invoke();
            });
            _setupPath = await Task.Run(() => ReleaseFeed.DownloadAsync(_client, setup, Folder, progress));
            Set(UpdateStage.Ready);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Error = ex is InvalidDataException ? ex.Message : L.T("Le téléchargement a échoué. Vérifiez votre connexion et réessayez.");
            Set(UpdateStage.Failed);
            return false;
        }
    }

    /// <summary>Ferme l'éditeur puis lance l'installateur, qui le rouvrira. Si l'utilisateur refuse de fermer, rien ne se passe.</summary>
    public static void Install(Window main)
    {
        if (_setupPath is not { } path || !File.Exists(path)) { Set(UpdateStage.Available); return; }
        void Launch(object? sender, EventArgs e) => Process.Start(new ProcessStartInfo(path, "/MAJ") { UseShellExecute = true })?.Dispose();
        main.Closed += Launch;
        main.Close();
        if (main.IsVisible) main.Closed -= Launch;
    }
}
