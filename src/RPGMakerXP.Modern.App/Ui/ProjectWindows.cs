using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Création d'un projet à partir des données par défaut de l'installation de RPG Maker XP.</summary>
public sealed class NewProjectWindow : EditorWindow
{
    private readonly TextBox _folder = new() { MinHeight = 30 }, _title = new() { MinHeight = 30 }, _location = new() { MinHeight = 30 };
    public string? CreatedPath { get; private set; }

    public NewProjectWindow() : base(L.T("Nouveau projet"), L.T("Le projet reçoit la base de données et les scripts fournis avec RPG Maker XP."), 620, 400, accept: L.T("Créer"))
    {
        var parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "RPGXP");
        var number = 1;
        while (Directory.Exists(Path.Combine(parent, $"Project{number}"))) number++;
        _folder.Text = _title.Text = $"Project{number}";
        _location.Text = parent;
        var linked = true;
        _title.TextChanged += (_, _) => { if (_title.IsKeyboardFocused) linked = false; };
        _folder.TextChanged += (_, _) => { if (linked) _title.Text = _folder.Text; };
        var browse = Form.Button(L.T("Parcourir…"), () => { var dialog = new OpenFolderDialog { Title = L.T("Emplacement du projet") }; if (dialog.ShowDialog(this) == true) _location.Text = dialog.FolderName; });
        Body = Form.Stack(Form.Field(L.T("Nom du dossier"), _folder), Form.Field(L.T("Titre du jeu"), _title), Form.Field(L.T("Emplacement"), Form.Columns([1, 0], _location, browse)));
        Loaded += (_, _) => { _folder.Focus(); _folder.SelectAll(); };
    }

    private static string? FindTemplate()
    {
        var rtp = AssetResolver.FindRtpPath("");
        return new[] { rtp == null ? null : Path.GetDirectoryName(rtp.TrimEnd('\\', '/')), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "RPG Maker XP"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RPG Maker XP") }
            .Where(p => p != null).Select(p => Path.Combine(p!, "System")).FirstOrDefault(p => File.Exists(Path.Combine(p, "Data", "Scripts.rxdata")));
    }

    protected override bool Accept()
    {
        var name = _folder.Text.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException(L.T("Le nom du dossier est vide ou contient un caractère interdit."));
        if (!Path.IsPathFullyQualified(_location.Text)) throw new ArgumentException(L.T("Indiquez un emplacement complet, par exemple C:\\Jeux."));
        var target = Path.Combine(_location.Text, name);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new ArgumentException(L.F($"Le dossier « {target} » existe déjà et n'est pas vide."));
        var template = FindTemplate();
        if (template == null)
        {
            var dialog = new OpenFolderDialog { Title = L.T("Installation introuvable : choisissez le dossier « RPG Maker XP »") };
            if (dialog.ShowDialog(this) != true) return false;
            template = Path.Combine(dialog.FolderName, "System");
            if (!File.Exists(Path.Combine(template, "Data", "Scripts.rxdata"))) throw new ArgumentException(L.T("Ce dossier ne contient pas System\\Data\\Scripts.rxdata."));
        }
        ProjectFactory.Create(target, _title.Text.Trim(), template);
        CreatedPath = target;
        return true;
    }
}

/// <summary>Choix direct d'une des 48 formes d'un autotile (double-clic dans la palette).</summary>
public sealed class AutotileWindow : EditorWindow
{
    public int SelectedTile { get; private set; }
    public AutotileWindow(TilesetData tileset, AssetResolver resolver, int family) : base(L.T("Formes de l'autotile"), L.T("La forme choisie se pose telle quelle, sans raccord automatique."), 480, 470)
    {
        SelectedTile = family;
        var atlas = Rendering.TileAtlas.For(tileset, resolver);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 8 };
        for (var i = 0; i < 48; i++)
        {
            var id = family + i;
            var pixels = new int[32 * 32];
            atlas.Blend(Rendering.TileAtlas.IndexOf(id), 0, pixels, 32, 0);
            var image = System.Windows.Media.Imaging.BitmapSource.Create(32, 32, 96, 96, PixelFormats.Pbgra32, null, pixels, 128);
            var button = new RadioButton { Content = new Image { Source = image, Width = 32, Height = 32 }, IsChecked = i == 0, GroupName = "AutotileShape", Padding = new Thickness(5) };
            button.SetResourceReference(StyleProperty, "ToolToggleStyle");
            button.Checked += (_, _) => SelectedTile = id;
            button.MouseDoubleClick += (_, _) => { SelectedTile = id; Finish(true); };
            grid.Children.Add(button);
        }
        Body = grid;
    }
    protected override bool Accept() => true;
}
