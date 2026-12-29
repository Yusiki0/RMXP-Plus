using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace RmxpPlus.Localization;

/// <summary>
/// Editor texts. French is written in the code and used as the key; other languages come from
/// Localization/&lt;code&gt;.json. A text without a translation stays in French.
/// Names typed by the user never go through here.
/// </summary>
public static class L
{
    /// <summary>Available languages, each written in its own language.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages { get; } = [("fr", "Français"), ("en", "English"), ("es", "Español")];

    private static volatile IReadOnlyDictionary<string, string>? _texts;

    public static string Language { get; private set; } = "fr";
    public static event Action? Changed;

    /// <summary>Windows language if available, otherwise English.</summary>
    public static string SystemLanguage =>
        Languages.Select(l => l.Code).FirstOrDefault(c => c == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? "en";

    /// <summary>Changes the language. A missing or unknown value follows Windows.</summary>
    public static void Use(string? code)
    {
        if (code == null || Languages.All(l => l.Code != code)) code = SystemLanguage;
        if (code == Language) return;
        _texts = code == "fr" ? null : Load(code);
        Language = code;
        Changed?.Invoke();
    }

    /// <summary>Fixed text.</summary>
    public static string T(string text) => _texts is { } texts && texts.TryGetValue(text, out var translated) ? translated : text;

    /// <summary>Text whose translation depends on the context: "Bas" is a direction or a position. The key is "text@context".</summary>
    public static string T(string text, string context) =>
        _texts is { } texts && texts.TryGetValue($"{text}@{context}", out var translated) ? translated : T(text);

    /// <summary>Text with values: the key is the template, for example "Carte {0:D3} créée.".</summary>
    public static string F(FormattableString text) =>
        string.Format(CultureInfo.CurrentCulture, T(text.Format), text.GetArguments());

    public static IReadOnlyDictionary<string, string> Load(string code)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Localization.{code}.json")
            ?? throw new InvalidOperationException($"Localization.{code}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}
