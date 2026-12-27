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
    private readonly TilesetView _view = new() { ShowSelection = false, Cursor = Cursors.Hand };
    private RgssTable _passages, _priorities, _terrain;
    private readonly TextBlock _help = Form.Muted("");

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
            Form.Field("Nom", EntryTab.NameField(window, tileset)), Form.Field("Image du tileset", Form.Asset(R("tileset_name"), c, "Tilesets", changed: ImageChanged)),
            Form.Group("Autotiles", Form.Stack(Enumerable.Range(0, 7).Select(i => (UIElement)Form.Asset(Ref.At(autotiles.Elements, i), c, "Autotiles", changed: ImageChanged)).ToArray())),
            Form.Field("Panorama", Form.Asset(R("panorama_name"), c, "Panoramas", R("panorama_hue"))),
            Form.Group("Brouillard", Form.Stack(Form.Asset(R("fog_name"), c, "Fogs", R("fog_hue")), Form.Fields(2, Form.Field("Opacité", Form.Number(R("fog_opacity"), 0, 255)), Form.Field("Fusion", Form.Combo(R("fog_blend_type"), CommandSummary.BlendTypes)),
                Form.Field("Zoom %", Form.Number(R("fog_zoom"), 100, 800)), null, Form.Field("Défil. X", Form.Number(R("fog_sx"), -256, 256)), Form.Field("Défil. Y", Form.Number(R("fog_sy"), -256, 256))))),
            Form.Field("Fond de combat", Form.Asset(R("battleback_name"), c, "Battlebacks", preview: 90)));
        var left = Form.Scroll(graphics);
        left.Width = 300;
        SetDock(left, Dock.Left);
        Children.Add(left);

        var modes = new StackPanel { Width = 190, Margin = new Thickness(14, 0, 0, 0) };
        modes.Children.Add(Form.Muted("ATTRIBUT AFFICHÉ", new Thickness(0, 0, 0, 6)));
        foreach (var (mode, label) in new[] { (Mode.Passage, "Passage"), (Mode.Directions, "Passage (4 directions)"), (Mode.Priority, "Priorité"), (Mode.Bush, "Herbe haute"), (Mode.Counter, "Comptoir"), (Mode.Terrain, "Tag de terrain") })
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
            Child = new ScrollViewer { Content = _view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Children.Add(frame);
        _view.TileClicked += Click;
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
        _help.Text = _mode switch
        {
            Mode.Passage => "○ franchissable, × bloquant. Pour un autotile, □ bloque selon la forme du bord.",
            Mode.Directions => "Cliquez près d'un bord pour ouvrir ou fermer ce côté. • : côté fermé.",
            Mode.Priority => "0 : sous les personnages. 1 à 5 : au-dessus, d'autant plus que la valeur est grande.",
            Mode.Bush => "Le bas des personnages devient translucide.",
            Mode.Counter => "On peut déclencher un événement situé de l'autre côté.",
            _ => "Valeur de 0 à 7, lisible depuis une variable ou un script."
        } + "\nClic droit : valeur précédente.";
        _view.Overlay = Mark;
        _view.InvalidateVisual();
    }

    private (string, Brush)? Mark(int id)
    {
        var flags = _passages[id];
        return _mode switch
        {
            Mode.Passage => IsSquare(id) ? ("□", Brushes.Khaki) : (flags & 15) == 15 ? ("×", Brushes.Salmon) : (flags & 15) == 0 ? ("○", Brushes.PaleGreen) : ("△", Brushes.Khaki),
            Mode.Directions => ((flags & 8) == 0 ? "↑" : "•") + ((flags & 2) == 0 ? "←" : "•") + ((flags & 4) == 0 ? "→" : "•") + ((flags & 1) == 0 ? "↓" : "•") is var text ? (text, Brushes.White) : null,
            Mode.Priority => _priorities[id] == 0 ? ("·", Brushes.White) : ("★" + _priorities[id], Brushes.Gold),
            Mode.Bush => (flags & 0x40) != 0 ? ("≈", Brushes.PaleGreen) : ("·", Brushes.White),
            Mode.Counter => (flags & 0x80) != 0 ? ("◆", Brushes.SkyBlue) : ("·", Brushes.White),
            _ => (_terrain[id].ToString(), _terrain[id] == 0 ? Brushes.White : Brushes.Gold)
        };
    }
    private bool IsSquare(int id) => id is >= 48 and < 384 && (_passages[id] & 0x10) != 0;

    private void Click(int id, Point at, MouseButton button)
    {
        var step = button == MouseButton.Right ? -1 : button == MouseButton.Left ? 1 : 0;
        if (step == 0) return;
        // Un autotile partage ses attributs entre ses 48 formes.
        var ids = id < 384 ? Enumerable.Range(id, id == 0 ? 1 : 48) : [id];
        switch (_mode)
        {
            case Mode.Passage:
                var state = IsSquare(id) ? 2 : (_passages[id] & 15) == 0 ? 0 : 1;
                var count = id is >= 48 and < 384 ? 3 : 2;
                state = (state + step + count) % count;
                foreach (var i in ids) _passages[i] = (short)((_passages[i] & ~0x1F) | (state switch { 0 => 0, 1 => 0x0F, _ => SquarePassable.Contains(i % 48) ? 0x10 : 0x1F }));
                break;
            case Mode.Directions:
                double dx = at.X - 0.5, dy = at.Y - 0.5;
                var bit = Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 2 : 4) : (dy < 0 ? 8 : 1);
                var closed = (_passages[id] & bit) == 0;
                foreach (var i in ids) _passages[i] = (short)((closed ? (ushort)_passages[i] | bit : _passages[i] & ~bit) & ~0x10);
                break;
            case Mode.Priority: Cycle(_priorities, 6); break;
            case Mode.Terrain: Cycle(_terrain, 8); break;
            case Mode.Bush: Toggle(0x40); break;
            case Mode.Counter: Toggle(0x80); break;
        }
        Store();
        _view.InvalidateVisual();

        void Cycle(RgssTable table, int size) { var value = (short)((table[id] + step + size) % size); foreach (var i in ids) table[i] = value; }
        void Toggle(int flag) { var on = (_passages[id] & flag) == 0; foreach (var i in ids) _passages[i] = (short)(on ? (ushort)_passages[i] | flag : _passages[i] & ~flag); }
    }
}
