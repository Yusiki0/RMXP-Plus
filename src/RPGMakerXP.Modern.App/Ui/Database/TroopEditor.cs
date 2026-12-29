using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Groupe d'ennemis : disposition sur le terrain (640 × 320), test de combat et événements de combat par pages.</summary>
public sealed class TroopEditor : DockPanel
{
    private static RubyObject? _pageClipboard;
    private readonly DatabaseWindow _window;
    private readonly RubyObject _troop;
    private readonly Canvas _field = new() { Width = 640, Height = 320, ClipToBounds = true, Background = Brushes.Transparent };
    private readonly ContentControl _pageHost = new() { Focusable = false };
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly CommandListView _commands = new();
    private readonly EditorContext _context;
    private int _selected = -1, _page;
    private Point? _grab;

    public TroopEditor(DatabaseWindow window, RubyObject troop)
    {
        (_window, _troop) = (window, troop);
        Tag = "fill";
        var c = window.Context;
        _context = new EditorContext { Root = c.Root, Resolver = c.Resolver, Names = c.Names, InTroop = true, RenameSwitchesOrVariables = c.RenameSwitchesOrVariables };

        var name = Form.Field(L.T("Nom"), Form.Columns([1, 0], EntryTab.NameField(window, troop), Form.Button(L.T("Nom automatique"), AutoName, L.T("Compose le nom à partir des ennemis"))));
        var enemies = new ListBox { Height = 236 };
        VirtualizingPanel.SetIsVirtualizing(enemies, true);
        foreach (var (id, label) in c.Names.Enemies.OrderBy(e => e.Key)) enemies.Items.Add(new ListBoxItem { Tag = id, Content = $"{id:D3} : {label}", Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0) });
        if (enemies.Items.Count > 0) enemies.SelectedIndex = 0;
        void Add() { if (enemies.SelectedItem is ListBoxItem { Tag: int id }) AddMember(id); }
        enemies.MouseDoubleClick += (_, _) => Add();
        var side = Form.Stack(Form.Field(L.T("Ennemis disponibles"), enemies), Form.Line(Form.Button(L.T("Ajouter"), Add, L.T("Jusqu'à 8 ennemis")), Form.Button(L.T("Retirer"), RemoveMember)), Form.Line(Form.Button(L.T("Aligner"), Align), Form.Button(L.T("Vider"), () => { Members.Elements.Clear(); _selected = -1; Draw(); })));

        var back = ImageStore.TryLoad(c.Resolver.ResolveAsset("Graphics", "Battlebacks", window.Data.System.Str("battleback_name")));
        var stage = new Grid { Width = 640, Height = 320 };
        if (back != null) stage.Children.Add(new Image { Source = back, Stretch = Stretch.UniformToFill });
        stage.Children.Add(_field);
        var frame = new Border { Child = new Viewbox { Child = stage, StretchDirection = StretchDirection.DownOnly, MaxHeight = 300 }, HorizontalAlignment = HorizontalAlignment.Left };
        var test = Form.Button(L.T("Test de combat…"), () => new BattleTestWindow(window, troop.Int("id")).ShowFor(window));
        var background = Form.Field(L.T("Fond affiché et utilisé en test"), Form.Asset(Ref.Of(window.Data.System, "battleback_name"), c, "Battlebacks", changed: window.RefreshNames));
        var top = Form.Stack(Form.Columns([1.6, 1, 0], name, background, Bottom(test)), Form.Columns([1, 230], frame, side));
        SetDock(top, Dock.Top);
        Children.Add(top);

        var tools = Form.Line(Form.Button(L.T("Nouvelle"), () => InsertPage(RpgFactory.TroopPage())), Form.Button(L.T("Copier"), () => _pageClipboard = Page.DeepClone()), Form.Button(L.T("Coller"), () => { if (_pageClipboard != null) InsertPage(_pageClipboard.DeepClone()); }),
            Form.Button(L.T("Supprimer"), () => { if (Pages.Count <= 1) Pages.Elements[0] = RpgFactory.TroopPage(); else Pages.Elements.RemoveAt(_page); ShowPage(Math.Min(_page, Pages.Count - 1)); }));
        var bar = new DockPanel { Margin = new Thickness(0, 12, 0, 8) };
        SetDock(tools, Dock.Right);
        bar.Children.Add(tools);
        bar.Children.Add(_tabs);
        SetDock(bar, Dock.Top);
        Children.Add(bar);
        SetDock(_pageHost, Dock.Top);
        Children.Add(_pageHost);
        Children.Add(_commands);
        Draw();
        ShowPage(0);

