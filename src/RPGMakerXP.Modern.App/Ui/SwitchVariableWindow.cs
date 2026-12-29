using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Liste des interrupteurs ou variables par tranches de 25, avec recherche, renommage et nombre maximum.</summary>
public sealed class SwitchVariableWindow : EditorWindow
{
    private sealed class Entry(int id, string name) : INotifyPropertyChanged
    {
        private string _name = name;
        public int Id { get; } = id;
        public string Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
        public string Label => $"{Id:D4} : {Name}";
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private const int PageSize = 25;
    private readonly EditorContext _context;
    private readonly bool _variables;
    private readonly List<Entry> _entries;
    private readonly ObservableCollection<Entry> _visible = [];
    private readonly ListBox _pages = new(), _list = new() { DisplayMemberPath = nameof(Entry.Label) };
    private readonly TextBox _name = new() { MinHeight = 30 }, _search = new() { MinHeight = 30 };
    private bool _loading, _renamed;

    public int SelectedId { get; private set; }

    public SwitchVariableWindow(EditorContext context, bool variables, int selected)
        : base(variables ? L.T("Variables") : L.T("Interrupteurs"), L.T("Double-cliquez pour choisir. Le nom se modifie directement en bas de la liste."), 640, 640)
    {
        _context = context;
        _variables = variables;
        SelectedId = selected;
        _entries = (variables ? context.Names.Variables : context.Names.Switches).OrderBy(p => p.Key).Where(p => p.Key > 0).Select(p => new Entry(p.Key, p.Value)).ToList();
        _list.ItemsSource = _visible;
        FillPages();

        _pages.SelectionChanged += (_, _) => { if (!_loading) ShowPage(); };
        _search.TextChanged += (_, _) => ShowPage();
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is not Entry entry) return;
            SelectedId = entry.Id;
            _loading = true;
            _name.Text = entry.Name;
            _loading = false;
        };
        _list.MouseDoubleClick += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) != null && ApplyNow()) Finish(true);
        };
        _name.IsEnabled = context.RenameSwitchesOrVariables != null;
        _name.TextChanged += (_, _) =>
        {
            if (_loading || _list.SelectedItem is not Entry entry) return;
            entry.Name = _name.Text;
            _renamed = true;
        };

        var maximum = Form.Button(L.T("Nombre maximum…"), ChangeMaximum);
        maximum.IsEnabled = context.RenameSwitchesOrVariables != null;
        var left = new DockPanel();
        DockPanel.SetDock(maximum, Dock.Bottom);
        maximum.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(maximum);
        left.Children.Add(_pages);

        var right = new DockPanel();
        var search = Form.Field(L.T("Rechercher"), _search);
        search.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(search, Dock.Top);
        var name = Form.Field(L.T("Nom"), _name);
        name.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(name, Dock.Bottom);
        right.Children.Add(search);
        right.Children.Add(name);
        right.Children.Add(_list);
        Body = Form.Columns([190, 1], left, right);

        SelectPageOf(selected);
        Loaded += (_, _) => { _list.ScrollIntoView(_list.SelectedItem); (_list.ItemContainerGenerator.ContainerFromItem(_list.SelectedItem) as ListBoxItem)?.Focus(); };
    }

    private void FillPages()
    {
        _loading = true;
        _pages.Items.Clear();
        for (var i = 0; i < _entries.Count; i += PageSize)
            _pages.Items.Add($"[ {_entries[i].Id:D4} – {_entries[Math.Min(i + PageSize, _entries.Count) - 1].Id:D4} ]");
        _loading = false;
    }

    private void SelectPageOf(int id)
    {
        var index = Math.Max(0, _entries.FindIndex(e => e.Id == id));
        _pages.SelectedIndex = index / PageSize;
        ShowPage();
        if (_entries.Count > 0) _list.SelectedItem = _entries[index];
    }

    private void ShowPage()
    {
        var query = _search.Text.Trim();
        var source = query.Length > 0
            ? _entries.Where(e => e.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)).Take(300)
            : _entries.Skip(Math.Max(0, _pages.SelectedIndex) * PageSize).Take(PageSize);
        _visible.Clear();
        foreach (var entry in source) _visible.Add(entry);
        if (_visible.Count > 0) _list.SelectedItem = _visible.FirstOrDefault(e => e.Id == SelectedId) ?? _visible[0];
    }

    private void ChangeMaximum()
    {
        var window = new MaximumWindow(_entries.Count, 5000);
        if (!window.ShowFor(this) || window.Value == _entries.Count) return;
        while (_entries.Count > window.Value) _entries.RemoveAt(_entries.Count - 1);
        while (_entries.Count < window.Value) _entries.Add(new Entry(_entries.Count + 1, ""));
        _renamed = true;
        FillPages();
        SelectPageOf(Math.Min(SelectedId, _entries.Count));
    }

    protected override bool Accept()
    {
        if (_renamed) _context.RenameSwitchesOrVariables?.Invoke(_variables, _entries.ToDictionary(e => e.Id, e => e.Name));
        return true;
    }
}

/// <summary>« Nombre maximum » d'une liste de la base de données.</summary>
public sealed class MaximumWindow : EditorWindow
{
    private readonly NumberBox _box;
    private readonly int _current;
    public int Value => _box.Value;
    public MaximumWindow(int current, int limit = 999) : base(L.T("Nombre maximum"), L.T("Diminuer ce nombre supprime les entrées situées au-delà."), 400, 230)
    {
        _current = current;
        ResizeMode = ResizeMode.NoResize;
        _box = new NumberBox(current, 1, limit, 120);
        Body = Form.Field(L.F($"Entrées (1 à {limit})"), _box);
    }
    protected override bool Accept() => Value >= _current || ModernDialog.Show(this,
        L.F($"Les entrées {Value + 1} à {_current} seront supprimées. Continuer ?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
}

/// <summary>Saisie d'une seule ligne.</summary>
public sealed class PromptWindow : EditorWindow
{
    private readonly TextBox _input;
    private readonly bool _allowEmpty;
    public string Value => _input.Text.Trim();
    public PromptWindow(string title, string label, string value = "", string? hint = null, bool allowEmpty = false) : base(title, hint, 460, hint == null ? 210 : 240)
    {
        _allowEmpty = allowEmpty;
        ResizeMode = ResizeMode.NoResize;
        _input = new TextBox { Text = value, MinHeight = 32 };
        Body = Form.Field(label, _input);
        Loaded += (_, _) => { _input.Focus(); _input.SelectAll(); };
    }
    protected override bool Accept() => _allowEmpty || Value.Length > 0 ? true : throw new ArgumentException(L.T("Ce champ ne peut pas être vide."));
}
