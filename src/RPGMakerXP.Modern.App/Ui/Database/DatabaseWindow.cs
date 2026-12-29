using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Base de données du projet : treize onglets sur une copie de travail, appliquée avec Valider ou Appliquer.</summary>
public sealed class DatabaseWindow : EditorWindow
{
    private static int _lastTab;
    private readonly TabControl _tabs = new() { Padding = new Thickness(12) };
    private readonly Action _applied;
    private readonly IReadOnlyDictionary<int, string> _maps;

    public ProjectDatabase Data { get; }
    public EditorContext Context { get; }

    public DatabaseWindow(string root, AssetResolver resolver, IReadOnlyDictionary<int, string> maps, Action applied, string? openTab = null)
        : base(L.T("Base de données"), null, 1240, 860, canApply: true)
    {
        Data = new ProjectDatabase(root);
        _applied = applied;
        _maps = maps;
        Context = new EditorContext { Root = root, Resolver = resolver, Names = Data.Names(maps), RenameSwitchesOrVariables = Rename };
        FooterText.Text = L.T("F4 / F5 : entrée précédente / suivante");
        MinWidth = 1080;
        MinHeight = 680;

        void Add(string header, Func<UIElement> create)
        {
            // Chaque onglet n'est construit qu'à sa première ouverture.
            var tab = new TabItem { Header = header, Tag = create };
            _tabs.Items.Add(tab);
        }
        Add(L.T("Acteurs"), () => new EntryTab(this, "Actors", o => ActorForms.Actor(this, o)));
        Add(L.T("Classes"), () => new EntryTab(this, "Classes", o => ActorForms.Class(this, o)));
        Add(L.T("Compétences"), () => new EntryTab(this, "Skills", o => ItemForms.Skill(this, o)));
        Add(L.T("Objets"), () => new EntryTab(this, "Items", o => ItemForms.Item(this, o)));
        Add(L.T("Armes"), () => new EntryTab(this, "Weapons", o => ItemForms.Weapon(this, o)));
        Add(L.T("Armures"), () => new EntryTab(this, "Armors", o => ItemForms.Armor(this, o)));
        Add(L.T("Ennemis"), () => new EntryTab(this, "Enemies", o => ActorForms.Enemy(this, o)));
        Add(L.T("Groupes"), () => new EntryTab(this, "Troops", o => new TroopEditor(this, o)));
        Add(L.T("États"), () => new EntryTab(this, "States", o => ItemForms.State(this, o)));
        Add(L.T("Animations"), () => new EntryTab(this, "Animations", o => new AnimationEditor(this, o)));
        Add(L.T("Tilesets"), () => new EntryTab(this, "Tilesets", o => new TilesetEditor(this, o)));
        Add(L.T("Événements communs"), () => new EntryTab(this, "CommonEvents", o => CommonEventForm.Build(this, o)));
        Add(L.T("Système"), () => Form.Scroll(SystemForm.Build(this)));
        _tabs.SelectionChanged += (_, e) => { if (ReferenceEquals(e.OriginalSource, _tabs)) Open(); };
        Body = _tabs;
        _tabs.SelectedIndex = openTab == null ? _lastTab : Math.Max(0, _tabs.Items.OfType<TabItem>().ToList().FindIndex(t => (string)t.Header == openTab));
        Open();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.F4 or Key.F5) || (_tabs.SelectedItem as TabItem)?.Content is not EntryTab tab) return;
            tab.Step(e.Key == Key.F4 ? -1 : 1);
            e.Handled = true;
        };
    }

    private void Open()
    {
        if (_tabs.SelectedItem is not TabItem tab) return;
        _lastTab = _tabs.SelectedIndex;
        RefreshNames();
        try
        {
            if (tab.Content == null) tab.Content = ((Func<UIElement>)tab.Tag)();
            else (tab.Content as EntryTab)?.Rebuild(); // les noms ont pu changer dans un autre onglet
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or RubyMarshalException)
        {
            tab.Content = Form.Muted(L.F($"Ces données sont illisibles : {ex.Message}"), new Thickness(20));
        }
    }

    public void RefreshNames() => Context.Names = Data.Names(_maps);

    private void Rename(bool variables, IReadOnlyDictionary<int, string> names)
    {
        SwitchNames.Apply(Data, variables, names);
        RefreshNames();
    }

    protected override bool Accept()
    {
        if (Data.Commit()) _applied();
        return true;
    }
}

