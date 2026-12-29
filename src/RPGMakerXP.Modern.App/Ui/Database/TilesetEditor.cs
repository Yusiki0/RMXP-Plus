using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Tileset : images, passages (global et par direction), priorité, herbe haute, comptoir et tag de terrain.</summary>
public sealed class TilesetEditor : DockPanel
{
    private enum Mode { Passage, Directions, Priority, Bush, Counter, Terrain }
    private static Mode _mode;

    // Autotile « □ » : les bords du motif bloquent, son bord haut reste franchissable (valeurs écrites par RMXP).
    private static readonly HashSet<int> SquarePassable = [20, 21, 22, 23, 33, 34, 35, 36, 37, 42, 43, 45, 46, 47];

    private readonly DatabaseWindow _window;
    private readonly RubyObject _tileset;
    // Deux pixels d'écran par pixel d'image, quelle que soit l'échelle de Windows : les symboles ont de la place et l'image reste nette.
    private readonly TilesetView _view = new(64 / VisualTreeHelper.GetDpi(Application.Current.MainWindow!).DpiScaleX) { ShowSelection = false, Cursor = Cursors.Hand };
    private RgssTable _passages, _priorities, _terrain;
    private readonly StackPanel _help = new();
    // Ce que le clic vient de faire ; un glissement l'applique aux tuiles suivantes.
    private Action<int>? _stroke;

    public TilesetEditor(DatabaseWindow window, RubyObject tileset)
    {
        (_window, _tileset) = (window, tileset);
        Tag = "fill";
        _passages = Read("passages");
        _priorities = Read("priorities");
        _terrain = Read("terrain_tags");
        var c = window.Context;
        Ref R(string n) => Ref.Of(tileset, n);
        var autotiles = tileset.Arr("autotile_names");
        while (autotiles.Count < 7) autotiles.Elements.Add(new RubyString(""));

        var graphics = Form.Stack(
            Form.Field(L.T("Nom"), EntryTab.NameField(window, tileset)), Form.Field(L.T("Image du tileset"), Form.Asset(R("tileset_name"), c, "Tilesets", changed: ImageChanged)),
            Form.Group(L.T("Autotiles"), Form.Stack(Enumerable.Range(0, 7).Select(i => (UIElement)Form.Asset(Ref.At(autotiles.Elements, i), c, "Autotiles", changed: ImageChanged)).ToArray())),
            Form.Field(L.T("Panorama"), Form.Asset(R("panorama_name"), c, "Panoramas", R("panorama_hue"))),
            Form.Group(L.T("Brouillard"), Form.Stack(Form.Asset(R("fog_name"), c, "Fogs", R("fog_hue")), Form.Fields(2, Form.Field(L.T("Opacité"), Form.Number(R("fog_opacity"), 0, 255)), Form.Field(L.T("Fusion"), Form.Combo(R("fog_blend_type"), CommandSummary.BlendTypes)),
                Form.Field("Zoom %", Form.Number(R("fog_zoom"), 100, 800)), null, Form.Field(L.T("Défil. X"), Form.Number(R("fog_sx"), -256, 256)), Form.Field(L.T("Défil. Y"), Form.Number(R("fog_sy"), -256, 256))))),
            Form.Field(L.T("Fond de combat"), Form.Asset(R("battleback_name"), c, "Battlebacks", preview: 90)));
        var left = Form.Scroll(graphics);
        left.Width = 268;
        SetDock(left, Dock.Left);
        Children.Add(left);

        var modes = new StackPanel { Width = 190, Margin = new Thickness(14, 0, 0, 0) };
        modes.Children.Add(Form.Muted(L.T("ATTRIBUT AFFICHÉ"), new Thickness(0, 0, 0, 6)));
        foreach (var (mode, label) in new[] { (Mode.Passage, L.T("Passage")), (Mode.Directions, L.T("Passage (4 directions)")), (Mode.Priority, L.T("Priorité")), (Mode.Bush, L.T("Herbe haute")), (Mode.Counter, L.T("Comptoir")), (Mode.Terrain, L.T("Tag de terrain")) })
        {
            var button = new RadioButton { Content = label, IsChecked = mode == _mode, GroupName = "TilesetMode", HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 3), Focusable = true };
            button.SetResourceReference(StyleProperty, "ToolToggleStyle");
            button.Checked += (_, _) => { _mode = mode; ShowMode(); };
            modes.Children.Add(button);
        }
        _help.Margin = new Thickness(0, 10, 0, 0);
        modes.Children.Add(_help);
        SetDock(modes, Dock.Right);
        Children.Add(modes);
        var frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
            Child = new ScrollViewer { Content = _view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Children.Add(frame);
        _view.TileClicked += Click;
        _view.TileDragged += id => { _stroke?.Invoke(id); Changed(id); };
        ShowImages();
        ShowMode();
    }

