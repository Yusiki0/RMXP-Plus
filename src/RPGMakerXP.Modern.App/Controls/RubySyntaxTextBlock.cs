using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Controls;

public sealed class RubySyntaxTextBlock : TextBlock
{
    private static readonly Regex Tokens = new(
        @"(?<comment>\#[^\r\n]*)|(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<symbol>:[a-zA-Z_]\w*[!?=]?)|(?<global>\$[a-zA-Z_]\w*)|(?<keyword>\b(?:BEGIN|END|alias|and|begin|break|case|class|def|defined\?|do|else|elsif|end|ensure|false|for|if|in|module|next|nil|not|or|redo|rescue|retry|return|self|super|then|true|undef|unless|until|when|while|yield)\b)|(?<gameMethod>\bchoice\b)|(?<constant>\b[A-Z][A-Za-z0-9_]*\b)|(?<number>\b\d+(?:\.\d+)?\b)|(?<operator>==|!=|<=|>=|=>|\+|-|\*|\/|%|=|<|>|\.)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static readonly DependencyProperty CodeProperty = DependencyProperty.Register(
        nameof(Code),
        typeof(string),
        typeof(RubySyntaxTextBlock),
        new FrameworkPropertyMetadata(string.Empty, OnCodeChanged));

    public string Code
    {
        get => (string)GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }

    private static void OnCodeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RubySyntaxTextBlock textBlock)
            textBlock.UpdateInlines((string?)e.NewValue ?? string.Empty);
    }

    private void UpdateInlines(string code)
    {
        Inlines.Clear();
        var position = 0;

        foreach (Match match in Tokens.Matches(code))
        {
            if (match.Index > position)
                Inlines.Add(new Run(code[position..match.Index]));

            var brush = match.Groups["comment"].Success ? Brush("#7F8C98")
                : match.Groups["string"].Success ? Brush("#AFC19F")
                : match.Groups["symbol"].Success ? Brush("#C4AA80")
                : match.Groups["global"].Success ? Brush("#8FB8C4")
                : match.Groups["keyword"].Success ? Brush("#B6A5C9")
                : match.Groups["gameMethod"].Success ? Brush("#93B4C4")
                : match.Groups["constant"].Success ? Brush("#98AFC9")
                : match.Groups["number"].Success ? Brush("#C99785")
                : Brush("#D2DAE3");

            Inlines.Add(new Run(match.Value) { Foreground = brush });
            position = match.Index + match.Length;
        }

        if (position < code.Length)
            Inlines.Add(new Run(code[position..]));
    }

    private static Brush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
