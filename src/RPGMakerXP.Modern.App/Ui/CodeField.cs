using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Ui;

/// <summary>
/// Éditeur Ruby : une zone de texte ordinaire (annulation, sélection, IME natifs) dont le texte transparent recouvre un
/// calque coloré. Seules les lignes visibles sont analysées et dessinées : un script de milliers de lignes reste fluide.
/// </summary>
public sealed class CodeField : Grid
{
    private static readonly Regex Tokens = new(
        """(?<c>\#.*$)|(?<s>"(?:\\.|[^"\\])*"?|'(?:\\.|[^'\\])*'?)|(?<k>\b(?:BEGIN|END|alias|and|begin|break|case|class|def|defined\?|do|else|elsif|end|ensure|false|for|if|in|module|next|nil|not|or|redo|rescue|retry|return|self|super|then|true|undef|unless|until|when|while|yield)\b)|(?<n>\b\d+(?:\.\d+)?\b)|(?<g>[$@]{1,2}\w+)|(?<y>(?<![:\w]):[A-Za-z_]\w*[?!]?)|(?<t>\b[A-Z]\w*)""",
        RegexOptions.Compiled | RegexOptions.ExplicitCapture);

    private readonly Surface _surface;
    public TextBox Editor { get; }
    public event Action? TextEdited;

