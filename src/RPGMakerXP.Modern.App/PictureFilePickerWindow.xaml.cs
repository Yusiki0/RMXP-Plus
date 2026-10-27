using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace RPGMakerXP.Modern;

public partial class PictureFilePickerWindow : Window
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"
    };

    private readonly List<PictureChoice> _pictures = [];

    public string? SelectedPictureName { get; private set; }

    public PictureFilePickerWindow(string projectRoot, string? currentName = null)
    {
        InitializeComponent();
        LoadPictures(Path.Combine(projectRoot, "Graphics", "Pictures"));
        ImageList.ItemsSource = _pictures;
        SelectCurrentPicture(currentName);
    }

    private void LoadPictures(string picturesPath)
    {
        if (!Directory.Exists(picturesPath))
        {
            CatalogStatus.Text = "Le dossier Graphics\\Pictures du projet est introuvable.";
            return;
        }

        var inaccessibleFolders = 0;
        var unreadableFiles = 0;
        Enumerate(picturesPath);
        CatalogStatus.Text = _pictures.Count == 0
            ? "Aucune image lisible trouvée dans Graphics\\Pictures."
            : $"{_pictures.Count} image(s) dans Graphics\\Pictures et ses sous-dossiers";
        if (inaccessibleFolders > 0 || unreadableFiles > 0)
            CatalogStatus.Text += $" · {inaccessibleFolders} dossier(s) inaccessible(s), {unreadableFiles} image(s) illisible(s)";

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
                inaccessibleFolders++;
                return;
            }
            catch (IOException)
            {
                inaccessibleFolders++;
                return;
            }

            foreach (var file in files.Where(file => ImageExtensions.Contains(Path.GetExtension(file)))
                         .OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                var relativePath = Path.GetRelativePath(picturesPath, file);
                var relativeName = Path.ChangeExtension(relativePath, null) ?? relativePath;
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(file, UriKind.Absolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = 180;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    _pictures.Add(new PictureChoice(
                        relativeName.Replace('\\', '/'),
                        file,
                        bitmap,
                        $"{bitmap.PixelWidth} × {bitmap.PixelHeight}"));
                }
                catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or
                                           UriFormatException or ArgumentException)
                {
                    unreadableFiles++;
                }
            }

            foreach (var childDirectory in childDirectories.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                Enumerate(childDirectory);
        }
    }

    private void SelectCurrentPicture(string? currentName)
    {
        if (string.IsNullOrWhiteSpace(currentName))
            return;

        var cleanName = Path.ChangeExtension(currentName.Replace('/', '\\'), null)?.Replace('\\', '/');
        var current = _pictures.FirstOrDefault(picture =>
            string.Equals(picture.Name, cleanName, StringComparison.OrdinalIgnoreCase));
        if (current is null)
            return;

        ImageList.SelectedItem = current;
        ImageList.ScrollIntoView(current);
    }

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        var current = ImageList.SelectedItem as PictureChoice;
        var query = SearchInput.Text.Trim();
        var filteredPictures = _pictures
            .Where(picture => picture.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();
        ImageList.ItemsSource = filteredPictures;

        if (current is not null && filteredPictures.Contains(current))
            ImageList.SelectedItem = current;
        else if (filteredPictures.Length > 0)
            ImageList.SelectedIndex = 0;
        else
            SelectedImageText.Text = "Aucune image correspondante.";
    }

    private void ImageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ImageList.SelectedItem is PictureChoice picture)
        {
            SelectedImageText.Text = picture.Name;
            PreviewName.Text = picture.Name;
            PreviewDetails.Text = $"{picture.Dimensions} · {picture.DisplayName}";
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(picture.FilePath, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 1200;
                bitmap.EndInit();
                bitmap.Freeze();
                SelectedImagePreview.Source = bitmap;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or
                                       UriFormatException or ArgumentException)
            {
                SelectedImagePreview.Source = null;
                PreviewDetails.Text = "Impossible de charger l’aperçu de cette image.";
            }
        }
        else
        {
            SelectedImagePreview.Source = null;
            PreviewName.Text = ImageList.Items.Count == 0
                ? "Aucune image correspondante"
                : "Aucune image sélectionnée";
            PreviewDetails.Text = string.Empty;
        }
    }

    private void ImageList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ImageList.SelectedItem is PictureChoice)
            SelectButton_Click(sender, e);
    }

    private void SelectButton_Click(object sender, RoutedEventArgs e)
    {
        if (ImageList.SelectedItem is not PictureChoice picture)
        {
            ModernDialog.Show(this, "Sélectionnez une image.", "Sélection d’image",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SelectedPictureName = picture.Name;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private sealed record PictureChoice(string Name, string FilePath, BitmapSource Preview, string Dimensions)
    {
        public string DisplayName => Path.GetFileName(Name);
    }
}