    private RgssTable Read(string name) => _tileset.GetInstanceVariable(name) is RubyUserDefined d ? RgssTable.FromBytes(d.Data) : new RgssTable(384);
    private void ShowImages() => _view.SetImages(_tileset.Str("tileset_name"), _tileset.Arr("autotile_names").Elements.Select(a => a.AsText()).ToArray(), _window.Context.Resolver);

    private void ImageChanged()
    {
        // Les tables suivent la hauteur de l'image, sans perdre les réglages existants.
        var image = ImageStore.TryLoad(_window.Context.Resolver.ResolveTilesetImage(_tileset.Str("tileset_name")));
        if (image != null)
        {
            var size = 384 + image.PixelHeight / 32 * 8;
            if (_passages.XSize < size) { _passages = _passages.Resized(size); _priorities = _priorities.Resized(size); _terrain = _terrain.Resized(size); Store(); }
        }
        ShowImages();
    }
    private void Store()
    {
        _tileset.Set("passages", RpgFactory.Table(_passages));
        _tileset.Set("priorities", RpgFactory.Table(_priorities));
        _tileset.Set("terrain_tags", RpgFactory.Table(_terrain));
    }

    private void ShowMode()
    {
        _help.Children.Clear();
        void Legend(Drawing mark, string text, Brush? veil = null)
        {
            var icon = new DrawingGroup();
            icon.Children.Add(new GeometryDrawing(LegendBack, null, new RectangleGeometry(new Rect(0, 0, TileMarks.Size, TileMarks.Size), 4, 4)));
            if (veil != null) icon.Children.Add(new GeometryDrawing(veil, null, new RectangleGeometry(new Rect(0, 0, TileMarks.Size, TileMarks.Size), 4, 4)));
            icon.Children.Add(mark);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var image = new Image { Source = new DrawingImage(icon), Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            var label = Form.Text(text);
            row.Children.Add(image);
            row.Children.Add(label);
            _help.Children.Add(row);
        }
        switch (_mode)
        {
            case Mode.Passage:
                Legend(TileMarks.Passable, L.T("Franchissable"));
                Legend(TileMarks.Blocked, L.T("Bloquant"), TileMarks.ClosedVeil);
                Legend(TileMarks.Directions(8), L.T("Bloqué de certains côtés (voir « 4 directions »)"));
                Legend(TileMarks.Square, L.T("Autotile : bloque selon la forme du bord"));
                break;
            case Mode.Directions:
                Legend(TileMarks.Directions(0), L.T("Flèche : on passe par ce côté"));
                Legend(TileMarks.Directions(15), L.T("Barre rouge : côté fermé"), TileMarks.ClosedVeil);
                break;
            case Mode.Priority:
                Legend(TileMarks.None, L.T("Sous les personnages"));
                Legend(TileMarks.Number(1), L.T("1 à 5 : au-dessus, d'autant plus que la valeur est grande"));
                break;
            case Mode.Bush: Legend(TileMarks.Bush, L.T("Le bas des personnages devient translucide.")); break;
            case Mode.Counter: Legend(TileMarks.Counter, L.T("On peut déclencher un événement situé de l'autre côté.")); break;
            default: Legend(TileMarks.Number(1), L.T("Valeur de 0 à 7, lisible depuis une variable ou un script.")); break;
        }
        _help.Children.Add(Form.Muted((_mode == Mode.Directions ? L.T("Cliquez un côté pour l'ouvrir ou le fermer, le centre pour les quatre à la fois.") : L.T("Clic : valeur suivante · clic droit : valeur précédente"))
            + "\n\n" + L.T("Gardez le bouton enfoncé pour appliquer le même réglage aux tuiles voisines."), new Thickness(0, 6, 0, 0)));
        _view.Overlay = Mark;
        _view.HoverZone = at => _mode == Mode.Directions ? TileMarks.Zone(TileMarks.SideAt(at)) : WholeTile;
        _view.RefreshMarks();
    }
    private static readonly Brush LegendBack = new SolidColorBrush(Color.FromRgb(0x5A, 0x64, 0x70));
    private static readonly Geometry WholeTile = new RectangleGeometry(new Rect(0.5, 0.5, 31, 31));

    private (Drawing, Brush) Mark(int id)
    {
        var flags = _passages[id];
        var sides = flags & 15;
        return _mode switch
        {
            Mode.Passage => IsSquare(id) ? (TileMarks.Square, TileMarks.Veil) : sides == 15 ? (TileMarks.Blocked, TileMarks.ClosedVeil) : (sides == 0 ? TileMarks.Passable : TileMarks.Directions(sides), TileMarks.Veil),
            Mode.Directions => (TileMarks.Directions(sides), sides == 15 ? TileMarks.ClosedVeil : TileMarks.Veil),
            Mode.Priority => (TileMarks.Number(_priorities[id]), TileMarks.Veil),
            Mode.Bush => ((flags & 0x40) != 0 ? TileMarks.Bush : TileMarks.None, TileMarks.Veil),
            Mode.Counter => ((flags & 0x80) != 0 ? TileMarks.Counter : TileMarks.None, TileMarks.Veil),
            _ => (TileMarks.Number(_terrain[id]), TileMarks.Veil)
        };
    }
    private bool IsSquare(int id) => id is >= 48 and < 384 && (_passages[id] & 0x10) != 0;

    // Un autotile partage ses attributs entre ses 48 formes.
    private static IEnumerable<int> Family(int id) => id is > 0 and < 384 ? Enumerable.Range(id, 48) : [id];

    private void Click(int id, Point at, MouseButton button)
    {
        var step = button == MouseButton.Right ? -1 : button == MouseButton.Left ? 1 : 0;
        if (step == 0) return;
        switch (_mode)
        {
            case Mode.Passage:
                var state = IsSquare(id) ? 2 : (_passages[id] & 15) == 0 ? 0 : 1;
                var count = id is >= 48 and < 384 ? 3 : 2;
                state = (state + step + count) % count;
                _stroke = tile =>
                {
                    // « □ » n'existe que pour les autotiles.
                    if (state == 2 && tile is < 48 or >= 384) return;
                    foreach (var i in Family(tile)) _passages[i] = (short)((_passages[i] & ~0x1F) | (state switch { 0 => 0, 1 => 0x0F, _ => SquarePassable.Contains(i % 48) ? 0x10 : 0x1F }));
                };
                break;
            case Mode.Directions:
                var sides = TileMarks.SideAt(at);
                Paint(sides, (_passages[id] & sides) != sides, 0x10);
                break;
            case Mode.Priority: Cycle(_priorities, 6); break;
            case Mode.Terrain: Cycle(_terrain, 8); break;
            case Mode.Bush: Paint(0x40, (_passages[id] & 0x40) == 0); break;
            case Mode.Counter: Paint(0x80, (_passages[id] & 0x80) == 0); break;
        }
        _stroke!(id);
        Changed(id);

        void Cycle(RgssTable table, int size)
        {
            // Une valeur hors de la plage de RMXP repart de 0 (ou du maximum au clic droit).
            var value = table[id] >= size ? (short)(step > 0 ? 0 : size - 1) : (short)((table[id] + step + size) % size);
            _stroke = tile => { foreach (var i in Family(tile)) table[i] = value; };
        }
        void Paint(int flags, bool on, int clear = 0) =>
            _stroke = tile => { foreach (var i in Family(tile)) _passages[i] = (short)(((ushort)_passages[i] & ~(flags | clear)) | (on ? flags : 0)); };
    }

    private void Changed(int id)
    {
        Store();
        _view.RefreshMark(id);
    }
}
