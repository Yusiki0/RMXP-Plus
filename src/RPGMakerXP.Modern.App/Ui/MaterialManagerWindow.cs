using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Gestionnaire de ressources : parcourir, importer (avec couleurs transparentes), exporter et supprimer.</summary>
public sealed class MaterialManagerWindow : EditorWindow
{
    private static readonly string[] Graphics = ["Animations", "Autotiles", "Battlebacks", "Battlers", "Characters", "Fogs", "Gameovers", "Icons", "Panoramas", "Pictures", "Tilesets", "Titles", "Transitions", "Windowskins"];
    private static readonly string[] Sounds = ["BGM", "BGS", "ME", "SE"];
    private readonly string _root;
    private readonly string? _rtpPath;
    private readonly ListBox _folders = new(), _files = new() { SelectionMode = SelectionMode.Extended };
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    private readonly TextBlock _details = Form.Muted("");
    private readonly Button _delete, _export, _play;
    private AssetResolver _resolver;

    public bool Changed { get; private set; }

    private sealed record Entry(string Name, string Path, bool IsProject);

    public MaterialManagerWindow(string root, string? rtpPath) : base("Gestionnaire de ressources", "● fichier du projet   ○ fichier du RTP. Une ressource du projet remplace celle du RTP qui porte le même nom.", 1080, 720, accept: "Fermer", showCancel: false)
    {
        (_root, _rtpPath) = (root, rtpPath);
        _resolver = new AssetResolver(root, rtpPath);
        foreach (var folder in Graphics) _folders.Items.Add(new ListBoxItem { Content = $"Graphics / {AssetPickerWindow.FolderLabel(folder)}", Tag = ("Graphics", folder), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0) });
        foreach (var folder in Sounds) _folders.Items.Add(new ListBoxItem { Content = $"Audio / {folder}", Tag = ("Audio", folder), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0) });
        VirtualizingPanel.SetIsVirtualizing(_files, true);
        RenderOptions.SetBitmapScalingMode(_preview, BitmapScalingMode.HighQuality);

        var import = Form.Button("Importer…", Import);
        _export = Form.Button("Exporter…", Export);
        _delete = Form.Button("Supprimer", Delete, "Les fichiers supprimés vont dans la corbeille");
        _play = Form.Button("▶ Écouter", Listen);
        var tools = Form.Line(import, _export, _delete, _play);
        tools.Margin = new Thickness(0, 10, 0, 0);
        var frame = new Border { Background = Form.Checkerboard, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Child = _preview };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var right = new DockPanel();
        DockPanel.SetDock(tools, Dock.Bottom);
        DockPanel.SetDock(_details, Dock.Bottom);
        _details.Margin = new Thickness(0, 8, 0, 0);
        right.Children.Add(tools);
        right.Children.Add(_details);
        right.Children.Add(frame);
        Body = Form.Columns([240, 300, 1], _folders, _files, right);
        _folders.SelectionChanged += (_, _) => FillFiles();
        _files.SelectionChanged += (_, _) => ShowSelection();
        _folders.SelectedIndex = 4;
    }

    private (string Category, string Folder) Current => ((string, string))((ListBoxItem)_folders.SelectedItem).Tag;
    private Entry[] Selection => _files.SelectedItems.OfType<ListBoxItem>().Select(i => (Entry)i.Tag).ToArray();

    private void FillFiles(string? select = null)
    {
        var (category, folder) = Current;
        _files.Items.Clear();
        foreach (var (name, path, isProject) in _resolver.EnumerateAll(category, folder, category == "Audio"))
            _files.Items.Add(new ListBoxItem { Tag = new Entry(name, path, isProject), Content = new TextBlock { Text = $"{(isProject ? "●" : "○")}  {name}", TextTrimming = TextTrimming.CharacterEllipsis }, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0) });
        _files.SelectedItem = _files.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((Entry)i.Tag).Name == select) ?? _files.Items.OfType<ListBoxItem>().FirstOrDefault();
        ShowSelection();
    }

    private void ShowSelection()
    {
        var selection = Selection;
        var audio = Current.Category == "Audio";
        _play.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        _play.IsEnabled = selection.Length == 1;
        _export.IsEnabled = selection.Length > 0;
        _delete.IsEnabled = selection.Any(e => e.IsProject);
        _preview.Source = !audio && selection.Length == 1 ? ImageStore.TryLoad(selection[0].Path) : null;
        _details.Text = selection.Length switch
        {
            0 => "Ce dossier est vide.",
            1 => $"{Path.GetFileName(selection[0].Path)} — {new FileInfo(selection[0].Path).Length / 1024.0:N0} Ko{(_preview.Source is BitmapSource b ? $" — {b.PixelWidth} × {b.PixelHeight}" : "")}",
            var n => $"{n} fichiers"
        };
    }

    private void Listen() { if (Selection is [var entry]) SoundPlayer.Play(entry.Path, 100); }

    private void Reload(string? select)
    {
        Changed = true;
        _resolver = new AssetResolver(_root, _rtpPath);
        FillFiles(select);
    }

    private void Import()
    {
        var (category, folder) = Current;
        var dialog = new OpenFileDialog { Title = $"Importer dans {category}\\{folder}", Multiselect = true, Filter = category == "Audio" ? "Sons (*.ogg;*.mp3;*.wav;*.mid;*.wma)|*.ogg;*.mp3;*.wav;*.mid;*.midi;*.wma" : "Images (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) != true) return;
        var directory = Path.Combine(_root, category, folder);
        string? last = null;
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var file in dialog.FileNames)
            {
                var target = Path.Combine(directory, Path.GetFileName(file));
                BitmapSource? converted = null;
                if (category == "Graphics")
                {
                    var window = new ImportImageWindow(file);
                    if (!window.ShowFor(this)) continue;
                    converted = window.Result;
                    if (converted != null) target = Path.ChangeExtension(target, ".png");
                }
                if (Path.GetFullPath(target).Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase) && converted == null) continue;
                if (File.Exists(target) && ModernDialog.Show(this, $"« {Path.GetFileName(target)} » existe déjà dans le projet. Le remplacer ?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) continue;
                if (converted == null) File.Copy(file, target, true);
                else
                {
                    var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(converted) } };
                    using var stream = File.Create(target);
                    encoder.Save(stream);
                }
                last = Path.GetFileNameWithoutExtension(target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            ModernDialog.Show(this, $"L'importation a échoué :\n{ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        if (last != null) Reload(last);
    }

    private void Export()
    {
        var dialog = new OpenFolderDialog { Title = "Dossier de destination" };
        if (Selection.Length == 0 || dialog.ShowDialog(this) != true) return;
        try
        {
            var skipped = 0;
            foreach (var entry in Selection)
            {
                var target = Path.Combine(dialog.FolderName, Path.GetFileName(entry.Path));
                if (File.Exists(target)) { skipped++; continue; }
                File.Copy(entry.Path, target);
            }
            _details.Text = $"{Selection.Length - skipped} fichier(s) exporté(s){(skipped > 0 ? $", {skipped} déjà présent(s) et laissé(s) intact(s)" : "")}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ModernDialog.Show(this, $"L'exportation a échoué :\n{ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Delete()
    {
        var files = Selection.Where(e => e.IsProject).ToArray();
        if (files.Length == 0) return;
        var what = files.Length == 1 ? $"« {files[0].Name} »" : $"{files.Length} fichiers";
        if (ModernDialog.Show(this, $"Retirer {what} du projet ? Les cartes et la base qui l'utilisent ne le trouveront plus.\n\nLe fichier part dans la corbeille de Windows.", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        foreach (var file in files)
            if (!RecycleBin.Send(file.Path)) { ModernDialog.Show(this, $"« {file.Name} » n'a pas pu être placé dans la corbeille ; il est conservé.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); break; }
        Reload(null);
    }

    protected override bool Accept() => true;
}

internal static class RecycleBin
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct Operation
    {
        public IntPtr Window; public uint Function; public string From; public string? To; public ushort Flags;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public bool Aborted;
        public IntPtr Mappings; public string? Title;
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHFileOperation(ref Operation operation);

    /// <summary>Suppression annulable depuis la corbeille.</summary>
    public static bool Send(string path)
    {
        // FO_DELETE ; FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
        var operation = new Operation { Function = 3, From = Path.GetFullPath(path) + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 };
        return SHFileOperation(ref operation) == 0 && !operation.Aborted;
    }
}

/// <summary>Importation d'une image : clic gauche pour la couleur transparente, clic droit pour la couleur semi-transparente.</summary>
public sealed class ImportImageWindow : EditorWindow
{
    private readonly int[] _pixels;
    private readonly int _width, _height;
    private int? _transparent, _translucent;
    private readonly Image _image = new() { Stretch = Stretch.None };
    private readonly TextBlock _status = Form.Muted("");

    /// <summary>Image convertie, ou null si le fichier d'origine convient tel quel.</summary>
    public BitmapSource? Result { get; private set; }

    public ImportImageWindow(string path) : base("Importer une image", $"{Path.GetFileName(path)} — clic gauche : couleur transparente · clic droit : couleur semi-transparente · aucun clic : importer telle quelle.", 760, 620, accept: "Importer")
    {
        var source = ImageStore.TryLoad(path) ?? throw new NotSupportedException($"« {Path.GetFileName(path)} » n'est pas une image lisible.");
        (_width, _height) = (source.PixelWidth, source.PixelHeight);
        _pixels = new int[_width * _height];
        source.CopyPixels(_pixels, _width * 4, 0);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        _image.HorizontalAlignment = HorizontalAlignment.Left;
        _image.VerticalAlignment = VerticalAlignment.Top;
        _image.MouseLeftButtonDown += (_, e) => { _transparent = At(e.GetPosition(_image)); Refresh(); };
        _image.MouseRightButtonDown += (_, e) => { _translucent = At(e.GetPosition(_image)); Refresh(); };
        var scroll = new ScrollViewer { Content = _image, Background = Form.Checkerboard, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var reset = Form.Button("Réinitialiser", () => { _transparent = _translucent = null; Refresh(); });
        DockPanel.SetDock(reset, Dock.Right);
        bar.Children.Add(reset);
        bar.Children.Add(_status);
        var panel = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        panel.Children.Add(bar);
        panel.Children.Add(scroll);
        Body = panel;
        Refresh();
    }

    private int At(Point p) => _pixels[Math.Clamp((int)p.Y, 0, _height - 1) * _width + Math.Clamp((int)p.X, 0, _width - 1)];

    private void Refresh()
    {
        var output = (int[])_pixels.Clone();
        for (var i = 0; i < output.Length; i++)
            if (output[i] == _transparent) output[i] = 0;
            else if (output[i] == _translucent) output[i] = output[i] & 0xFFFFFF | 0x80 << 24;
        var bitmap = BitmapSource.Create(_width, _height, 96, 96, PixelFormats.Bgra32, null, output, _width * 4);
        bitmap.Freeze();
        _image.Source = bitmap;
        Result = _transparent == null && _translucent == null ? null : bitmap;
        _status.Text = $"{_width} × {_height} · transparente : {Name(_transparent)} · semi-transparente : {Name(_translucent)}";
        static string Name(int? color) => color is { } c ? $"#{c & 0xFFFFFF:X6}" : "aucune";
    }
    protected override bool Accept() => true;
}
