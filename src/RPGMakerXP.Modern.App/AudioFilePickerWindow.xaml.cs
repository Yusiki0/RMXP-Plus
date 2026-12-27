using System.IO;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NVorbis;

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
    private readonly DispatcherTimer _tempoPreviewTimer;
    private MediaPlayer? _mediaPlayer;
    private AudioAsset? _previewAsset;
    private AudioListEntry? _previewEntry;
    private string? _previewMediaPath;
    private CancellationTokenSource? _previewCancellation;
    private string? _temporaryWavePath;
    private string _currentFolder = string.Empty;
    private bool _isPreviewReady;
    private bool _isPreviewPlaying;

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
        _tempoPreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _tempoPreviewTimer.Tick += (_, _) =>
        {
            _tempoPreviewTimer.Stop();
            RestartPreviewWithCurrentTempo();
        };
        _section = section;
        SectionTitle.Text = $"Sélectionner un fichier {_section}";
        SectionHint.Text = $"Parcourez Audio\\{_section} et prévisualisez un fichier avant de le valider.";
        VolumeSlider.Value = ParseSetting(currentVolume, 100, 0, 100);
        TempoSlider.Value = ParseSetting(currentTempo, 100, 50, 150);
        UpdateAudioSettingLabels();
        LoadAssets(projectRoot, rtpPath);
        if (testOnly)
        {
            Title = "Test audio";
            SectionTitle.Text = $"Test audio — {_section}";
            SectionHint.Text = "Écoutez les sons du projet et du RTP ; volume et tempo s'appliquent à l'aperçu.";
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
        if (_mediaPlayer is null)
            return;

        _mediaPlayer.Volume = VolumeSlider.Value / 100d;
        if (sender == TempoSlider)
        {
            if (_isPreviewReady)
            {
                _tempoPreviewTimer.Stop();
                _tempoPreviewTimer.Start();
            }
            else
                SetPreviewTempo(_mediaPlayer);
        }
    }

    private void UpdateAudioSettingLabels()
    {
        if (VolumeValueText is not null && VolumeSlider is not null)
            VolumeValueText.Text = $"{(int)VolumeSlider.Value}%";
        if (TempoValueText is not null && TempoSlider is not null)
            TempoValueText.Text = $"{(int)TempoSlider.Value}%";
    }

    private void SetPreviewTempo(MediaPlayer mediaPlayer)
    {
        try
        {
            mediaPlayer.SpeedRatio = TempoSlider.Value / 100d;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            PreviewStatus.Text = $"Impossible d’appliquer le tempo à l’aperçu : {ex.Message}";
        }
    }

    private void LoadAssets(string projectRoot, string? rtpPath)
    {
        var inaccessibleFolders = new List<string>();
        AddAssets(Path.Combine(projectRoot, "Audio", _section));
        // Comme RMXP : les sons du RTP complètent ceux du projet, qui restent prioritaires.
        if (!string.IsNullOrWhiteSpace(rtpPath)) AddAssets(Path.Combine(rtpPath, "Audio", _section));

        CatalogStatus.Text = _assets.Count == 0
            ? $"Aucun fichier audio trouvé dans Audio\\{_section}, ni dans le projet ni dans le RTP."
            : $"{_assets.Count} fichier(s), projet et RTP";
        if (inaccessibleFolders.Count > 0)
            CatalogStatus.Text += $" · {inaccessibleFolders.Count} dossier(s) inaccessible(s)";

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
            new AudioListEntry(Path.GetFileName(folder), "DOSSIER", folder, null)));

        var folderAssets = _assets
            .Where(asset => string.Equals(asset.RelativeFolder, relativeFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(asset => asset.FileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(asset => asset.Extension, StringComparer.OrdinalIgnoreCase);
        entries.AddRange(folderAssets.Select(asset =>
            new AudioListEntry(asset.FileName, asset.Extension.TrimStart('.').ToUpperInvariant(), relativeFolder, asset)));

        AudioList.ItemsSource = entries;
        FolderCountText.Text = $"{entries.Count} élément(s)";
    }

    private void UpFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentFolder))
            return;

        StopCurrentPreview();
        PreviewStatus.Text = "Sélectionnez un fichier à écouter.";
        ShowFolder(Path.GetDirectoryName(_currentFolder) ?? string.Empty);
    }

    private void AudioList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        StopCurrentPreview();
        if (AudioList.SelectedItem is not AudioListEntry { Asset: { } asset })
        {
            PreviewStatus.Text = "Sélectionnez un fichier à écouter.";
            return;
        }

        PreviewStatus.Text = $"{asset.RelativeName}{asset.Extension}";
    }

    private async void PreviewToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AudioListEntry { Asset: { } asset } entry })
            return;

        AudioList.SelectedItem = entry;
        if (ReferenceEquals(_previewAsset, asset))
        {
            if (_previewCancellation is not null || (_mediaPlayer is not null && !_isPreviewReady))
            {
                StopCurrentPreview();
                PreviewStatus.Text = $"{asset.RelativeName}{asset.Extension} · aperçu arrêté";
                return;
            }

            if (_mediaPlayer is null)
                return;

            if (_isPreviewPlaying)
            {
                _mediaPlayer.Pause();
                _isPreviewPlaying = false;
                entry.IsPlaying = false;
                PreviewStatus.Text = $"En pause : {asset.RelativeName}{asset.Extension}";
            }
            else
            {
                _mediaPlayer.Play();
                _isPreviewPlaying = true;
                entry.IsPlaying = true;
                PreviewStatus.Text = $"Lecture : {asset.RelativeName}{asset.Extension}";
            }
            return;
        }

        await StartPreview(asset, entry);
    }

    private async Task StartPreview(AudioAsset asset, AudioListEntry entry)
    {
        StopCurrentPreview();
        _previewAsset = asset;
        _previewEntry = entry;
        var cancellation = new CancellationTokenSource();
        _previewCancellation = cancellation;
        var previewToken = cancellation.Token;
        var mediaPath = asset.FullPath;
        string? temporaryWavePath = null;
        if (string.Equals(asset.Extension, ".ogg", StringComparison.OrdinalIgnoreCase))
        {
            temporaryWavePath = Path.Combine(Path.GetTempPath(), $"rpgmaker-preview-{Guid.NewGuid():N}.wav");
            PreviewStatus.Text = $"Décodage OGG : {asset.FileName}…";
            try
            {
                var outputPath = temporaryWavePath;
                await Task.Run(() => DecodeOggToWave(asset.FullPath, outputPath, previewToken), previewToken);
                previewToken.ThrowIfCancellationRequested();
                mediaPath = outputPath;
                _temporaryWavePath = outputPath;
            }
            catch (OperationCanceledException)
            {
                DeleteTemporaryWave(temporaryWavePath);
                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                                       OverflowException or NotSupportedException or InvalidOperationException)
            {
                DeleteTemporaryWave(temporaryWavePath);
                if (ReferenceEquals(_previewCancellation, cancellation))
                {
                    StopCurrentPreview();
                    PreviewStatus.Text = $"Impossible de décoder l’OGG : {ex.Message}";
                }
                return;
            }
            finally
            {
                if (ReferenceEquals(_previewCancellation, cancellation))
                    _previewCancellation = null;
                cancellation.Dispose();
            }
        }

        if (ReferenceEquals(_previewCancellation, cancellation))
        {
            _previewCancellation = null;
            cancellation.Dispose();
        }

        if (previewToken.IsCancellationRequested)
        {
            DeleteTemporaryWave(temporaryWavePath);
            return;
        }

        PreviewStatus.Text = $"Chargement de {asset.FileName}…";
        _previewMediaPath = mediaPath;
        OpenPreviewMedia(asset, entry, mediaPath, TimeSpan.Zero, resumePlayback: true);
    }

    private void OpenPreviewMedia(
        AudioAsset asset,
        AudioListEntry entry,
        string mediaPath,
        TimeSpan startPosition,
        bool resumePlayback)
    {
        var mediaPlayer = new MediaPlayer();
        _mediaPlayer = mediaPlayer;
        _isPreviewReady = false;
        mediaPlayer.Volume = VolumeSlider.Value / 100d;
        SetPreviewTempo(mediaPlayer);
        mediaPlayer.MediaOpened += (_, _) =>
        {
            if (!ReferenceEquals(_mediaPlayer, mediaPlayer))
                return;

            SetPreviewTempo(mediaPlayer);
            if (startPosition > TimeSpan.Zero)
            {
                try
                {
                    var position = mediaPlayer.NaturalDuration.HasTimeSpan
                        ? TimeSpan.FromTicks(Math.Min(startPosition.Ticks, mediaPlayer.NaturalDuration.TimeSpan.Ticks))
                        : startPosition;
                    mediaPlayer.Position = position;
                }
                catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
                {
                    PreviewStatus.Text = $"Reprise du tempo sans repositionnement : {ex.Message}";
                }
            }

            _isPreviewReady = true;
            _isPreviewPlaying = resumePlayback;
            entry.IsPlaying = resumePlayback;
            if (resumePlayback)
            {
                mediaPlayer.Play();
                PreviewStatus.Text = $"Lecture : {asset.RelativeName}{asset.Extension}";
            }
            else
            {
                PreviewStatus.Text = $"En pause : {asset.RelativeName}{asset.Extension}";
            }
        };
        mediaPlayer.MediaFailed += (_, e) =>
        {
            if (!ReferenceEquals(_mediaPlayer, mediaPlayer))
                return;

            PreviewStatus.Text = $"Aperçu impossible : {e.ErrorException?.Message ?? "format audio non pris en charge"}";
            StopCurrentPreview();
        };
        mediaPlayer.MediaEnded += (_, _) =>
        {
            if (!ReferenceEquals(_mediaPlayer, mediaPlayer))
                return;

            PreviewStatus.Text = $"{asset.RelativeName}{asset.Extension} · aperçu terminé";
            StopCurrentPreview();
        };
        mediaPlayer.Open(new Uri(mediaPath));
    }

    private void RestartPreviewWithCurrentTempo()
    {
        if (_mediaPlayer is null || _previewMediaPath is null ||
            _previewAsset is null || _previewEntry is null)
            return;

        var oldPlayer = _mediaPlayer;
        var position = oldPlayer.Position;
        var resumePlayback = _isPreviewPlaying;
        var asset = _previewAsset;
        var entry = _previewEntry;
        var mediaPath = _previewMediaPath;
        _isPreviewReady = false;
        oldPlayer.Close();
        PreviewStatus.Text = $"Application du tempo : {(int)TempoSlider.Value}%…";
        OpenPreviewMedia(asset, entry, mediaPath, position, resumePlayback);
    }

    internal static void DecodeOggToWave(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        using var reader = new VorbisReader(sourcePath);
        var sourceChannels = reader.Channels;
        if (sourceChannels is < 1 or > 8 || reader.SampleRate <= 0 || reader.SampleRate > 192000)
            throw new InvalidDataException("Le nombre de canaux (maximum 8) ou la fréquence d’échantillonnage n’est pas pris en charge.");

        var channels = checked((ushort)Math.Min(sourceChannels, 2));
        var sampleRate = checked((uint)reader.SampleRate);
        var bytesPerSample = (ushort)2;
        var blockAlign = checked((ushort)(channels * bytesPerSample));
        var byteRate = checked(sampleRate * blockAlign);
        var sampleBuffer = new float[8192 - (8192 % sourceChannels)];
        var pcmBuffer = new short[(sampleBuffer.Length / sourceChannels) * channels];

        using var output = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(0u);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16u);
        writer.Write((ushort)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write((ushort)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(0u);

        uint dataSize = 0;
        long totalSamples = 0;
        int samplesRead;
        while ((samplesRead = reader.ReadSamples(sampleBuffer, 0, sampleBuffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (samplesRead % sourceChannels != 0)
                throw new InvalidDataException("Le flux OGG contient un échantillonnage incomplet.");

            var frameCount = samplesRead / sourceChannels;
            for (var frame = 0; frame < frameCount; frame++)
            {
                var sourceIndex = frame * sourceChannels;
                if (sourceChannels == 1)
                {
                    pcmBuffer[frame] = ToPcm16(sampleBuffer[sourceIndex]);
                }
                else if (sourceChannels == 2)
                {
                    pcmBuffer[frame * 2] = ToPcm16(sampleBuffer[sourceIndex]);
                    pcmBuffer[(frame * 2) + 1] = ToPcm16(sampleBuffer[sourceIndex + 1]);
                }
                else
                {
                    var (left, right) = DownmixToStereo(sampleBuffer, sourceIndex, sourceChannels);
                    pcmBuffer[frame * 2] = ToPcm16(left);
                    pcmBuffer[(frame * 2) + 1] = ToPcm16(right);
                }
            }

            var convertedSamples = checked(frameCount * channels);
            var chunkSize = checked((uint)(convertedSamples * bytesPerSample));
            if (dataSize > uint.MaxValue - chunkSize - 36)
                throw new InvalidDataException("Le fichier audio est trop volumineux pour être prévisualisé.");
            writer.Write(MemoryMarshal.AsBytes(pcmBuffer.AsSpan(0, convertedSamples)));
            dataSize += chunkSize;
            totalSamples += samplesRead;
        }

        if (totalSamples == 0)
            throw new InvalidDataException("Le fichier OGG ne contient aucun échantillon audio.");

        writer.Seek(4, SeekOrigin.Begin);
        writer.Write(dataSize + 36);
        writer.Seek(40, SeekOrigin.Begin);
        writer.Write(dataSize);
    }

    private static (float Left, float Right) DownmixToStereo(float[] samples, int offset, int channels)
    {
        const float surroundGain = 0.70710678f;
        var left = samples[offset];
        var right = samples[offset + (channels is 3 or >= 5 ? 2 : 1)];
        var leftWeight = 1f;
        var rightWeight = 1f;

        if (channels is 3 or 5 or 6 or 7 or 8)
        {
            left += samples[offset + 1] * surroundGain;
            right += samples[offset + 1] * surroundGain;
            leftWeight += surroundGain;
            rightWeight += surroundGain;
        }

        switch (channels)
        {
            case 3:
                break;
            case 4:
                left += samples[offset + 2] * surroundGain;
                right += samples[offset + 3] * surroundGain;
                leftWeight += surroundGain;
                rightWeight += surroundGain;
                break;
            case 5:
            case 6:
                left += samples[offset + 3] * surroundGain;
                right += samples[offset + 4] * surroundGain;
                leftWeight += surroundGain;
                rightWeight += surroundGain;
                break;
            case 7:
                left += samples[offset + 3] * surroundGain;
                right += samples[offset + 4] * surroundGain;
                left += samples[offset + 5] * (surroundGain * 0.5f);
                right += samples[offset + 5] * (surroundGain * 0.5f);
                leftWeight += surroundGain * 1.5f;
                rightWeight += surroundGain * 1.5f;
                break;
            case 8:
                left += samples[offset + 3] * surroundGain;
                right += samples[offset + 4] * surroundGain;
                left += samples[offset + 5] * surroundGain;
                right += samples[offset + 6] * surroundGain;
                leftWeight += surroundGain * 2f;
                rightWeight += surroundGain * 2f;
                break;
        }

        return (left / leftWeight, right / rightWeight);
    }

    private static short ToPcm16(float sample)
    {
        if (!float.IsFinite(sample))
            return 0;
        if (sample <= -1f)
            return short.MinValue;
        if (sample >= 1f)
            return short.MaxValue;

        return (short)MathF.Round(sample * (sample < 0f ? 32768f : 32767f));
    }

    private void StopCurrentPreview()
    {
        _tempoPreviewTimer.Stop();
        _isPreviewReady = false;
        _isPreviewPlaying = false;
        _previewMediaPath = null;
        if (_previewEntry is not null)
            _previewEntry.IsPlaying = false;
        _previewEntry = null;
        _previewAsset = null;
        _previewCancellation?.Cancel();
        _previewCancellation = null;
        var mediaPlayer = _mediaPlayer;
        _mediaPlayer = null;
        mediaPlayer?.Stop();
        mediaPlayer?.Close();
        DeleteTemporaryWave(_temporaryWavePath);
        _temporaryWavePath = null;
    }

    private void DeleteTemporaryWave(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        try
        {
            File.Delete(path);
        }
        catch (IOException ex)
        {
            PreviewStatus.Text = $"Aperçu arrêté, fichier temporaire conservé : {ex.Message}";
        }
        catch (UnauthorizedAccessException ex)
        {
            PreviewStatus.Text = $"Aperçu arrêté, nettoyage impossible : {ex.Message}";
        }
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
            PreviewStatus.Text = "Sélectionnez un fichier à écouter.";
            ShowFolder(entry.RelativeFolder);
        }
    }

    private void SelectButton_Click(object sender, RoutedEventArgs e)
    {
        if (AudioList.SelectedItem is not AudioListEntry { Asset: { } asset })
        {
            ModernDialog.Show(this, "Sélectionnez un fichier audio.", "Sélection audio",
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
