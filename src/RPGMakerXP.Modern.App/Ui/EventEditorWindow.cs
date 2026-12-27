using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>
/// Édition d'un événement de carte. Toute la fenêtre travaille sur une copie de RPG::Event : « Annuler » abandonne
/// réellement tout, y compris les commandes, et « Valider » produit une seule étape d'annulation sur la carte.
/// </summary>
public sealed class EventEditorWindow : EditorWindow
{
    private static RubyObject? _pageClipboard;
    private readonly EditorContext _context;
    private readonly RubyObject _event;
    private readonly Action<RubyObject> _apply;
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly ContentControl _settings = new() { Focusable = false };
    private readonly CommandListView _commands = new();
    private readonly Button _paste;
    private int _page;

    public EventEditorWindow(EditorContext context, RubyObject ev, Action<RubyObject> apply)
        : base($"Événement EV{ev.Int("id"):D3}", null, 1160, 780, canApply: true)
    {
        _context = context;
        _event = ev;
        _apply = apply;
        MinWidth = 960;
        MinHeight = 620;
        FooterText.Text = $"Position : X {ev.Int("x")}, Y {ev.Int("y")}";

        var pageTools = Form.Line(
            Form.Button("Nouvelle", () => InsertPage(RpgFactory.EventPage()), "Ajouter une page après la page affichée"),
            Form.Button("Copier", () => { _pageClipboard = Page.DeepClone(); _paste!.IsEnabled = true; }, "Copier la page"),
            _paste = Form.Button("Coller", () => { if (_pageClipboard != null) InsertPage(_pageClipboard.DeepClone()); }, "Coller la page copiée"),
            Form.Button("Vider", ClearPage, "Remettre la page à zéro"),
            Form.Button("Supprimer", DeletePage, "Supprimer la page"));
        _paste.IsEnabled = _pageClipboard != null;
        var name = Form.Field("Nom", Form.TextInput(Ref.Of(_event, "name"), 260));
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        pageTools.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(pageTools, Dock.Right);
        top.Children.Add(pageTools);
        top.Children.Add(name);

        var panel = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12) };
        panel.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        panel.SetResourceReference(Border.BackgroundProperty, "PanelInsetBrush");
        panel.Child = _commands;

        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var tabScroll = new ScrollViewer { Content = _tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 10), Focusable = false };
        DockPanel.SetDock(tabScroll, Dock.Top);
        root.Children.Add(tabScroll);
        root.Children.Add(Form.Columns([430, 1], _settings, panel));
        Body = root;
        ShowPage(0);
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || e.Key is not (Key.PageUp or Key.PageDown)) return;
            ShowPage(Math.Clamp(_page + (e.Key == Key.PageDown ? 1 : -1), 0, Pages.Count - 1));
            e.Handled = true;
        };
    }

    private RubyArray Pages => _event.Arr("pages");
    private RubyObject Page => (RubyObject)Pages[_page];

    private void ShowPage(int index)
    {
        _page = index;
        _tabs.Children.Clear();
        for (var i = 0; i < Pages.Count; i++)
        {
            var target = i;
            var tab = new RadioButton { Content = $"Page {i + 1}", IsChecked = i == index, GroupName = "EventPages", Padding = new Thickness(14, 6, 14, 6), Focusable = true };
            tab.SetResourceReference(StyleProperty, "ToolToggleStyle");
            tab.Click += (_, _) => ShowPage(target);
            _tabs.Children.Add(tab);
        }
        _settings.Content = Form.Scroll(Settings(Page));
        _commands.Bind(Page.Arr("list"), _context);
    }

    private void InsertPage(RubyObject page)
    {
        if (Pages.Count >= 99) throw new InvalidOperationException("Un événement ne peut pas dépasser 99 pages.");
        Pages.Elements.Insert(_page + 1, page);
        ShowPage(_page + 1);
    }

    private void ClearPage()
    {
        if (ModernDialog.Show(this, $"Remettre la page {_page + 1} à zéro ?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Pages.Elements[_page] = RpgFactory.EventPage();
        ShowPage(_page);
    }

    private void DeletePage()
    {
        if (Pages.Count <= 1) { ModernDialog.Show(this, "Un événement garde au moins une page. Utilisez « Vider » pour la remettre à zéro.", Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (Page.Arr("list").Count > 1 && ModernDialog.Show(this, $"Supprimer la page {_page + 1} et ses commandes ?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Pages.Elements.RemoveAt(_page);
        ShowPage(Math.Min(_page, Pages.Count - 1));
    }

    private UIElement Settings(RubyObject page)
    {
        var condition = page.Obj("condition") ?? throw new System.IO.InvalidDataException("Conditions de page absentes.");
        var graphic = page.Obj("graphic") ?? throw new System.IO.InvalidDataException("Apparence de page absente.");
        Ref C(string name) => Ref.Of(condition, name);
        Ref G(string name) => Ref.Of(graphic, name);
        Ref P(string name) => Ref.Of(page, name);

        // ---- Conditions ----
        var conditions = new Grid();
        conditions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        conditions.ColumnDefinitions.Add(new ColumnDefinition());
        void Row(string label, string flag, FrameworkElement editor)
        {
            var row = conditions.RowDefinitions.Count;
            conditions.RowDefinitions.Add(new RowDefinition { MinHeight = 36 });
            editor.IsEnabled = C(flag).Bool;
            var check = Form.Check(label, C(flag), () => editor.IsEnabled = C(flag).Bool);
            Grid.SetRow(check, row);
            Grid.SetRow(editor, row);
            Grid.SetColumn(editor, 1);
            conditions.Children.Add(check);
            conditions.Children.Add(editor);
        }
        Row("Interrupteur", "switch1_valid", Form.Switch(C("switch1_id"), _context));
        Row("Interrupteur", "switch2_valid", Form.Switch(C("switch2_id"), _context));
        Row("Variable", "variable_valid", Form.Stack(Form.Variable(C("variable_id"), _context), Form.Line(Form.Text("est supérieure ou égale à"), Form.Number(C("variable_value"), -9999999, 9999999, 100))));
        var letter = new ComboBox { ItemsSource = new[] { "A", "B", "C", "D" }, SelectedItem = C("self_switch_ch").Text, Width = 72, MinHeight = 28, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        letter.SelectionChanged += (_, _) => C("self_switch_ch").Text = (string)letter.SelectedItem;
        Row("Interr. local", "self_switch_valid", letter);

        // ---- Apparence ----
        var image = new Image { Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(image, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
        var preview = new Button { Content = image, Height = 128, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(4), Background = Form.Checkerboard, ToolTip = "Choisir l'apparence" };
        void ShowGraphic()
        {
            var tile = G("tile_id").Int;
            image.Source = tile >= 384
                ? ImageStore.Crop(ImageStore.TryLoad(_context.Tileset == null ? null : _context.Resolver.ResolveTilesetImage(_context.Tileset.TilesetName)), (tile - 384) % 8 * 32, (tile - 384) / 8 * 32, 32, 32)
                : ImageStore.CharacterFrame(ImageStore.TryLoad(_context.Resolver.ResolveAsset("Graphics", "Characters", G("character_name").Text), G("character_hue").Int), G("direction").Int, G("pattern").Int);
            image.Opacity = Math.Max(0.15, G("opacity").Int / 255.0);
            preview.Content = image.Source != null ? image : Form.Muted(G("character_name").Text.Length > 0 ? "Fichier introuvable" : "Sans apparence");
        }
        ShowGraphic();
        preview.Click += (_, _) =>
        {
            var window = new GraphicPickerWindow(_context, G("character_name").Text, G("character_hue").Int, G("direction").Int, G("pattern").Int, G("opacity").Int, G("blend_type").Int, G("tile_id").Int);
            if (!window.ShowFor(this)) return;
            G("character_name").Text = window.CharacterName;
            G("character_hue").Int = window.Hue;
            G("direction").Int = window.Direction;
            G("pattern").Int = window.Pattern;
            G("opacity").Int = window.Opacity;
            G("blend_type").Int = window.BlendType;
            G("tile_id").Int = window.TileId;
            ShowGraphic();
        };

        // ---- Déplacement ----
        var route = Form.Button("Itinéraire…", () =>
        {
            var window = new MoveRouteWindow(_context, page.Obj("move_route"));
            if (window.ShowFor(this)) page.Set("move_route", window.Route);
        });
        if (page.Obj("move_route") == null) page.Set("move_route", RpgFactory.MoveRoute());
        route.IsEnabled = P("move_type").Int == 3;
        var movement = Form.Stack(
            Form.Field("Type", Form.Combo(P("move_type"), ["Fixe", "Aléatoire", "Suit le héros", "Personnalisé"], changed: () => route.IsEnabled = P("move_type").Int == 3)), route,
            Form.Field("Vitesse", Form.Combo(P("move_speed"), ["1 : Très lente", "2 : Lente", "3 : Modérée", "4 : Normale", "5 : Rapide", "6 : Très rapide"], first: 1)),
            Form.Field("Fréquence", Form.Combo(P("move_frequency"), ["1 : Très basse", "2 : Basse", "3 : Modérée", "4 : Normale", "5 : Haute", "6 : Très haute"], first: 1)));

        var options = Form.Stack(Form.Check("Animé en marchant", P("walk_anime")), Form.Check("Animé à l'arrêt", P("step_anime")), Form.Check("Direction fixe", P("direction_fix")),
            Form.Check("Passe à travers", P("through")), Form.Check("Toujours au-dessus", P("always_on_top")));
        var trigger = new StackPanel();
        var group = Form.NewGroup();
        foreach (var (label, value) in new[] { ("Touche action", 0), ("Contact du héros", 1), ("Contact de l'événement", 2), ("Automatique", 3), ("Processus parallèle", 4) })
        {
            var radio = Form.Radio(label, group, P("trigger").Int == value, () => P("trigger").Int = value);
            radio.Margin = new Thickness(0, 3, 0, 4);
            trigger.Children.Add(radio);
        }
        return Form.Stack(Form.Group("Conditions d'apparition", conditions),
            Form.Columns([1, 1], Form.Group("Apparence", preview), Form.Group("Déplacement autonome", movement)),
            Form.Columns([1, 1], Form.Group("Options", options), Form.Group("Déclenchement", trigger)));
    }

    protected override bool Accept()
    {
        _apply(_event.DeepClone());
        return true;
    }
}
