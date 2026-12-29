using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Emplacement modifiable d'une valeur native : variable d'instance ou élément de liste.</summary>
public sealed class Ref(Func<RubyValue?> get, Action<RubyValue> set)
{
    public RubyValue? Value { get => get(); set => set(value ?? RubyNil.Instance); }
    public int Int { get => get().AsInt(); set => set(new RubyFixnum(value)); }
    public bool Bool { get => get().AsBool(); set => set(value ? RubyBool.True : RubyBool.False); }
    public string Text { get => get().AsText(); set => set(RubyValueExtensions.EditString(get() as RubyString, value)); }

    public static Ref Of(RubyValue owner, string name) => new(() => owner.GetInstanceVariable(name), v => owner.Set(name, v));
    public static Ref At(IList<RubyValue> list, int index) => new(() => index < list.Count ? list[index] : null, v =>
    {
        while (list.Count <= index) list.Add(new RubyFixnum(0));
        list[index] = v;
    });
}

/// <summary>Champs de formulaire reliés directement aux données RPG Maker XP.</summary>
public static class Form
{
    // ---- Mise en page ----
    public static TextBlock Muted(string text, Thickness margin = default)
    {
        var block = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = margin };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return block;
    }
    public static TextBlock Caption(string text) => Muted(text, new Thickness(0, 0, 0, 3));

    public static StackPanel Stack(params UIElement?[] children) => Panel(Orientation.Vertical, 8, children);
    /// <summary>Champ de recherche avec libellé intégré.</summary>
    public static Grid Search(TextBox box, string? label = null)
    {
        label ??= L.T("Rechercher…");
        var hint = Muted(label, new Thickness(10, 0, 0, 0));
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        return new Grid { Margin = new Thickness(0, 0, 0, 8), Children = { box, hint } };
    }

    public static StackPanel Line(params UIElement?[] children) => Panel(Orientation.Horizontal, 8, children);
    private static StackPanel Panel(Orientation orientation, double gap, UIElement?[] children)
    {
        var panel = new StackPanel { Orientation = orientation };
        foreach (var child in children)
        {
            if (child == null) continue;
            if (child is FrameworkElement element && panel.Children.Count > 0)
            {
                var m = element.Margin;
                element.Margin = orientation == Orientation.Vertical ? new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom) : new Thickness(m.Left + gap, m.Top, m.Right, m.Bottom);
            }
            if (orientation == Orientation.Horizontal && child is FrameworkElement inline and not StackPanel { Orientation: Orientation.Vertical }) inline.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(child);
        }
        return panel;
    }

    /// <summary>Champ surmonté de son libellé.</summary>
    public static StackPanel Field(string label, UIElement editor)
    {
        var panel = new StackPanel();
        panel.Children.Add(Caption(label));
        panel.Children.Add(editor);
        if (editor is FrameworkElement e) System.Windows.Automation.AutomationProperties.SetName(e, label);
        return panel;
    }
    /// <summary>Ligne « libellé, valeur » en lecture seule. Une valeur longue passe à la ligne au lieu d'être coupée.</summary>
    public static Grid Property(string label, string value)
    {
        var name = Muted(label);
        name.FontSize = 13;
        var text = Text(value.Length == 0 ? "—" : value);
        text.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(text, 1);
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(name);
        row.Children.Add(text);
        return row;
    }
    public static TextBlock Text(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    public static GroupBox Group(string title, UIElement content) => new() { Header = title, Content = content, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };

    /// <summary>Colonnes proportionnelles séparées par une gouttière.</summary>
    public static Grid Columns(double[] weights, params UIElement[] children)
    {
        var grid = new Grid();
        for (var i = 0; i < weights.Length; i++)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = weights[i] <= 0 ? GridLength.Auto : weights[i] >= 50 ? new GridLength(weights[i]) : new GridLength(weights[i], GridUnitType.Star) });
        }
        for (var i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i * 2);
            grid.Children.Add(children[i]);
        }
        return grid;
    }
    /// <summary>Grille de champs régulière.</summary>
    public static UniformFields Fields(int columns, params UIElement?[] children)
    {
        var grid = new UniformFields(columns);
        foreach (var child in children) if (child != null) grid.Children.Add(child);
        return grid;
    }
    public static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0), Focusable = false
    };
    public static Button Button(string label, Action action, string? tooltip = null)
    {
        var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), ToolTip = tooltip };
        button.Click += (_, _) => action();
        return button;
    }

    // ---- Champs simples ----
    public static NumberBox Number(Ref r, int minimum, int maximum, double width = 84, Action? changed = null)
    {
        var box = new NumberBox(r.Int, minimum, maximum, width);
        box.ValueChanged += v => { r.Int = v; changed?.Invoke(); };
        return box;
    }
    public static TextBox TextInput(Ref r, double width = double.NaN, int lines = 1, Action? changed = null, int maxLength = 0)
    {
        var box = new TextBox { Text = r.Text, Width = width, MinHeight = 28, MaxLength = maxLength, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };
        if (lines > 1)
        {
            box.AcceptsReturn = true;
            box.Height = lines * 19 + 14;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        box.TextChanged += (_, _) => { r.Text = box.Text; changed?.Invoke(); };
        return box;
    }
    public static CheckBox Check(string label, Ref r, Action? changed = null)
    {
        var box = new CheckBox { Content = label, IsChecked = r.Bool, VerticalAlignment = VerticalAlignment.Center };
        box.Click += (_, _) => { r.Bool = box.IsChecked == true; changed?.Invoke(); };
        return box;
    }

    public static ComboBox Combo(Ref r, IEnumerable<KeyValuePair<int, string>> choices, double width = double.NaN, Action? changed = null, string? search = null)
    {
        var items = choices.ToList();
        var current = r.Int;
        if (items.All(i => i.Key != current)) items.Insert(0, new(current, L.F($"(valeur {current})")));
        var combo = new ComboBox
        {
            ItemsSource = items, DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = current, Width = width, MinHeight = 28,
            HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
        };
        if (items.Count > 40)
        {
            combo.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(combo, true);
        }
        if (search != null && items.Count > 12) SearchableComboBox.Enable(combo, $"🔍 {search}");
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedValue is not int id || id == r.Int) return;
            r.Int = id;
            changed?.Invoke();
        };
        return combo;
    }
    public static ComboBox Combo(Ref r, string[] labels, double width = double.NaN, Action? changed = null, int first = 0) =>
        Combo(r, labels.Select((label, i) => new KeyValuePair<int, string>(i + first, label)), width, changed);

    /// <summary>Liste d'entrées de la base ; <paramref name="none"/> ajoute une ligne pour la valeur 0.</summary>
    public static ComboBox Entry(Ref r, IReadOnlyDictionary<int, string> names, string kind, string? none = null, double width = double.NaN, Action? changed = null)
    {
        var choices = names.OrderBy(n => n.Key).Select(n => new KeyValuePair<int, string>(n.Key, $"{n.Key:D3} : {n.Value}"));
        if (none != null) choices = choices.Prepend(new(0, none));
        return Combo(r, choices, width, changed, L.F($"Rechercher : {kind}"));
    }

    public static RadioButton Radio(string label, string group, bool isChecked, Action selected)
    {
        var radio = new RadioButton { Content = label, GroupName = group, IsChecked = isChecked, VerticalAlignment = VerticalAlignment.Center };
        radio.Checked += (_, _) => selected();
        return radio;
    }
    public static string NewGroup() => "g" + Guid.NewGuid().ToString("N");
    public static StackPanel Radios(Ref r, params string[] labels)
    {
        var group = NewGroup();
        return Panel(Orientation.Horizontal, 18, labels.Select((label, i) => (UIElement?)Radio(label, group, r.Int == i, () => r.Int = i)).ToArray());
    }
    public static StackPanel Radios(Ref r, Action changed, params string[] labels)
    {
        var group = NewGroup();
        return Panel(Orientation.Horizontal, 18, labels.Select((label, i) => (UIElement?)Radio(label, group, r.Int == i, () => { r.Int = i; changed(); })).ToArray());
    }

    /// <summary>Variantes exclusives : chaque ligne porte son propre éditeur, seul celui de la ligne choisie est actif.</summary>
    public static StackPanel Options(int selected, Action<int> choose, params (string Label, UIElement? Editor)[] rows)
    {
        var group = NewGroup();
        var panel = new StackPanel();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 130 });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < rows.Length; i++)
        {
            var index = i;
            grid.RowDefinitions.Add(new RowDefinition { MinHeight = 34 });
            var radio = Radio(rows[i].Label, group, selected == i, () => { choose(index); Enable(index); });
            radio.Margin = new Thickness(0, 3, 12, 3);
            Grid.SetRow(radio, i);
            grid.Children.Add(radio);
            if (rows[i].Editor is not FrameworkElement editor) continue;
            editor.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetRow(editor, i);
            Grid.SetColumn(editor, 1);
            grid.Children.Add(editor);
        }
        void Enable(int active) { for (var i = 0; i < rows.Length; i++) if (rows[i].Editor is { } editor) editor.IsEnabled = i == active; }
        Enable(selected);
        panel.Children.Add(grid);
        return panel;
    }

    // ---- Sélecteurs ----
    /// <summary>Champ cliquable « valeur + … » ouvrant une fenêtre de choix.</summary>
    public static DockPanel Picker(Func<string> text, Action<Window?> open, double width = double.NaN, Action? clear = null)
    {
        var panel = new DockPanel { Width = width, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = text(), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var content = new DockPanel();
        var dots = Muted("•••", new Thickness(8, 0, 0, 0));
        dots.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(dots, Dock.Right);
        content.Children.Add(dots);
        content.Children.Add(label);
        var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(9, 5, 9, 5), MinHeight = 32, FontWeight = FontWeights.Normal };
        button.SetResourceReference(Control.BackgroundProperty, "FieldBrush");
        button.SetResourceReference(Control.BorderBrushProperty, "FieldBorderBrush");
        void Refresh() { label.Text = text(); button.ToolTip = label.Text; }
        Refresh();
        button.Click += (_, _) => { open(Window.GetWindow(button)); Refresh(); };
        if (clear != null)
        {
            var remove = Button("✕", () => { clear(); Refresh(); }, L.T("Aucun"));
            remove.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(remove, Dock.Right);
            panel.Children.Add(remove);
        }
        panel.Children.Add(button);
        return panel;
    }

    public static DockPanel Switch(Ref r, EditorContext context, double width = double.NaN, Action? changed = null) => Named(r, context, false, width, changed);
    public static DockPanel Variable(Ref r, EditorContext context, double width = double.NaN, Action? changed = null) => Named(r, context, true, width, changed);
    private static DockPanel Named(Ref r, EditorContext context, bool variables, double width, Action? changed) => Picker(
        () => $"{r.Int:D4} : {(variables ? context.Names.Variables : context.Names.Switches).GetValueOrDefault(r.Int, "")}",
        owner =>
        {
            var window = new SwitchVariableWindow(context, variables, r.Int);
            if (window.ShowFor(owner)) { r.Int = window.SelectedId; changed?.Invoke(); }
        }, width);

    public static DockPanel Audio(Ref r, EditorContext context, string section, double width = double.NaN) => Picker(
        () => CommandSummary.Audio(r.Value) is { Length: > 0 } text ? text : L.T("(aucun)"),
        owner => PickAudio(r, context, section, owner), width,
        () => (r.Value as RubyObject)?.Set("name", ""));

    public static bool PickAudio(Ref r, EditorContext context, string section, Window? owner)
    {
        var audio = r.Value as RubyObject;
        var picker = new AudioFilePickerWindow(section, context.Root, audio.Str("name"), audio.Int("volume", 100).ToString(), audio.Int("pitch", 100).ToString(), context.Resolver.RtpPath) { Owner = owner };
        if (picker.ShowDialog() != true || picker.SelectedAudioName is not { } name) return false;
        audio = audio?.DeepClone() ?? RpgFactory.Audio();
        audio.Set("name", name);
        audio.Set("volume", picker.SelectedVolume ?? 100);
        audio.Set("pitch", picker.SelectedTempo ?? 100);
        r.Value = audio;
        return true;
    }

    /// <summary>Image du projet ou du RTP avec vignette ; <paramref name="hue"/> active le réglage de teinte.</summary>
    public static FrameworkElement Asset(Ref name, EditorContext context, string folder, Ref? hue = null, double preview = 0, Action? changed = null, double width = double.NaN)
    {
        var image = preview > 0 ? new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly } : null;
        if (image != null) RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        void Refresh()
        {
            if (image == null) return;
            var source = ImageStore.TryLoad(context.Resolver.ResolveAsset("Graphics", folder, name.Text), hue?.Int ?? 0);
            image.Source = folder == "Characters" ? ImageStore.CharacterFrame(source, 2, 0) : source;
        }
        var picker = Picker(() => name.Text.Length == 0 ? L.T("(aucune)") : hue is { Int: not 0 } ? L.F($"{name.Text} · teinte {hue.Int}") : name.Text, owner =>
        {
            var window = new AssetPickerWindow(context, folder, name.Text, hue?.Int);
            if (!window.ShowFor(owner)) return;
            name.Text = window.SelectedName;
            if (hue != null) hue.Int = window.SelectedHue;
            Refresh();
            changed?.Invoke();
        }, width);
        if (image == null) return picker;
        Refresh();
        var frame = new Border { Height = preview, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(4), Child = image, Margin = new Thickness(0, 0, 0, 4), Background = Checkerboard };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var panel = new StackPanel { Width = width };
        panel.Children.Add(frame);
        panel.Children.Add(picker);
        return panel;
    }

    /// <summary>Damier neutre qui révèle la transparence des images dans les deux thèmes.</summary>
    public static Brush Checkerboard { get; } = MakeCheckerboard();
    private static Brush MakeCheckerboard()
    {
        var dark = new SolidColorBrush(Color.FromArgb(46, 128, 128, 128));
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        group.Children.Add(new GeometryDrawing(dark, null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 8, 8)), new RectangleGeometry(new Rect(8, 8, 8, 8)) } }));
        var brush = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }

    // ---- Couleurs ----
    /// <summary>Teinte RGSS (−255 à 255, gris 0 à 255) avec préréglages et aperçu.</summary>
    public static StackPanel Tone(Ref r)
    {
        var tone = r.Value is RubyUserDefined d ? RgssTone.FromBytes(d.Data) : default;
        var values = new[] { tone.Red, tone.Green, tone.Blue, tone.Gray };
        return Sliders(values, [L.T("Rouge"), L.T("Vert"), L.T("Bleu"), L.T("Gris")], [-255, -255, -255, 0],
            () => r.Value = RpgFactory.Tone(values[0], values[1], values[2], values[3]), ApplyTone,
            [(L.T("Normal"), [0, 0, 0, 0]), (L.T("Sombre"), [-68, -68, -68, 0]), (L.T("Sépia"), [34, -34, -68, 170]), (L.T("Crépuscule"), [68, -34, -34, 0]), (L.T("Nuit"), [-68, -68, 0, 68])]);
    }
    /// <summary>Couleur RGSS (0 à 255, alpha compris).</summary>
    public static StackPanel ColorSliders(Ref r)
    {
        var color = r.Value is RubyUserDefined d ? RgssColor.FromBytes(d.Data) : new RgssColor(255, 255, 255, 255);
        var values = new[] { color.Red, color.Green, color.Blue, color.Alpha };
        return Sliders(values, [L.T("Rouge"), L.T("Vert"), L.T("Bleu"), L.T("Intensité")], [0, 0, 0, 0],
            () => r.Value = RpgFactory.Color(values[0], values[1], values[2], values[3]),
            (v, x) => Mix(ApplyTone([0, 0, 0, 0], x), Color.FromRgb((byte)v[0], (byte)v[1], (byte)v[2]), v[3] / 255), []);
    }
    private static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static readonly Color[] SamplePalette = [Color.FromRgb(110, 170, 80), Color.FromRgb(70, 120, 60), Color.FromRgb(90, 150, 210), Color.FromRgb(200, 170, 120), Color.FromRgb(230, 220, 200), Color.FromRgb(150, 80, 70)];
    private static Color ApplyTone(double[] v, int sample)
    {
        var c = SamplePalette[sample];
        var gray = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        byte Channel(double value, double add) => (byte)Math.Clamp(value + (gray - value) * v[3] / 255 + add, 0, 255);
        return Color.FromRgb(Channel(c.R, v[0]), Channel(c.G, v[1]), Channel(c.B, v[2]));
    }

    private static StackPanel Sliders(double[] values, string[] labels, double[] minimums, Action store, Func<double[], int, Color> sample, (string Name, double[] Values)[] presets)
    {
        var swatches = Enumerable.Range(0, SamplePalette.Length).Select(_ => new Border { Height = 34 }).ToArray();
        var preview = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var swatch in swatches) preview.Children.Add(swatch);
        void Refresh() { for (var i = 0; i < swatches.Length; i++) swatches[i].Background = new SolidColorBrush(sample(values, i)); }
        var updates = new List<Action<double>>();
        var panel = new StackPanel();
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            var slider = new Slider { Minimum = minimums[i], Maximum = 255, Value = values[i], SmallChange = 1, LargeChange = 17 };
            var box = new NumberBox((int)values[i], (int)minimums[i], 255, 72);
            slider.ValueChanged += (_, e) => box.Value = (int)Math.Round(e.NewValue);
            box.ValueChanged += v =>
            {
                values[index] = v;
                if ((int)Math.Round(slider.Value) != v) slider.Value = v;
                store();
                Refresh();
            };
            updates.Add(v => box.Value = (int)v);
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var label = new TextBlock { Text = labels[i], Width = 70, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(label, Dock.Left);
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(label);
            row.Children.Add(box);
            slider.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(slider);
            panel.Children.Add(row);
        }
        if (presets.Length > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var (name, preset) in presets)
            {
                var button = Button(name, () => { for (var i = 0; i < 4; i++) updates[i](preset[i]); });
                button.Margin = new Thickness(0, 0, 6, 4);
                row.Children.Add(button);
            }
            panel.Children.Add(row);
        }
        panel.Children.Add(new Border { Child = preview, CornerRadius = new CornerRadius(5), ClipToBounds = true, Margin = new Thickness(0, 8, 0, 0) });
        Refresh();
        return panel;
    }

    // ---- Ensembles ----
    /// <summary>Cases à cocher reliées à un tableau d'identifiants (@element_set, @weapon_set…).</summary>
    public static FrameworkElement IdSet(RubyArray set, IReadOnlyDictionary<int, string> names, double height)
    {
        var list = new ListBox { Height = height, SelectionMode = SelectionMode.Single };
        VirtualizingPanel.SetIsVirtualizing(list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        foreach (var (id, name) in names.OrderBy(n => n.Key))
        {
            var box = new CheckBox { Content = name.Length == 0 ? $"({id:D3})" : name, IsChecked = set.Elements.Any(e => e.AsInt() == id), Padding = new Thickness(4, 0, 0, 0) };
            box.Click += (_, _) =>
            {
                set.Elements.RemoveAll(e => e.AsInt() == id);
                if (box.IsChecked != true) return;
                var at = set.Elements.FindIndex(e => e.AsInt() > id);
                set.Elements.Insert(at < 0 ? set.Count : at, new RubyFixnum(id));
            };
            list.Items.Add(Compact(box));
        }
        return list;
    }

    /// <summary>Changement d'états « + / − » : un clic fait défiler vide → ajoute → retire.</summary>
    public static FrameworkElement StateChanges(RubyArray plus, RubyArray minus, IReadOnlyDictionary<int, string> names, double height) =>
        CycleList(names, height, 3, id => plus.Elements.Any(e => e.AsInt() == id) ? 1 : minus.Elements.Any(e => e.AsInt() == id) ? 2 : 0, (id, value) =>
        {
            foreach (var (set, active) in new[] { (plus, value == 1), (minus, value == 2) })
            {
                set.Elements.RemoveAll(e => e.AsInt() == id);
                if (!active) continue;
                var at = set.Elements.FindIndex(e => e.AsInt() > id);
                set.Elements.Insert(at < 0 ? set.Count : at, new RubyFixnum(id));
            }
        }, ["", "+", "−"], ["MutedBrush", "ThemeColor71C69A", "ThemeColorFCA5A5"]);

    /// <summary>Efficacité A à F (1 à 6) stockée dans une Table.</summary>
    public static FrameworkElement Ranks(RubyObject owner, string table, IReadOnlyDictionary<int, string> names, double height)
    {
        var ranks = owner.GetInstanceVariable(table) is RubyUserDefined d ? RgssTable.FromBytes(d.Data) : new RgssTable(names.Count + 1);
        return CycleList(names, height, 6, id => Math.Clamp(ranks[id] - 1, 0, 5), (id, value) =>
        {
            if (id >= ranks.XSize) ranks = ranks.Resized(id + 1, 1, 1, 3);
            ranks[id] = (short)(value + 1);
            owner.Set(table, RpgFactory.Table(ranks));
        }, ["A", "B", "C", "D", "E", "F"], ["ThemeColorFCA5A5", "ThemeColorD9A95D", "MutedBrush", "ThemeColor93C5FD", "ThemeColor71C69A", "ThemeColorD8B4FE"]);
    }

    private static FrameworkElement CycleList(IReadOnlyDictionary<int, string> names, double height, int count, Func<int, int> get, Action<int, int> set, string[] symbols, string[] brushes)
    {
        var list = new ListBox { Height = height };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        foreach (var (id, name) in names.OrderBy(n => n.Key))
        {
            var symbol = new TextBlock { Width = 22, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center };
            void Show() { var v = get(id); symbol.Text = symbols[v]; symbol.SetResourceReference(TextBlock.ForegroundProperty, brushes[v]); }
            Show();
            var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = L.T("Clic : valeur suivante · clic droit : valeur précédente") };
            row.Children.Add(symbol);
            row.Children.Add(new TextBlock { Text = name.Length == 0 ? $"({id:D3})" : name, TextTrimming = TextTrimming.CharacterEllipsis });
            void Cycle(int step) { set(id, (get(id) + step + count) % count); Show(); }
            var item = Compact(row);
            item.PreviewMouseLeftButtonDown += (_, _) => Cycle(1);
            item.PreviewMouseRightButtonDown += (_, e) => { Cycle(-1); e.Handled = true; };
            item.KeyDown += (_, e) => { if (e.Key == Key.Space) { Cycle(1); e.Handled = true; } };
            list.Items.Add(item);
        }
        return list;
    }
    private static ListBoxItem Compact(UIElement content) => new() { Content = content, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0), FontSize = 12 };
}