        _field.MouseLeftButtonDown += (_, _) => { _selected = -1; Draw(); };
        _field.Focusable = true;
        _field.KeyDown += (_, e) => { if (e.Key == Key.Delete) RemoveMember(); };
    }

    private static FrameworkElement Bottom(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Bottom; return e; }
    private RubyArray Members => _troop.Arr("members");
    private RubyArray Pages => _troop.Arr("pages");
    private RubyObject Page => (RubyObject)Pages[_page];
    private RubyObject? EnemyOf(RubyValue member) => _window.Data.List("Enemies").Elements.ElementAtOrDefault(member.Int("enemy_id")) as RubyObject;

    private void Draw()
    {
        _context.TroopMembers = Members.Elements.Select(m => EnemyOf(m).Str("name", "?")).ToArray();
        _field.Children.Clear();
        for (var i = 0; i < Members.Count; i++)
        {
            var index = i;
            var member = Members[i];
            var enemy = EnemyOf(member);
            var image = ImageStore.TryLoad(_window.Context.Resolver.ResolveAsset("Graphics", "Battlers", enemy.Str("battler_name")), enemy.Int("battler_hue"));
            double width = image?.PixelWidth ?? 96, height = image?.PixelHeight ?? 96;
            var content = new Grid { Width = width, Height = height, Cursor = Cursors.SizeAll, Opacity = member.Bool("hidden") ? 0.45 : 1, ToolTip = $"{i + 1}. {enemy.Str("name")}" };
            if (image != null) content.Children.Add(new Image { Source = image });
            else content.Children.Add(new Border { Background = Brushes.DimGray, Child = new TextBlock { Text = enemy.Str("name", "?"), Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            if (index == _selected) content.Children.Add(new System.Windows.Shapes.Rectangle { Stroke = Brushes.White, StrokeThickness = 2, StrokeDashArray = [3, 2] });
            content.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(200, 12, 19, 30)), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = (i + 1).ToString(), Foreground = Brushes.White, FontSize = 12 } });
            // Position native : milieu du bas de l'image.
            Canvas.SetLeft(content, member.Int("x") - width / 2);
            Canvas.SetTop(content, member.Int("y") - height);
            content.MouseLeftButtonDown += (_, e) =>
            {
                _selected = index;
                Draw();
                _field.Focus();
                _grab = new Point(e.GetPosition(_field).X - member.Int("x"), e.GetPosition(_field).Y - member.Int("y"));
                _field.CaptureMouse();
                e.Handled = true;
            };
            var menu = new ContextMenu();
            foreach (var (label, field) in new[] { (L.T("Caché au début (apparaît à mi-combat)"), "hidden"), (L.T("Immortel"), "immortal") })
            {
                var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = member.Bool(field) };
                item.Click += (_, _) => { member.Set(field, item.IsChecked); Draw(); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var remove = new MenuItem { Header = L.T("Retirer") };
            remove.Click += (_, _) => { _selected = index; RemoveMember(); };
            menu.Items.Add(remove);
            content.ContextMenu = menu;
            _field.Children.Add(content);
        }
        _field.MouseMove -= Drag;
        _field.MouseMove += Drag;
        _field.MouseLeftButtonUp -= EndDrag;
        _field.MouseLeftButtonUp += EndDrag;
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (_grab is not { } grab || _selected < 0 || _selected >= Members.Count) return;
        var p = e.GetPosition(_field);
        // Maj : aligne sur une grille de 8 pixels.
        int Snap(double v) => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? (int)Math.Round(v / 8) * 8 : (int)Math.Round(v);
        int x = Math.Clamp(Snap(p.X - grab.X), 0, 640), y = Math.Clamp(Snap(p.Y - grab.Y), 0, 320);
        Members[_selected].Set("x", x);
        Members[_selected].Set("y", y);
        var element = (FrameworkElement)_field.Children[_selected];
        Canvas.SetLeft(element, x - element.Width / 2);
        Canvas.SetTop(element, y - element.Height);
    }
    private void EndDrag(object sender, MouseButtonEventArgs e) { _grab = null; _field.ReleaseMouseCapture(); }

    private void AddMember(int enemyId)
    {
        if (Members.Count >= 8) { ModernDialog.Show(_window, L.T("Un groupe compte au plus 8 ennemis."), L.T("Groupe"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Members.Elements.Add(RpgFactory.TroopMember(enemyId, 320, 304));
        _selected = Members.Count - 1;
        Align();
    }
    private void RemoveMember()
    {
        if (_selected < 0 || _selected >= Members.Count) return;
        Members.Elements.RemoveAt(_selected);
        _selected = -1;
        Draw();
    }
    private void Align()
    {
        for (var i = 0; i < Members.Count; i++) { Members[i].Set("x", 640 * (i + 1) / (Members.Count + 1)); Members[i].Set("y", 304); }
        Draw();
    }
    private void AutoName()
    {
        _troop.Set("name", string.Join(", ", Members.Elements.GroupBy(m => m.Int("enemy_id")).Select(g => EnemyOf(g.First()).Str("name", "?") + (g.Count() > 1 ? $"*{g.Count()}" : ""))));
        for (DependencyObject? parent = this; parent != null; parent = VisualTreeHelper.GetParent(parent)) if (parent is EntryTab tab) { tab.RefreshList(); return; }
    }

    private void InsertPage(RubyObject page) { Pages.Elements.Insert(_page + 1, page); ShowPage(_page + 1); }

    private void ShowPage(int index)
    {
        if (Pages.Count == 0) Pages.Elements.Add(RpgFactory.TroopPage());
        _page = index;
        _tabs.Children.Clear();
        _tabs.Children.Add(Form.Muted(L.T("Événements de combat"), new Thickness(0, 6, 12, 0)));
        for (var i = 0; i < Pages.Count; i++)
        {
            var target = i;
            var tab = new RadioButton { Content = L.F($"Page {i + 1}"), IsChecked = i == index };
            tab.SetResourceReference(StyleProperty, "ToolToggleStyle");
            tab.Click += (_, _) => ShowPage(target);
            _tabs.Children.Add(tab);
        }
        var condition = Page.Obj("condition")!;
        var summary = Form.Picker(() => ConditionText(condition), owner =>
        {
            var copy = condition.DeepClone();
            Ref K(string n) => Ref.Of(copy, n);
            UIElement Row(string flag, string label, params UIElement[] editors)
            {
                var line = Form.Line(editors);
                line.IsEnabled = K(flag).Bool;
                return Form.Columns([110, 1], Form.Check(label, K(flag), () => line.IsEnabled = K(flag).Bool), line);
            }
            var members = Enumerable.Range(0, 8).Select(i => new KeyValuePair<int, string>(i, $"{i + 1}. {_context.TroopMembers.ElementAtOrDefault(i) ?? "—"}"));
            var body = Form.Stack(
                Row("turn_valid", L.T("Tour"), Form.Number(K("turn_a"), 0, 99, 70), Form.Text("+"), Form.Number(K("turn_b"), 0, 99, 70), Form.Text("× X")),
                Row("enemy_valid", L.T("Ennemi"), Form.Combo(K("enemy_index"), members, 200), Form.Text(L.T("PV ≤")), Form.Number(K("enemy_hp"), 0, 100, 70), Form.Text("%")),
                Row("actor_valid", L.T("Acteur"), Form.Entry(K("actor_id"), _context.Names.Actors, L.T("acteur"), null, 200), Form.Text(L.T("PV ≤")), Form.Number(K("actor_hp"), 0, 100, 70), Form.Text("%")),
                Row("switch_valid", L.T("Interrupteur"), Form.Switch(K("switch_id"), _context, 260)));
            if (new ContentWindow(L.T("Condition de la page"), body, 560, 340, L.T("Toutes les conditions cochées doivent être réunies.")).ShowFor(owner))
                foreach (var pair in copy.InstanceVariables) condition.InstanceVariables[pair.Key] = pair.Value;
        });
        var span = Form.Combo(Ref.Of(Page, "span"), [L.T("Combat (une seule fois)"), L.T("Tour (une fois par tour)"), L.T("Moment (tant que vrai)")], 220);
        _pageHost.Content = Form.Columns([1, 0], Form.Field(L.T("Condition"), summary), Form.Field(L.T("Répétition"), span));
        _pageHost.Margin = new Thickness(0, 0, 0, 10);
        _commands.Bind(Page.Arr("list"), _context);
    }

    private string ConditionText(RubyObject c)
    {
        var parts = new List<string>();
        if (c.Bool("turn_valid")) parts.Add(L.F($"tour {c.Int("turn_a")} + {c.Int("turn_b")}×"));
        if (c.Bool("enemy_valid")) parts.Add(L.F($"{_context.TroopMembers.ElementAtOrDefault(c.Int("enemy_index")) ?? L.F($"ennemi {c.Int("enemy_index") + 1}")} PV ≤ {c.Int("enemy_hp")} %"));
        if (c.Bool("actor_valid")) parts.Add(L.F($"{_context.Names.Actors.GetValueOrDefault(c.Int("actor_id"), "?")} PV ≤ {c.Int("actor_hp")} %"));
        if (c.Bool("switch_valid")) parts.Add(_context.Names.FormatSwitch(c.Int("switch_id")));
        return parts.Count == 0 ? L.T("Aucune (la page ne s'exécute pas)") : string.Join(L.T(" et "), parts);
    }
}

/// <summary>Équipe et niveau du test de combat, puis lancement du jeu en mode « btest ».</summary>
public sealed class BattleTestWindow : EditorWindow
{
    private readonly DatabaseWindow _window;
    private readonly int _troopId;
    private readonly RubyArray _battlers;

    public BattleTestWindow(DatabaseWindow window, int troopId) : base(L.T("Test de combat"), L.T("Composez jusqu'à quatre acteurs. Le jeu se lance avec les données affichées dans la base, même non enregistrées."), 900, 680, accept: L.T("Lancer le combat"))
    {
        (_window, _troopId) = (window, troopId);
        _battlers = window.Data.System.Arr("test_battlers");
        Rebuild();
    }

    private void Rebuild()
    {
        var c = _window.Context;
        var armors = _window.Data.List("Armors");
        var cards = new List<UIElement>();
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            if (index >= _battlers.Count)
            {
                if (index == _battlers.Count) cards.Add(Form.Group(L.F($"Acteur {i + 1}"), Form.Button(L.T("Ajouter un acteur"), () => { _battlers.Elements.Add(RpgFactory.TestBattler(1)); Rebuild(); })));
                continue;
            }
            var b = _battlers[index];
            Ref R(string n) => Ref.Of(b, n);
            UIElement Armor(string label, int kind) => Form.Field(label, Form.Entry(R($"armor{kind + 1}_id"), c.Names.Armors.Where(a => armors[a.Key].Int("kind") == kind).ToDictionary(a => a.Key, a => a.Value), L.T("armure"), L.T("(aucun)")));
            cards.Add(Form.Group(L.F($"Acteur {i + 1}"), Form.Stack(
                Form.Columns([1.6, 1], Form.Field(L.T("Acteur"), Form.Entry(R("actor_id"), c.Names.Actors, L.T("acteur"))), Form.Field(L.T("Niveau"), Form.Number(R("level"), 1, 99))),
                Form.Field(L.T("Arme"), Form.Entry(R("weapon_id"), c.Names.Weapons, L.T("arme"), L.T("(aucune)"))), Form.Fields(2, Armor(L.T("Bouclier"), 0), Armor(L.T("Casque"), 1), Armor(L.T("Armure"), 2), Armor(L.T("Accessoire"), 3)),
                Form.Button(L.T("Retirer"), () => { _battlers.Elements.RemoveAt(index); Rebuild(); }))));
        }
        Body = Form.Scroll(Form.Fields(2, cards.ToArray()));
    }

    protected override bool Accept()
    {
        if (_battlers.Count == 0) throw new ArgumentException(L.T("Ajoutez au moins un acteur."));
        _window.Data.System.Set("test_troop_id", _troopId);
        GameLauncher.BattleTest(_window.Data);
        return true;
    }
}
