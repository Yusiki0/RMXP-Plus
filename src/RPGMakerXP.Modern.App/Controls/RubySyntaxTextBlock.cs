using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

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

            // Mêmes couleurs que l'éditeur de scripts, dans les deux thèmes.
            var color = match.Groups["comment"].Success ? "ThemeColor71C69A"
                : match.Groups["string"].Success ? "ThemeColorD9A95D"
                : match.Groups["symbol"].Success ? "ThemeColorD9A95D"
                : match.Groups["global"].Success ? "ThemeColorD8B4FE"
                : match.Groups["keyword"].Success ? "ThemeColor82AAFF"
                : match.Groups["gameMethod"].Success ? "ThemeColor7DD3FC"
                : match.Groups["constant"].Success ? "ThemeColor7DD3FC"
                : match.Groups["number"].Success ? "ThemeColorF472B6"
                : "TextBrush";

            var run = new Run(match.Value);
            run.SetResourceReference(TextElement.ForegroundProperty, color);
            Inlines.Add(run);
            position = match.Index + match.Length;
        }

        if (position < code.Length)
            Inlines.Add(new Run(code[position..]));
    }
}