/// <summary>Grille à colonnes égales qui répartit ses enfants ligne par ligne, avec une hauteur propre à chaque ligne.</summary>
public sealed class UniformFields(int columns) : Panel
{
    private const double Gap = 12, RowGap = 8;
    private readonly List<double> _rows = [];
    protected override Size MeasureOverride(Size available)
    {
        var bounded = !double.IsInfinity(available.Width);
        var width = bounded ? Math.Max(0, (available.Width - Gap * (columns - 1)) / columns) : double.PositiveInfinity;
        _rows.Clear();
        double widest = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(width, double.PositiveInfinity));
            if (i % columns == 0) _rows.Add(0);
            _rows[^1] = Math.Max(_rows[^1], InternalChildren[i].DesiredSize.Height);
            widest = Math.Max(widest, InternalChildren[i].DesiredSize.Width);
        }
        return new Size(bounded ? available.Width : widest * columns + Gap * (columns - 1), _rows.Sum() + Math.Max(0, _rows.Count - 1) * RowGap);
    }
    protected override Size ArrangeOverride(Size final)
    {
        var width = Math.Max(0, (final.Width - Gap * (columns - 1)) / columns);
        double y = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var row = i / columns;
            if (i > 0 && i % columns == 0) y += _rows[row - 1] + RowGap;
            InternalChildren[i].Arrange(new Rect(i % columns * (width + Gap), y, width, _rows[row]));
        }
        return final;
    }
}
