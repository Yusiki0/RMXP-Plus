using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Éditeur de scripts RGSS : sections, coloration, recherche dans la section ou dans tout le projet, remplacement.</summary>
public sealed class ScriptEditorWindow : EditorWindow
{
    private static int _lastSection;
    private static ScriptEntry? _clipboard;
    private readonly string _root;
    private readonly List<ScriptEntry> _scripts;
    private readonly Action _applied;
    private readonly ListBox _list = new();
    private readonly CodeField _code = new();
    private readonly TextBox _name = new() { MinHeight = 28 }, _find = new() { MinHeight = 28, Width = 240 }, _replace = new() { MinHeight = 28, Width = 200 };
    private readonly CheckBox _matchCase = new() { Content = L.T("Respecter la casse"), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _searchBar;
    private bool _loading;

    public ScriptEditorWindow(string root, Action applied) : base(L.T("Éditeur de scripts"), null, 1200, 840, canApply: true)
    {
        _root = root;
        _applied = applied;
        _scripts = ScriptArchive.Load(root);
        AcceptButton.IsDefault = false; // Entrée appartient au texte
        FooterText.Text = L.T("F4 / F5 : section précédente / suivante · Ctrl+F : rechercher · Ctrl+Maj+F : dans toutes les sections · Ctrl+G : aller à la ligne");

        var left = new DockPanel();
        var nameField = Form.Field(L.T("Nom"), _name);
        nameField.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(nameField, Dock.Bottom);
        left.Children.Add(nameField);
        left.Children.Add(_list);

        var close = Form.Button("✕", () => { _searchBar!.Visibility = Visibility.Collapsed; _code.Editor.Focus(); }, L.T("Fermer (Échap)"));
        var bar = new WrapPanel();
        foreach (var element in new UIElement[] { Form.Text(L.T("Rechercher")), _find, Form.Button(L.T("Précédent"), () => Find(-1)), Form.Button(L.T("Suivant"), () => Find(1)), Form.Button(L.T("Toutes les sections…"), FindEverywhere), _matchCase, Form.Text(L.T("Remplacer par")), _replace, Form.Button(L.T("Remplacer"), ReplaceOne), Form.Button(L.T("Tout remplacer"), ReplaceAll), close })
        {
            ((FrameworkElement)element).Margin = new Thickness(0, 0, 8, 6);
            bar.Children.Add(element);
        }
        _searchBar = new Border { Child = bar, Visibility = Visibility.Collapsed };
        var right = new DockPanel();
        DockPanel.SetDock(_searchBar, Dock.Top);
        right.Children.Add(_searchBar);
        right.Children.Add(_code);
        Body = Form.Columns([230, 1], left, right);

        FillList(Math.Clamp(_lastSection, 0, Math.Max(0, _scripts.Count - 1)));
        _list.SelectionChanged += (_, _) => { if (!_loading) ShowSection(); };
        _name.TextChanged += (_, _) =>
        {
            if (_loading || Current is not { } script) return;
            script.Name = _name.Text;
            ((ListBoxItem)_list.SelectedItem).Content = Label(script);
        };
        _code.TextEdited += () => { if (!_loading && Current is { } script) script.Code = _code.Code; };
        _find.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Find(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); e.Handled = true; } };
        PreviewKeyDown += Shortcuts;
        BuildMenu();
        ShowSection();
        Loaded += (_, _) => { _list.ScrollIntoView(_list.SelectedItem); _code.Editor.Focus(); };
    }

    private ScriptEntry? Current => _list.SelectedIndex >= 0 && _list.SelectedIndex < _scripts.Count ? _scripts[_list.SelectedIndex] : null;
    private static TextBlock Label(ScriptEntry script) => new() { Text = script.Name.Length == 0 ? " " : script.Name, TextTrimming = TextTrimming.CharacterEllipsis };

    private void FillList(int select)
    {
        _loading = true;
        _list.Items.Clear();
        foreach (var script in _scripts) _list.Items.Add(new ListBoxItem { Content = Label(script), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0) });
        _list.SelectedIndex = Math.Clamp(select, 0, Math.Max(0, _scripts.Count - 1));
        _loading = false;
    }

    private void ShowSection()
    {
        if (Current is not { } script) return;
        _lastSection = _list.SelectedIndex;
        _loading = true;
        _name.Text = script.Name;
        _code.Code = script.Code;
        _loading = false;
    }

    private void Insert()
    {
        var index = Math.Max(0, _list.SelectedIndex);
        _scripts.Insert(index, new ScriptEntry { MagicNumber = ScriptArchive.NewMagicNumber(_scripts), Name = "", Code = "" });
        FillList(index);
        ShowSection();
        _name.Focus();
    }
    private void Copy() { if (Current is { } s) _clipboard = new ScriptEntry { MagicNumber = 0, Name = s.Name, Code = s.Code }; }
    private void Paste()
    {
        if (_clipboard is not { } source) return;
        var index = Math.Max(0, _list.SelectedIndex);
        _scripts.Insert(index, new ScriptEntry { MagicNumber = ScriptArchive.NewMagicNumber(_scripts), Name = source.Name, Code = source.Code });
        FillList(index);
        ShowSection();
    }
    private void Delete(bool ask)
    {
        if (Current is not { } script || _scripts.Count <= 1) return;
        if (ask && script.Code.Trim().Length > 0 && ModernDialog.Show(this, L.F($"Supprimer la section « {script.Name} » ?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var index = _list.SelectedIndex;
        _scripts.RemoveAt(index);
        FillList(index);
        ShowSection();
    }

    private void BuildMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, string gesture, Action action) { var item = new MenuItem { Header = header, InputGestureText = gesture }; item.Click += (_, _) => action(); menu.Items.Add(item); return item; }
        Item(L.T("Insérer"), L.T("Inser"), Insert);
        menu.Items.Add(new Separator());
        Item(L.T("Couper"), "Ctrl+X", () => { Copy(); Delete(false); });
        Item(L.T("Copier"), "Ctrl+C", Copy);
        var paste = Item(L.T("Coller"), "Ctrl+V", Paste);
        Item(L.T("Supprimer"), L.T("Suppr"), () => Delete(true));
        menu.Items.Add(new Separator());
        Item(L.T("Rechercher partout…"), L.T("Ctrl+Maj+F"), () => OpenSearch(true));
        menu.Opened += (_, _) => paste.IsEnabled = _clipboard != null;
        _list.ContextMenu = menu;
        _list.PreviewMouseRightButtonDown += (_, e) => { if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) is ListBoxItem item) item.IsSelected = true; };
        _list.PreviewKeyDown += (_, e) =>
        {
            Action? action = (Keyboard.Modifiers, e.Key) switch
            {
                (ModifierKeys.None, Key.Insert) => Insert, (ModifierKeys.None, Key.Delete) => () => Delete(true), (ModifierKeys.Control, Key.C) => Copy, (ModifierKeys.Control, Key.V) => Paste,
                (ModifierKeys.Control, Key.X) => () => { Copy(); Delete(false); }, _ => null
            };
            if (action == null) return;
            action();
            e.Handled = true;
        };
    }

    private void Shortcuts(object sender, KeyEventArgs e)
    {
        Action? action = (Keyboard.Modifiers, e.Key) switch
        {
            (ModifierKeys.None, Key.F4) => () => StepSection(-1), (ModifierKeys.None, Key.F5) => () => StepSection(1), (ModifierKeys.None, Key.F6) => JumpToWord,
            (ModifierKeys.Control, Key.F) => () => OpenSearch(false), (ModifierKeys.Control, Key.H) => () => OpenSearch(false), (ModifierKeys.Control | ModifierKeys.Shift, Key.F) => () => OpenSearch(true),
            (ModifierKeys.None, Key.F3) => () => Find(1), (ModifierKeys.Shift, Key.F3) => () => Find(-1), (ModifierKeys.Control, Key.G) => GoToLine, (ModifierKeys.Control, Key.S) => () => ApplyNow(),
            _ => null
        };
        if (action == null && e.Key == Key.Escape && _searchBar.Visibility == Visibility.Visible) action = () => { _searchBar.Visibility = Visibility.Collapsed; _code.Editor.Focus(); };
        if (action == null) return;
        action();
        e.Handled = true;
    }

    private void StepSection(int delta) { _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + delta, 0, _scripts.Count - 1); _list.ScrollIntoView(_list.SelectedItem); }

    /// <summary>F6 : ouvre la section qui porte le nom du mot situé sous le curseur.</summary>
    private void JumpToWord()
    {
        var text = _code.Code;
        var caret = _code.Editor.CaretIndex;
        var word = Regex.Matches(text, @"\w+").FirstOrDefault(m => m.Index <= caret && m.Index + m.Length >= caret)?.Value;
        var index = _scripts.FindIndex(s => s.Name.Equals(word, StringComparison.Ordinal));
        if (index < 0) index = _scripts.FindIndex(s => word != null && s.Name.StartsWith(word + " ", StringComparison.Ordinal));
        if (index >= 0) { _list.SelectedIndex = index; _list.ScrollIntoView(_list.SelectedItem); }
    }

    private void GoToLine()
    {
        var prompt = new PromptWindow(L.T("Aller à la ligne"), L.F($"Numéro (1 à {_code.Editor.LineCount})"), (_code.Editor.GetLineIndexFromCharacterIndex(_code.Editor.CaretIndex) + 1).ToString());
        if (prompt.ShowFor(this) && int.TryParse(prompt.Value, out var line)) _code.GoTo(_code.Editor.GetCharacterIndexFromLineIndex(Math.Clamp(line, 1, _code.Editor.LineCount) - 1), 0);
    }

    private StringComparison Comparison => _matchCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private void OpenSearch(bool everywhere)
    {
        _searchBar.Visibility = Visibility.Visible;
        var selection = _code.Editor.SelectedText;
        if (selection.Length > 0 && !selection.Contains('\n')) _find.Text = selection;
        _find.Focus();
        _find.SelectAll();
        if (everywhere && _find.Text.Length > 0) FindEverywhere();
    }

    private bool Find(int direction)
    {
        if (_find.Text.Length == 0) return false;
        var text = _code.Code;
        var editor = _code.Editor;
        var index = direction > 0
            ? text.IndexOf(_find.Text, Math.Min(text.Length, editor.SelectionStart + editor.SelectionLength), Comparison)
            : editor.SelectionStart > 0 ? text.LastIndexOf(_find.Text, editor.SelectionStart - 1, Comparison) : -1;
        if (index < 0) index = direction > 0 ? text.IndexOf(_find.Text, Comparison) : text.LastIndexOf(_find.Text, Comparison); // reprend au début
        if (index < 0) { FooterText.Text = L.F($"« {_find.Text} » est introuvable dans cette section."); return false; }
        _code.GoTo(index, _find.Text.Length);
        return true;
    }

    private void ReplaceOne()
    {
        if (_code.Editor.SelectedText.Equals(_find.Text, Comparison) && _find.Text.Length > 0) _code.Editor.SelectedText = _replace.Text;
        Find(1);
    }
    private void ReplaceAll()
    {
        if (_find.Text.Length == 0) return;
        var options = _matchCase.IsChecked == true ? RegexOptions.None : RegexOptions.IgnoreCase;
        var count = Regex.Count(_code.Code, Regex.Escape(_find.Text), options);
        if (count > 0)
        {
            _code.Editor.SelectAll();
            _code.Editor.SelectedText = Regex.Replace(_code.Code, Regex.Escape(_find.Text), _replace.Text.Replace("$", "$$"), options);
        }
        FooterText.Text = L.F($"{count} remplacement(s) dans cette section.");
    }

    private void FindEverywhere()
    {
        if (_find.Text.Length == 0) return;
        var results = new ListBox();
        var hits = new List<(int Section, int Index)>();
        for (var s = 0; s < _scripts.Count; s++)
        {
            var code = _scripts[s].Code;
            var line = 1;
            var counted = 0;
            for (var i = code.IndexOf(_find.Text, Comparison); i >= 0 && hits.Count < 2000; i = code.IndexOf(_find.Text, i + _find.Text.Length, Comparison))
            {
                line += code.AsSpan(counted, i - counted).Count('\n');
                counted = i;
                var start = code.LastIndexOf('\n', Math.Max(0, i - 1)) + 1;
                var end = code.IndexOf('\n', i);
                hits.Add((s, i));
                results.Items.Add(new ListBoxItem { Content = new TextBlock { Text = L.F($"{_scripts[s].Name}  ·  ligne {line} : {code[start..(end < 0 ? code.Length : end)].Trim()}"), TextTrimming = TextTrimming.CharacterEllipsis }, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0) });
            }
        }
        if (hits.Count == 0) { FooterText.Text = L.F($"« {_find.Text} » est introuvable dans tous les scripts."); return; }
        results.SelectedIndex = 0;
        var window = new ContentWindow(L.F($"{hits.Count} résultat(s) pour « {_find.Text} »"), results, 760, 520, L.T("Double-cliquez pour ouvrir."));
        results.MouseDoubleClick += (_, _) => window.DialogResult = true;
        if (!window.ShowFor(this) || results.SelectedIndex < 0) return;
        var (section, index) = hits[results.SelectedIndex];
        _list.SelectedIndex = section;
        _list.ScrollIntoView(_list.SelectedItem);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => _code.GoTo(index, _find.Text.Length));
    }

    protected override bool Accept()
    {
        if (ScriptArchive.Stage(_root, _scripts)) _applied();
        FooterText.Text = L.T("Scripts appliqués. Ctrl+S dans la fenêtre principale les enregistre sur le disque.");
        return true;
    }
}
