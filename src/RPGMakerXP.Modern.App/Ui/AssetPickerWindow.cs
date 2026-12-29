using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Liste filtrable des images d'un dossier (projet, puis RTP) avec repère d'origine.</summary>
public sealed class AssetList : DockPanel
{
    private readonly record struct Item(string Name, string? Path, bool IsProject);
    private readonly List<Item> _all = [];
    private readonly ListBox _list = new();
    private readonly TextBox _search = new() { MinHeight = 30 };
    public event Action? SelectionChanged;
    public event Action? Confirmed;

    public string SelectedName => (_list.SelectedItem as ListBoxItem)?.Tag is Item item ? item.Name : "";
    public string? SelectedPath => (_list.SelectedItem as ListBoxItem)?.Tag is Item item ? item.Path : null;

    public AssetList(EditorContext context, string folder, string current, params string[] extraEntries)
    {
        _all.Add(new Item("", null, true));
        _all.AddRange(context.Resolver.EnumerateAll("Graphics", folder).Select(a => new Item(a.Name, a.Path, a.IsProject)));
        if (current.Length > 0 && !_all.Any(a => a.Name.Equals(current, StringComparison.OrdinalIgnoreCase)))
            _all.Insert(1, new Item(current, context.Resolver.ResolveAsset("Graphics", folder, current), true));
        var search = Form.Search(_search);
        SetDock(search, Dock.Top);
        Children.Add(search);
        var legend = Form.Muted(L.T("● projet   ○ RTP"), new Thickness(2, 6, 0, 0));
        SetDock(legend, Dock.Bottom);
        Children.Add(legend);
        VirtualizingPanel.SetIsVirtualizing(_list, true);
        Children.Add(_list);
        Fill(current);
        _search.TextChanged += (_, _) => Fill(SelectedName);
        _list.SelectionChanged += (_, _) => SelectionChanged?.Invoke();
        _list.MouseDoubleClick += (_, e) => { if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) != null) Confirmed?.Invoke(); };
        Loaded += (_, _) => { _list.ScrollIntoView(_list.SelectedItem); _search.Focus(); };
    }

    public void Clear() => _list.SelectedIndex = -1;

    private void Fill(string select)
    {
        var query = _search.Text.Trim();
        _list.Items.Clear();
        foreach (var item in _all.Where(a => query.Length == 0 || a.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
        {
            var dot = Form.Muted(item.Name.Length == 0 ? "" : item.IsProject ? "●" : "○", new Thickness(0, 0, 8, 0));
            dot.Width = 10;
            _list.Items.Add(new ListBoxItem { Tag = item, Content = Form.Line(dot, new TextBlock { Text = item.Name.Length == 0 ? L.T("(aucune)") : item.Name }), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0) });
        }
        _list.SelectedItem = _list.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((Item)i.Tag).Name.Equals(select, StringComparison.OrdinalIgnoreCase)) ?? _list.Items.OfType<ListBoxItem>().FirstOrDefault();
    }
}

/// <summary>Choix d'une image du projet ou du RTP, avec aperçu et teinte facultative.</summary>
public sealed class AssetPickerWindow : EditorWindow
{
    private readonly AssetList _assets;
    private readonly Image _preview = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _details = Form.Muted("");
    private readonly Slider? _hue;

    public string SelectedName => _assets.SelectedName;
    public int SelectedHue => _hue == null ? 0 : (int)_hue.Value;

    public static string FolderLabel(string folder) => folder switch
    {
        "Animations" => L.T("Animations"), "Autotiles" => L.T("Autotiles"), "Battlebacks" => L.T("Fonds de combat"), "Battlers" => L.T("Combattants"), "Characters" => L.T("Personnages"),
        "Fogs" => L.T("Brouillards"), "Gameovers" => L.T("Écrans Game Over"), "Icons" => L.T("Icônes"), "Panoramas" => L.T("Panoramas"), "Pictures" => L.T("Images"), "Tilesets" => L.T("Tilesets"),
        "Titles" => L.T("Écrans titre"), "Transitions" => L.T("Transitions"), "Windowskins" => L.T("Habillages de fenêtre"), _ => folder
    };

