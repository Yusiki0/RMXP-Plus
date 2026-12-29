using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Champ entier borné : saisie, flèches, molette (avec le focus) et boutons.</summary>
public sealed class NumberBox : Grid
{
    private readonly TextBox _text = new() { TextAlignment = TextAlignment.Right, Padding = new Thickness(6, 4, 22, 4), MinHeight = 28, VerticalContentAlignment = VerticalAlignment.Center };
    private int _value;
    private bool _updating;

    public int Minimum { get; }
    public int Maximum { get; }
    public event Action<int>? ValueChanged;

    public NumberBox(int value, int minimum, int maximum, double width = 84)
    {
        Minimum = minimum;
        Maximum = maximum;
        Width = width;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        _value = value; // une valeur d'origine hors bornes est conservée tant qu'elle n'est pas modifiée
        _text.Text = value.ToString(CultureInfo.InvariantCulture);
        _text.ToolTip = L.F($"De {minimum} à {maximum}");
        Children.Add(_text);

        var buttons = new Grid { Width = 18, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 2, 2) };
        buttons.RowDefinitions.Add(new RowDefinition());
        buttons.RowDefinitions.Add(new RowDefinition());
        buttons.Children.Add(Spin("M 0,4 L 4,0 L 8,4", 1, 0));
        buttons.Children.Add(Spin("M 0,0 L 4,4 L 8,0", -1, 1));
        Children.Add(buttons);

        _text.TextChanged += (_, _) =>
        {
            if (!_updating && int.TryParse(_text.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var typed) && typed >= Minimum && typed <= Maximum)
                Assign(typed, false);
        };
        _text.LostKeyboardFocus += (_, _) => Normalize();
        _text.GotKeyboardFocus += (_, _) => _text.SelectAll();
        _text.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Up or Key.Down) { Step(e.Key == Key.Up ? 1 : -1); e.Handled = true; }
        };
        _text.PreviewMouseWheel += (_, e) =>
        {
            if (!_text.IsKeyboardFocused) return;
            Step(Math.Sign(e.Delta));
            e.Handled = true;
        };
    }

    public int Value { get => _value; set => Assign(value, true); }

    private void Normalize()
    {
        if (int.TryParse(_text.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var typed) && typed != _value)
            Assign(Math.Clamp(typed, Minimum, Maximum), true);
        else Show();
    }

    private void Step(int direction)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        Assign(Math.Clamp(_value + direction * step, Minimum, Maximum), true);
        _text.SelectAll();
    }

    private void Assign(int value, bool show)
    {
        var changed = _value != value;
        _value = value;
        if (show) Show();
        if (changed) ValueChanged?.Invoke(value);
    }

    private void Show()
    {
        _updating = true;
        _text.Text = _value.ToString(CultureInfo.InvariantCulture);
        _updating = false;
    }

    private RepeatButton Spin(string path, int direction, int row)
    {
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(path), StrokeThickness = 1.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "MutedBrush");
        var template = new ControlTemplate(typeof(RepeatButton));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = border;
        var button = new RepeatButton { Content = icon, Template = template, IsTabStop = false, Delay = 350, Interval = 45 };
        button.Click += (_, _) => Step(direction);
        SetRow(button, row);
        return button;
    }
}
