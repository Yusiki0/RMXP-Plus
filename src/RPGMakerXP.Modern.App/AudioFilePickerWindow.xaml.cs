using System.IO;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using RPGMakerXP.Modern.Audio;

namespace RPGMakerXP.Modern;

public partial class AudioFilePickerWindow : Window
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ogg", ".mp3", ".wav", ".mid", ".midi", ".wma"
    };

    private readonly string _section;
    private readonly List<AudioAsset> _assets = [];
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase) { string.Empty };
    // Surveille la fin du son écouté.
    private readonly DispatcherTimer _endTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private IPreviewSound? _sound;
    private AudioListEntry? _previewEntry;
    private CancellationTokenSource? _previewCancellation;
    private string _currentFolder = string.Empty;

    public string? SelectedAudioName { get; private set; }
    public int? SelectedVolume { get; private set; }
    public int? SelectedTempo { get; private set; }

    public AudioFilePickerWindow(
        string section,
        string projectRoot,
        string? currentName = null,
        string currentVolume = "100",
        string currentTempo = "100",
        string? rtpPath = null,
        bool testOnly = false)
    {
        InitializeComponent();
        _endTimer.Tick += (_, _) =>
        {
            if (_sound is not { IsFinished: true }) return;
            var name = _previewEntry?.Asset?.FileName;
            StopCurrentPreview();
            PreviewStatus.Text = L.F($"{name} · aperçu terminé");
        };
        _section = section;
        SectionTitle.Text = L.F($"Sélectionner un fichier {_section}");
        SectionHint.Text = L.F($"Parcourez Audio\\{_section} et prévisualisez un fichier avant de le valider.");
        VolumeSlider.Value = ParseSetting(currentVolume, 100, 0, 100);
        TempoSlider.Value = ParseSetting(currentTempo, 100, 50, 150);
        UpdateAudioSettingLabels();
        LoadAssets(projectRoot, rtpPath);
        if (testOnly)
        {
            Title = L.T("Test audio");
            SectionTitle.Text = L.F($"Test audio — {_section}");
            SectionHint.Text = L.T("Écoutez les sons du projet et du RTP ; volume et tempo s'appliquent à l'aperçu.");
            SelectAudioButton.Visibility = Visibility.Collapsed;
        }
        ShowFolder(string.Empty);
        SelectCurrentAsset(currentName);
        Closed += (_, _) => StopCurrentPreview();
    }

    private static double ParseSetting(string value, int fallback, int minimum, int maximum) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, minimum, maximum)
            : fallback;

    private void AudioSettingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateAudioSettingLabels();
        ApplySettings();
    }

    private void ApplySettings()
    {
        if (_sound == null) return;
        _sound.Volume = (int)VolumeSlider.Value;
        _sound.Pitch = (int)TempoSlider.Value;
    }

    private void UpdateAudioSettingLabels()
    {
        if (VolumeValueText is not null && VolumeSlider is not null)
            VolumeValueText.Text = $"{(int)VolumeSlider.Value}%";
        if (TempoValueText is not null && TempoSlider is not null)
            TempoValueText.Text = $"{(int)TempoSlider.Value}%";
    }

    private void LoadAssets(string projectRoot, string? rtpPath)
    {
        var inaccessibleFolders = new List<string>();
        AddAssets(Path.Combine(projectRoot, "Audio", _section));
        // Comme RMXP : les sons du RTP complètent ceux du projet, qui restent prioritaires.
        if (!string.IsNullOrWhiteSpace(rtpPath)) AddAssets(Path.Combine(rtpPath, "Audio", _section));

        CatalogStatus.Text = _assets.Count == 0
            ? L.F($"Aucun fichier audio trouvé dans Audio\\{_section}, ni dans le projet ni dans le RTP.")
            : L.F($"{_assets.Count} fichier(s), projet et RTP");
        if (inaccessibleFolders.Count > 0)
            CatalogStatus.Text += L.F($" · {inaccessibleFolders.Count} dossier(s) inaccessible(s)");

        void AddAssets(string rootPath)
        {
            if (!Directory.Exists(rootPath))
                return;

            Enumerate(rootPath);

            void Enumerate(string directory)
            {
                string[] files;
                string[] childDirectories;
                try
                {
                    files = Directory.GetFiles(directory);
                    childDirectories = Directory.GetDirectories(directory);
                }
                catch (UnauthorizedAccessException)
                {
                    inaccessibleFolders.Add(directory);
                    return;
                }
                catch (IOException)
                {
                    inaccessibleFolders.Add(directory);
                    return;
                }

                foreach (var file in files)
                {
                    if (!AudioExtensions.Contains(Path.GetExtension(file)))
                        continue;

                    var relativePath = Path.GetRelativePath(rootPath, file);
                    var relativeName = Path.ChangeExtension(relativePath, null) ?? relativePath;
                    var relativeFolder = Path.GetDirectoryName(relativePath) ?? string.Empty;
                    relativeFolder = relativeFolder == "." ? string.Empty : relativeFolder;
                    var asset = new AudioAsset(
                        relativeName,
                        relativeFolder,
                        Path.GetFileName(file),
                        Path.GetExtension(file),
                        file);

                    var existingIndex = _assets.FindIndex(existing =>
                        string.Equals(existing.RelativeName, relativeName, StringComparison.OrdinalIgnoreCase));
                    if (existingIndex < 0)
                        _assets.Add(asset);
                }

                foreach (var childDirectory in childDirectories.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    var relativeFolder = Path.GetRelativePath(rootPath, childDirectory);
                    _folders.Add(relativeFolder);
                    Enumerate(childDirectory);
                }
            }
        }
    }

    private void SelectCurrentAsset(string? currentName)
    {
        if (string.IsNullOrWhiteSpace(currentName))
            return;

        var cleanName = Path.ChangeExtension(currentName.Replace('/', '\\'), null)?.Replace('/', '\\');
        var asset = _assets.FirstOrDefault(candidate =>
            string.Equals(candidate.RelativeName.Replace('/', '\\'), cleanName, StringComparison.OrdinalIgnoreCase));
        if (asset is null)
            return;

        ShowFolder(asset.RelativeFolder);
        var entry = AudioList.Items.Cast<AudioListEntry>()
            .FirstOrDefault(item => ReferenceEquals(item.Asset, asset));
        if (entry is null)
            return;

        AudioList.SelectedItem = entry;
        AudioList.ScrollIntoView(entry);
    }

    private void ShowFolder(string relativeFolder)
    {
        _currentFolder = relativeFolder;
        var fullFolder = string.IsNullOrEmpty(relativeFolder)
            ? $"Audio\\{_section}"
            : $"Audio\\{_section}\\{relativeFolder.Replace('/', '\\')}";
        FolderPathText.Text = fullFolder;
        UpFolderButton.IsEnabled = !string.IsNullOrEmpty(relativeFolder);

        var entries = new List<AudioListEntry>();
        var childFolders = _folders
            .Where(folder => !string.IsNullOrEmpty(folder) &&
                             string.Equals(Path.GetDirectoryName(folder) ?? string.Empty, relativeFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(folder => Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase);
        entries.AddRange(childFolders.Select(folder =>
            new AudioListEntry(Path.GetFileName(folder), L.T("DOSSIER"), folder, null)));

        var folderAssets = _assets
            .Where(asset => string.Equals(asset.RelativeFolder, relativeFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(asset => asset.FileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(asset => asset.Extension, StringComparer.OrdinalIgnoreCase);
        entries.AddRange(folderAssets.Select(asset =>
            new AudioListEntry(asset.FileName, asset.Extension.TrimStart('.').ToUpperInvariant(), relativeFolder, asset)));

        AudioList.ItemsSource = entries;
        FolderCountText.Text = L.F($"{entries.Count} élément(s)");
    }

    private void UpFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentFolder))
            return;

        StopCurrentPreview();
        PreviewStatus.Text = L.T("Sélectionnez un fichier à écouter.");
        ShowFolder(Path.GetDirectoryName(_currentFolder) ?? string.Empty);
    }

    private void AudioList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        StopCurrentPreview();
        if (AudioList.SelectedItem is not AudioListEntry { Asset: { } asset })
        {
            PreviewStatus.Text = L.T("Sélectionnez un fichier à écouter.");
            return;
        }

        PreviewStatus.Text = $"{asset.RelativeName}{asset.Extension}";
    }

    private async void PreviewToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AudioListEntry { Asset: { } asset } entry })
            return;

        AudioList.SelectedItem = entry;
        if (!ReferenceEquals(_previewEntry, entry))
        {
            await StartPreview(asset, entry);
        }
        else if (_sound == null)
        {
            StopCurrentPreview();
            PreviewStatus.Text = L.F($"{asset.FileName} · aperçu arrêté");
        }
        else if (entry.IsPlaying)
        {
            _sound.Pause();
            entry.IsPlaying = false;
            _endTimer.Stop();
            PreviewStatus.Text = L.F($"En pause : {asset.FileName}");
        }
        else
        {
            PlayCurrentPreview(asset, entry);
        }
    }

    private async Task StartPreview(AudioAsset asset, AudioListEntry entry)
    {
        StopCurrentPreview();
        _previewEntry = entry;
        using var cancellation = new CancellationTokenSource();
        _previewCancellation = cancellation;
        var token = cancellation.Token;
        PreviewStatus.Text = L.F($"Chargement de {asset.FileName}…");
        try
        {
            var create = await Task.Run(() => PreviewSound.Load(asset.FullPath, token), token);
            if (token.IsCancellationRequested) return;
            _previewCancellation = null;
            _sound = create();
            ApplySettings();
            PlayCurrentPreview(asset, entry);
        }
        catch (OperationCanceledException) { /* Un autre son a été choisi entre-temps. */ }
        catch (Exception ex) when (PreviewSound.IsExpected(ex))
        {
            if (token.IsCancellationRequested) return;
            StopCurrentPreview();
            PreviewStatus.Text = L.F($"Aperçu impossible : {ex.Message}");
        }
    }

    private void PlayCurrentPreview(AudioAsset asset, AudioListEntry entry)
    {
        _sound!.Play();
        entry.IsPlaying = true;
        _endTimer.Start();
        PreviewStatus.Text = L.F($"Lecture : {asset.FileName}");
    }

    private void StopCurrentPreview()
    {
        _endTimer.Stop();
        _previewCancellation?.Cancel();
        _previewCancellation = null;
        if (_previewEntry != null) _previewEntry.IsPlaying = false;
        _previewEntry = null;
        _sound?.Dispose();
        _sound = null;
    }

    private void AudioList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AudioList.SelectedItem is not AudioListEntry entry)
            return;

        if (entry.Asset is not null && SelectAudioButton.Visibility != Visibility.Visible)
            return;
        if (entry.Asset is not null)
            SelectButton_Click(sender, e);
        else
        {
            StopCurrentPreview();
            PreviewStatus.Text = L.T("Sélectionnez un fichier à écouter.");
            ShowFolder(entry.RelativeFolder);
        }
    }

    private void SelectButton_Click(object sender, RoutedEventArgs e)
    {
        if (AudioList.SelectedItem is not AudioListEntry { Asset: { } asset })
        {
            ModernDialog.Show(this, L.T("Sélectionnez un fichier audio."), L.T("Sélection audio"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var volume = (int)VolumeSlider.Value;
        var tempo = (int)TempoSlider.Value;
        SelectedAudioName = asset.RelativeName.Replace('\\', '/');
        SelectedVolume = volume;
        SelectedTempo = tempo;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private sealed record AudioAsset(
        string RelativeName,
        string RelativeFolder,
        string FileName,
        string Extension,
        string FullPath);

    private sealed class AudioListEntry(string name, string detail, string relativeFolder, AudioAsset? asset) : INotifyPropertyChanged
    {
        private bool _isPlaying;

        public string Name { get; } = name;
        public string Detail { get; } = detail;
        public string RelativeFolder { get; } = relativeFolder;
        public AudioAsset? Asset { get; } = asset;
        public bool IsFolder => Asset is null;
        public bool IsPlaying
        {
            get => _isPlaying;
            set
            {
                if (_isPlaying == value)
                    return;
                _isPlaying = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPlaying)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
