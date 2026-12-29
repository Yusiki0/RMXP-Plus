using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using RmxpPlus.Core.Services;

namespace RmxpPlus.Services;

public enum UpdateStage { None, Checking, UpToDate, Unreachable, Available, Downloading, Ready, Failed }

/// <summary>Checks for a new version, downloads it and hands over to the installer. Use from the UI thread.</summary>
public static class Updates
{
    private static HttpClient _client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "RMXP Plus");
    private static string? _setupPath;
    private static CancellationTokenSource? _download;

    public static UpdateStage Stage { get; private set; }
    public static ReleaseInfo? Release { get; private set; }
    public static double Progress { get; private set; }
    public static string Error { get; private set; } = "";
    public static event Action? Changed;

    public static Version Current { get; } = typeof(Updates).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);
    /// <summary>True for an editor placed by the installer: only that one can replace itself. Otherwise the release page opens.</summary>
    private static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "Desinstaller.exe"));
    public static bool CanInstall => IsInstalled && Release?.Setup != null;

    private static void Set(UpdateStage stage) { Stage = stage; Changed?.Invoke(); }

    /// <param name="manual">Requested by the user: the result is always shown, even for a hidden version.</param>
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
        // Without a network, the automatic check stays silent.
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or FormatException) { Set(manual ? UpdateStage.Unreachable : UpdateStage.None); }
    }

    // The installer of the previous update is no longer needed; if it is still running, it will go at the next startup.
    private static void RemoveOldSetups()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Temporary file still in use. */ }
    }

    public static void Ignore()
    {
        UserSettings.Current.IgnoredVersion = Release?.Version.ToString();
        UserSettings.Current.Save();
        Set(UpdateStage.None);
    }

    /// <summary>Stops the current download and goes back to the offer.</summary>
    public static void CancelDownload() => _download?.Cancel();

    /// <summary>Downloads and verifies the installer. Returns true when it is ready to run.</summary>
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
            _download = new CancellationTokenSource();
            var cancel = _download.Token;
            _setupPath = await Task.Run(() => ReleaseFeed.DownloadAsync(_client, setup, Folder, progress, cancel));
            Set(UpdateStage.Ready);
            return true;
        }
        catch (OperationCanceledException) when (_download?.IsCancellationRequested == true) { Set(UpdateStage.Available); return false; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Error = ex is InvalidDataException ? ex.Message : L.T("Le téléchargement a échoué. Vérifiez votre connexion et réessayez.");
            Set(UpdateStage.Failed);
            return false;
        }
    }

    /// <summary>Closes the editor, then starts the installer, which reopens it. If the user refuses to close, nothing happens.</summary>
    public static void Install(Window main)
    {
        if (_setupPath is not { } path || !File.Exists(path)) { Set(UpdateStage.Available); return; }
        void Launch(object? sender, EventArgs e) => Process.Start(new ProcessStartInfo(path, "/MAJ") { UseShellExecute = true })?.Dispose();
        main.Closed += Launch;
        main.Close();
        if (main.IsVisible) main.Closed -= Launch;
    }
}