    public AssetPickerWindow(EditorContext context, string folder, string current, int? hue = null)
        : base(FolderLabel(folder), L.F($"Graphics\\{folder} — les ressources du projet passent avant celles du RTP."), 860, 620)
    {
        _assets = new AssetList(context, folder, current);
        RenderOptions.SetBitmapScalingMode(_preview, BitmapScalingMode.NearestNeighbor);
        var frame = new Border { Background = Form.Checkerboard, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new ScrollViewer { Content = _preview, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var right = new DockPanel();
        var info = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        info.Children.Add(_details);
        if (hue is { } initial)
        {
            _hue = new Slider { Maximum = 360, Value = initial, LargeChange = 30, SmallChange = 5 };
            var value = Form.Muted($"{initial}°");
            _hue.ValueChanged += (_, _) => { value.Text = $"{SelectedHue}°"; Refresh(); };
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            value.Width = 40; value.TextAlignment = TextAlignment.Right; value.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(value, Dock.Right);
            var label = new TextBlock { Text = L.T("Teinte"), Width = 60, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(value);
            row.Children.Add(label);
            row.Children.Add(_hue);
            info.Children.Add(row);
        }
        DockPanel.SetDock(info, Dock.Bottom);
        right.Children.Add(info);
        right.Children.Add(frame);
        Body = Form.Columns([280, 1], _assets, right);
        _assets.SelectionChanged += Refresh;
        _assets.Confirmed += () => { if (ApplyNow()) Finish(true); };
        Refresh();
    }

    private void Refresh()
    {
        var image = ImageStore.TryLoad(_assets.SelectedPath, SelectedHue);
        _preview.Source = image;
        _details.Text = _assets.SelectedName.Length == 0 ? L.T("Aucune image") : image == null ? L.F($"{_assets.SelectedName} — fichier introuvable ou illisible") : $"{_assets.SelectedName} — {image.PixelWidth} × {image.PixelHeight}";
    }

    protected override bool Accept() => true;
}

/// <summary>Apparence d'un événement ou d'un personnage : charset (direction, motif) ou tuile du tileset, opacité, fusion et teinte.</summary>
public sealed class GraphicPickerWindow : EditorWindow
{
    private static readonly int[] Directions = [2, 4, 6, 8];
    private readonly AssetList _assets;
    private readonly CheckBox _useTile;
    private readonly Slider _hue = new() { Maximum = 360, LargeChange = 30 };
    private readonly System.Windows.Controls.Primitives.UniformGrid _frames = new() { Columns = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly ContentControl _host = new() { Focusable = false };
    private readonly ScrollViewer? _tileScroll;
    private int _direction, _pattern, _tileId;

    public string CharacterName => _useTile.IsChecked == true ? "" : _assets.SelectedName;
    public int TileId => _useTile.IsChecked == true ? _tileId : 0;
    public int Hue => (int)_hue.Value;
    public int Direction => _direction;
    public int Pattern => _pattern;
    public new int Opacity { get; private set; }
    public int BlendType { get; private set; }

    public GraphicPickerWindow(EditorContext context, string name, int hue, int direction, int pattern, int opacity = 255, int blend = 0, int tileId = 0, bool allowTile = true, bool allowOpacity = true)
        : base(L.T("Apparence"), L.T("Cliquez sur une pose pour choisir la direction et le motif de départ."), 940, 640)
    {
        (_direction, _pattern, _tileId, Opacity, BlendType) = (direction == 0 ? 2 : direction, pattern, tileId, opacity, blend);
        _hue.Value = hue;
        _assets = new AssetList(context, "Characters", name);
        _useTile = new CheckBox { Content = L.T("Tuile du tileset"), IsChecked = tileId >= 384, IsEnabled = allowTile && context.Tileset != null, Margin = new Thickness(0, 0, 0, 8) };
        if (allowTile && context.Tileset != null)
        {
            var tiles = new TilesetView(32, showAutotiles: false) { MultiSelect = false };
            tiles.SetTileset(context.Tileset, context.Resolver);
            if (tileId >= 384) tiles.SelectTile(tileId); else _tileId = 384;
            tiles.SelectionChanged += p => _tileId = p.At(0, 0);
            _tileScroll = new ScrollViewer { Content = tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        _useTile.Click += (_, _) => Refresh();

        var opacityBox = new NumberBox(opacity, 0, 255, 90);
        opacityBox.ValueChanged += v => { Opacity = v; Refresh(); };
        var blendCombo = new ComboBox { ItemsSource = CommandSummary.BlendTypes, SelectedIndex = Math.Clamp(blend, 0, 2), MinHeight = 28 };
        blendCombo.SelectionChanged += (_, _) => BlendType = blendCombo.SelectedIndex;
        var hueText = Form.Muted($"{hue}°");
        _hue.ValueChanged += (_, _) => { hueText.Text = $"{Hue}°"; Refresh(); };
        var options = Form.Stack(_useTile, Form.Field(L.T("Teinte"), Form.Stack(_hue, hueText)), allowOpacity ? Form.Field(L.T("Opacité"), opacityBox) : null, allowOpacity ? Form.Field(L.T("Mode de fusion"), blendCombo) : null);

        var frame = new Border { Background = Form.Checkerboard, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(8), Child = _host };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Body = Form.Columns([260, 1, 170], _assets, frame, options);
        _assets.SelectionChanged += Refresh;
        _assets.Confirmed += () => { if (ApplyNow()) Finish(true); };
        Refresh();
    }

    private void Refresh()
    {
        var tile = _useTile.IsChecked == true;
        _assets.IsEnabled = !tile;
        if (tile) { _host.Content = _tileScroll; return; }
        var charset = ImageStore.TryLoad(_assets.SelectedPath, Hue);
        _frames.Children.Clear();
        if (charset == null) { _host.Content = Form.Muted(_assets.SelectedName.Length == 0 ? L.T("Sans apparence") : L.T("Fichier introuvable ou illisible")); return; }
        foreach (var direction in Directions)
            for (var pattern = 0; pattern < 4; pattern++)
            {
                var (d, p) = (direction, pattern);
                var image = new Image { Source = ImageStore.CharacterFrame(charset, d, p), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Opacity = Math.Max(0.1, Opacity / 255.0) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                var button = new Button { Content = image, Width = Math.Min(110, charset.PixelWidth / 4 + 26), Height = Math.Min(116, charset.PixelHeight / 4 + 22), Padding = new Thickness(3), Margin = new Thickness(2), ToolTip = L.F($"{CommandSummary.Direction(d)}, motif {p + 1}") };
                if ((d, p) == (_direction, _pattern)) { button.SetResourceReference(BorderBrushProperty, "AccentBrush"); button.SetResourceReference(BackgroundProperty, "SelectionBrush"); button.BorderThickness = new Thickness(2); }
                button.Click += (_, _) => { (_direction, _pattern) = (d, p); Refresh(); };
                _frames.Children.Add(button);
            }
        _host.Content = _frames;
    }

    protected override bool Accept() => true;
}
