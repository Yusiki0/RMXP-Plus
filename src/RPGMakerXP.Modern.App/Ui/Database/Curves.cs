using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Courbe d'une caractéristique du niveau 1 à 99 ; modifiable à la souris si <see cref="Editable"/>.</summary>
public sealed class CurveView : FrameworkElement
{
    private RgssTable _table;
    private readonly int _row;
    private readonly Brush _fill;
    private int _lastLevel = -1;
    public bool Editable { get; init; }
    public event Action<int>? LevelTouched;
    private int Maximum => _row < 2 ? 9999 : 999;

    public CurveView(RgssTable table, int row, string color)
    {
        (_table, _row) = (table, row);
        _fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) { Opacity = 0.75 };
        ClipToBounds = true;
    }
    public void Show(RgssTable table) { _table = table; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(TryFindResource("PanelInsetBrush") as Brush ?? Brushes.Transparent, null, new Rect(RenderSize));
        // Échelle adaptée à la vignette, échelle complète dans l'éditeur.
        double top = Editable ? Maximum : Math.Max(1, Enumerable.Range(1, 99).Max(l => _table[_row, l]) * 1.08);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(0, ActualHeight), true, true);
            for (var level = 1; level <= 99; level++)
            {
                var y = ActualHeight * (1 - _table[_row, level] / top);
                g.LineTo(new Point((level - 1) * ActualWidth / 99, y), false, false);
                g.LineTo(new Point(level * ActualWidth / 99, y), false, false);
            }
            g.LineTo(new Point(ActualWidth, ActualHeight), false, false);
        }
        dc.DrawGeometry(_fill, null, geometry);
        if (Editable) return;
        var text = new FormattedText($"{_table[_row, 1]} → {_table[_row, 99]}", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, TryFindResource("TextBrush") as Brush ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(5, 3));
    }

    private void Touch(Point p)
    {
        var level = Math.Clamp((int)(p.X / ActualWidth * 99) + 1, 1, 99);
        var value = (short)Math.Clamp((int)Math.Round((1 - p.Y / ActualHeight) * Maximum), 1, Maximum);
        var from = _lastLevel < 0 ? level : _lastLevel;
        var start = _table[_row, from];
        for (var l = Math.Min(from, level); l <= Math.Max(from, level); l++)
            _table[_row, l] = from == level ? value : (short)(start + (value - start) * (l - from) / (level - from));
        _table[_row, level] = value;
        _lastLevel = level;
        LevelTouched?.Invoke(level);
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (!Editable) return; CaptureMouse(); _lastLevel = -1; Touch(e.GetPosition(this)); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Editable && IsMouseCaptured) Touch(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!Editable) return; ReleaseMouseCapture(); _lastLevel = -1; }
}

public sealed class CurveWindow : EditorWindow
{
    public RgssTable Table { get; }