public static class SwitchNames
{
    public static void Apply(ProjectDatabase data, bool variables, IReadOnlyDictionary<int, string> names)
    {
        var list = data.System.Arr(variables ? "variables" : "switches");
        ProjectDatabase.ResizeStrings(list, names.Keys.Max());
        foreach (var (id, name) in names) list.Elements[id] = RubyValueExtensions.EditString(list[id] as RubyString, name);
    }
}

/// <summary>Liste d'entrées à gauche, formulaire de l'entrée choisie à droite.</summary>
public sealed class EntryTab : Grid
{
    private static readonly Dictionary<string, List<RubyObject>> Clipboard = [];
    private static readonly Dictionary<string, int> LastSelected = [];
    private readonly DatabaseWindow _window;
    private readonly string _file;
    private readonly Func<RubyObject, UIElement> _build;
    private readonly RubyArray _entries;
    private readonly ListBox _list = new();
    private readonly TextBox _search = new() { MinHeight = 28 };
    private readonly ContentControl _detail = new() { Focusable = false };
    private bool _filling;

    public EntryTab(DatabaseWindow window, string file, Func<RubyObject, UIElement> build)
    {
        (_window, _file, _build) = (window, file, build);
        _entries = window.Data.List(file);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        ColumnDefinitions.Add(new ColumnDefinition());

        var left = new DockPanel();
        var search = Form.Search(_search);
        DockPanel.SetDock(search, Dock.Top);
        left.Children.Add(search);
        var maximum = Form.Button(L.T("Nombre maximum…"), ChangeMaximum);
        maximum.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(maximum, Dock.Bottom);
        left.Children.Add(maximum);
        left.Children.Add(_list);
        Children.Add(left);
        SetColumn(_detail, 2);
        Children.Add(_detail);

        VirtualizingPanel.SetIsVirtualizing(_list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _list.SelectionChanged += (_, _) => { if (!_filling) Rebuild(); };
        _search.TextChanged += (_, _) => Fill(SelectedId);
        BuildMenu();
        Fill(LastSelected.GetValueOrDefault(file, 1));
        Rebuild();
        Loaded += (_, _) => _list.ScrollIntoView(_list.SelectedItem);
    }

    private int SelectedId => (_list.SelectedItem as ListBoxItem)?.Tag is int id ? id : 0;
    private string LabelOf(int id) => $"{id:D3} : {_entries[id].Str("name")}";

    private void Fill(int select)
    {
        _filling = true;
        var query = _search.Text.Trim();
        _list.Items.Clear();
        for (var id = 1; id < _entries.Count; id++)
        {
            var label = LabelOf(id);
            if (query.Length > 0 && !label.Contains(query, StringComparison.CurrentCultureIgnoreCase)) continue;
            _list.Items.Add(new ListBoxItem { Tag = id, Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis }, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0) });
        }
        _list.SelectedItem = _list.Items.OfType<ListBoxItem>().FirstOrDefault(i => (int)i.Tag == select) ?? _list.Items.OfType<ListBoxItem>().FirstOrDefault();
        _filling = false;
        if (SelectedId != select) Rebuild();
    }

    public void Rebuild()
    {
        var id = SelectedId;
        if (id <= 0 || id >= _entries.Count) { _detail.Content = null; return; }
        LastSelected[_file] = id;
        if (_entries[id] is not RubyObject) _entries.Elements[id] = _window.Data.Create(_file, id);
        var entry = (RubyObject)_entries[id];
        _detail.Content = _build(entry) switch { FrameworkElement { Tag: "fill" } full => full, var form => Form.Scroll(form) };
    }

    /// <summary>Champ « Nom » qui met à jour la liste pendant la frappe.</summary>
    public static TextBox NameField(DatabaseWindow window, RubyObject entry)
    {
        TextBox? box = null;
        box = Form.TextInput(Ref.Of(entry, "name"), changed: () =>
        {
            for (DependencyObject? parent = box; parent != null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
                if (parent is EntryTab tab)
                {
                    if (tab._list.SelectedItem is ListBoxItem { Content: TextBlock text }) text.Text = tab.LabelOf(tab.SelectedId);
                    return;
                }
        });
        return box;
    }

    /// <summary>Recharge la liste et le formulaire après une modification du nom hors du champ de saisie.</summary>
    public void RefreshList() { Fill(SelectedId); Rebuild(); }

    public void Step(int delta)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + delta, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void ChangeMaximum()
    {
        var prompt = new MaximumWindow(_entries.Count - 1);
        if (!prompt.ShowFor(_window)) return;
        _window.Data.Resize(_file, prompt.Value);
        _window.RefreshNames();
        Fill(Math.Min(SelectedId, prompt.Value));
        Rebuild();
    }

    private void Replace(int id, RubyObject entry)
    {
        entry.Set("id", id);
        _entries.Elements[id] = entry;
    }

    private void CopyEntries(int count) =>
        Clipboard[_file] = Enumerable.Range(SelectedId, Math.Min(count, _entries.Count - SelectedId)).Select(id => _entries[id]).OfType<RubyObject>().Select(e => e.DeepClone()).ToList();

    private void Paste()
    {
        if (!Clipboard.TryGetValue(_file, out var copied)) return;
        var id = SelectedId;
        for (var i = 0; i < copied.Count && id + i < _entries.Count; i++) Replace(id + i, copied[i].DeepClone());
        _window.RefreshNames();
        Fill(id);
        Rebuild();
    }

    private void Clear()
    {
        var id = SelectedId;
        Replace(id, _window.Data.Create(_file, id));
        Fill(id);
        Rebuild();
    }

    private void BuildMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, string gesture, Action action)
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        Item(L.T("Couper"), "Ctrl+X", () => { CopyEntries(1); Clear(); });
        Item(L.T("Copier"), "Ctrl+C", () => CopyEntries(1));
        Item(L.T("Copie multiple…"), "", () =>
        {
            var count = RpgFactory.Ints(2);
            if (new ContentWindow(L.T("Copie multiple"), Form.Field(L.T("Nombre d'entrées à copier"), Form.Number(Ref.At(count.Elements, 0), 1, _entries.Count - SelectedId)), 400, 220).ShowFor(_window)) CopyEntries(count[0].AsInt());
        });
        var paste = Item(L.T("Coller"), "Ctrl+V", Paste);
        Item(L.T("Effacer"), L.T("Suppr"), Clear);
        menu.Opened += (_, _) => paste.IsEnabled = Clipboard.ContainsKey(_file);
        _list.ContextMenu = menu;
        _list.PreviewMouseRightButtonDown += (_, e) => { if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) is ListBoxItem item) item.IsSelected = true; };
        _list.PreviewKeyDown += (_, e) =>
        {
            Action? action = (Keyboard.Modifiers, e.Key) switch
            {
                (ModifierKeys.Control, Key.X) => () => { CopyEntries(1); Clear(); },
                (ModifierKeys.Control, Key.C) => () => CopyEntries(1),
                (ModifierKeys.Control, Key.V) => Paste,
                (ModifierKeys.None, Key.Delete) => Clear,
                _ => null
            };
            if (action == null) return;
            action();
            e.Handled = true;
        };
    }
}