    public CodeField(Ref? r = null, bool lineNumbers = true)
    {
        var font = new FontFamily("Consolas");
        Editor = new TextBox
        {
            Text = r?.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) ?? "", AcceptsReturn = true, AcceptsTab = true, FontFamily = font, FontSize = 13, FontWeight = FontWeights.Normal,
            Background = Brushes.Transparent, Foreground = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, TextWrapping = TextWrapping.NoWrap, UndoLimit = 500, IsInactiveSelectionHighlightEnabled = true
        };
        Editor.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        Editor.Template = PlainTemplate();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        _surface = new Surface(Editor, lineNumbers);
        var border = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), ClipToBounds = true };
        border.SetResourceReference(Border.BackgroundProperty, "PanelInsetBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var inner = new Grid();
        inner.Children.Add(_surface);
        Editor.Margin = new Thickness(_surface.Gutter, 4, 0, 0);
        inner.Children.Add(Editor);
        border.Child = inner;
        Children.Add(border);

        Editor.TextChanged += (_, _) =>
        {
            if (r != null) r.Text = Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            _surface.Refresh();
            TextEdited?.Invoke();
        };
        Editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => _surface.InvalidateVisual()));
        Editor.SelectionChanged += (_, _) => _surface.InvalidateVisual();
        Editor.PreviewKeyDown += OnKey;
    }

    /// <summary>Remplace le texte sans déclencher l'événement d'édition (changement de script).</summary>
    public string Code
    {
        get => Editor.Text;
        set { Editor.Text = value; Editor.CaretIndex = 0; Editor.ScrollToHome(); }
    }

    private static ControlTemplate PlainTemplate()
    {
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(FocusableProperty, false);
        return new ControlTemplate(typeof(TextBox)) { VisualTree = host };
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            e.Handled = true;
            Indent(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Reprend l'indentation de la ligne et l'augmente après une ouverture de bloc.
            var line = Editor.GetLineIndexFromCharacterIndex(Editor.CaretIndex);
            var start = Editor.GetCharacterIndexFromLineIndex(line);
            var before = Editor.Text[start..Editor.SelectionStart];
            var indent = Regex.Match(before, "^[ \t]*").Value;
            if (Regex.IsMatch(before.TrimStart(), @"^(?:begin|case|class|def|else|elsif|ensure|for|if|module|rescue|unless|until|when|while)\b") || Regex.IsMatch(before, @"\bdo\s*(?:\|[^|]*\|)?\s*$"))
                indent += "  ";
            e.Handled = true;
            Insert(Environment.NewLine + indent);
        }
    }

    private void Insert(string text)
    {
        var at = Editor.SelectionStart;
        Editor.SelectedText = text;
        Editor.SelectionLength = 0;
        Editor.CaretIndex = at + text.Length;
    }

    private void Indent(bool remove)
    {
        if (Editor.SelectionLength == 0 && !remove) { Insert("  "); return; }
        int first = Editor.GetLineIndexFromCharacterIndex(Editor.SelectionStart), last = Editor.GetLineIndexFromCharacterIndex(Editor.SelectionStart + Editor.SelectionLength);
        var start = Editor.GetCharacterIndexFromLineIndex(first);
        var end = Editor.GetCharacterIndexFromLineIndex(last) + Editor.GetLineLength(last);
        var block = Editor.Text[start..end];
        var edited = remove ? Regex.Replace(block, "(?m)^(?: {1,2}|\t)", "") : Regex.Replace(block, "(?m)^(?=[^\r\n])", "  ");
        Editor.Select(start, end - start);
        Editor.SelectedText = edited;
        Editor.Select(start, edited.TrimEnd('\r', '\n').Length);
    }

    public void GoTo(int index, int length)
    {
        Editor.Focus();
        Editor.Select(index, length);
        Editor.ScrollToLine(Math.Max(0, Editor.GetLineIndexFromCharacterIndex(index)));
    }

    private sealed class Surface : FrameworkElement
    {
        private readonly TextBox _editor;
        private readonly bool _numbers;
        private string[] _lines = [""];
        private readonly Typeface _face = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        public double Gutter => _numbers ? 52 : 8;

        public Surface(TextBox editor, bool numbers)
        {
            _editor = editor;
            _numbers = numbers;
            IsHitTestVisible = false;
            Refresh();
        }
        public void Refresh() { _lines = _editor.Text.Split('\n'); InvalidateVisual(); }

        private Brush Theme(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

        protected override void OnRender(DrawingContext dc)
        {
            // Le calque peut être redessiné avant que la zone de texte ait mis en page son nouveau contenu :
            // dans ce cas on attend, sans interroger des lignes qui n'existent pas encore.
            if (!_editor.IsArrangeValid || _editor.LineCount != _lines.Length || _editor.GetFirstVisibleLineIndex() < 0)
            {
                if (IsVisible) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, InvalidateVisual);
                return;
            }
            var first = _editor.GetFirstVisibleLineIndex();
            var last = _editor.GetLastVisibleLineIndex();
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            Brush text = Theme("TextBrush"), muted = Theme("MutedBrush"), keyword = Theme("ThemeColor82AAFF"), comment = Theme("ThemeColor71C69A"),
                literal = Theme("ThemeColorD9A95D"), number = Theme("ThemeColorF472B6"), variable = Theme("ThemeColorD8B4FE"), constant = Theme("ThemeColor7DD3FC");
            var origin = _editor.TranslatePoint(new Point(), this);
            var current = _editor.GetLineIndexFromCharacterIndex(_editor.CaretIndex);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
            for (var i = Math.Max(0, first); i <= last && i < _lines.Length; i++)
            {
                var start = _editor.GetCharacterIndexFromLineIndex(i);
                var rect = start < 0 ? Rect.Empty : _editor.GetRectFromCharacterIndex(start);
                if (rect.IsEmpty) continue;
                var y = origin.Y + rect.Top;
                if (i == current && _editor.IsKeyboardFocused) dc.DrawRectangle(Theme("HoverBrush"), null, new Rect(0, y, ActualWidth, rect.Height));
                if (_numbers)
                {
                    var label = Format((i + 1).ToString(CultureInfo.InvariantCulture), muted);
                    dc.DrawText(label, new Point(Gutter - 12 - label.Width, y));
                }
                var line = _lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                var formatted = Format(line, text);
                foreach (Match m in Tokens.Matches(line))
                {
                    var brush = m.Groups["c"].Success ? comment : m.Groups["s"].Success ? literal : m.Groups["k"].Success ? keyword : m.Groups["n"].Success ? number
                        : m.Groups["g"].Success ? variable : m.Groups["y"].Success ? literal : constant;
                    formatted.SetForegroundBrush(brush, m.Index, m.Length);
                }
                dc.PushClip(new RectangleGeometry(new Rect(Gutter - 2, 0, Math.Max(0, ActualWidth - Gutter + 2), ActualHeight)));
                dc.DrawText(formatted, new Point(origin.X + rect.Left, y));
                dc.Pop();
            }
            dc.Pop();
            FormattedText Format(string value, Brush brush) => new(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face, _editor.FontSize, brush, null, TextFormattingMode.Display, dpi) { Trimming = TextTrimming.None };
        }
    }
}