    public CurveWindow(RgssTable table, int row, string color) : base(CommandSummary.BaseParameters[row], L.T("Dessinez la courbe à la souris, saisissez une valeur par niveau ou générez une progression."), 960, 560)
    {
        Table = table.Resized(6, 100);
        var maximum = row < 2 ? 9999 : 999;
        var view = new CurveView(Table, row, color) { Editable = true, Height = 300 };
        var level = new NumberBox(1, 1, 99, 80);
        var value = new NumberBox(Table[row, 1], 1, maximum, 100);
        var syncing = false;
        void ShowLevel(int l) { syncing = true; level.Value = l; value.Value = Table[row, l]; syncing = false; }
        level.ValueChanged += v => { if (!syncing) ShowLevel(v); };
        value.ValueChanged += v => { if (syncing) return; Table[row, level.Value] = (short)v; view.Show(Table); };
        view.LevelTouched += ShowLevel;

        var first = new NumberBox(Table[row, 1], 1, maximum, 100);
        var last = new NumberBox(Table[row, 99], 1, maximum, 100);
        var shape = new Slider { Minimum = -1, Maximum = 1, Value = 0, Width = 150, ToolTip = L.T("Croissance précoce ← linéaire → croissance tardive") };
        void Generate()
        {
            var power = Math.Pow(2.5, shape.Value);
            for (var l = 1; l <= 99; l++) Table[row, l] = (short)Math.Clamp(Math.Round(first.Value + (last.Value - first.Value) * Math.Pow((l - 1) / 98.0, power)), 1, maximum);
            view.Show(Table);
            ShowLevel(level.Value);
        }
        shape.ValueChanged += (_, _) => Generate();
        var presets = new StackPanel { Orientation = Orientation.Horizontal };
        // Cinq profils, du plus fort au plus faible.
        (int Start, int End)[] values = row < 2 ? [(800, 8000), (700, 6800), (600, 5600), (500, 4400), (400, 3200)] : [(80, 800), (70, 680), (60, 560), (50, 440), (40, 320)];
        for (var i = 0; i < 5; i++)
        {
            var preset = values[i];
            var button = Form.Button(((char)('A' + i)).ToString(), () => { first.Value = preset.Start; last.Value = preset.End; Generate(); }, L.F($"De {preset.Start} à {preset.End}"));
            button.Margin = new Thickness(0, 0, 4, 0);
            presets.Children.Add(button);
        }
        Body = Form.Stack(view, Form.Columns([1, 2.9],
            Form.Group(L.T("Valeur d'un niveau"), Form.Line(Form.Field(L.T("Niveau"), level), Form.Field(L.T("Valeur"), value))),
            Form.Group(L.T("Générer"), Form.Line(Form.Field(L.T("Niveau 1"), first), Form.Field(L.T("Niveau 99"), last), Form.Field(L.T("Rythme"), shape), Form.Field(L.T("Profils"), presets), Form.Button(L.T("Appliquer"), Generate)))));
    }
    protected override bool Accept() => true;
}

/// <summary>Courbe d'expérience, calculée comme Game_Actor#make_exp_list.</summary>
public sealed class ExperienceWindow : EditorWindow
{
    private readonly Ref _basis, _inflation;
    private readonly NumberBox _basisBox, _inflationBox;

    public static int[] Totals(int basis, int inflation, int finalLevel)
    {
        var totals = new int[101];
        var power = 2.4 + inflation / 100.0;
        for (var i = 2; i <= 100; i++) totals[i] = i > finalLevel ? 0 : totals[i - 1] + (int)(basis * Math.Pow(i + 3, power) / Math.Pow(5, power));
        return totals;
    }

    public ExperienceWindow(Ref basis, Ref inflation, int finalLevel) : base(L.T("Courbe d'expérience"), L.T("Expérience nécessaire pour chaque niveau, selon la formule des scripts d'origine."), 720, 600)
    {
        (_basis, _inflation) = (basis, inflation);
        _basisBox = new NumberBox(basis.Int, 10, 50, 90);
        _inflationBox = new NumberBox(inflation.Int, 10, 50, 90);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5 };
        var next = Form.NewGroup();
        var showNext = false;
        void Refresh()
        {
            var totals = Totals(_basisBox.Value, _inflationBox.Value, finalLevel);
            grid.Children.Clear();
            for (var column = 0; column < 1; column++)
                for (var level = 1; level <= 99; level++)
                {
                    var value = level > finalLevel ? "—" : showNext ? (level == finalLevel ? "—" : (totals[level + 1] - totals[level]).ToString("N0")) : totals[level].ToString("N0");
                    grid.Children.Add(new TextBlock { Text = L.F($"Niv. {level} : {value}"), Margin = new Thickness(4, 3, 4, 3), FontSize = 12 });
                }
        }
        _basisBox.ValueChanged += _ => Refresh();
        _inflationBox.ValueChanged += _ => Refresh();
        Refresh();
        var body = new DockPanel();
        var top = Form.Line(Form.Field(L.T("Valeur de base"), _basisBox), Form.Field(L.T("Inflation"), _inflationBox), Form.Field(L.T("Afficher"), Form.Line(Form.Radio(L.T("Total"), next, true, () => { showNext = false; Refresh(); }), Form.Radio(L.T("Jusqu'au niveau suivant"), next, false, () => { showNext = true; Refresh(); }))));
        top.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        body.Children.Add(Form.Scroll(grid));
        Body = body;
    }
    protected override bool Accept() { _basis.Int = _basisBox.Value; _inflation.Int = _inflationBox.Value; return true; }
}
