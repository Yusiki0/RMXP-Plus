using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace RPGMakerXP.Modern.Localization;

/// <summary>
/// Textes de l'éditeur. Le français est écrit dans le code et sert de clé ; les autres langues viennent de
/// Localization/&lt;code&gt;.json. Un texte sans traduction reste en français.
/// Les noms saisis par l'utilisateur ne passent jamais par ici.
/// </summary>
public static class L
{
    /// <summary>Langues proposées, chacune écrite dans sa propre langue.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages { get; } = [("fr", "Français"), ("en", "English"), ("es", "Español")];

    private static volatile IReadOnlyDictionary<string, string>? _texts;

    public static string Language { get; private set; } = "fr";
    public static event Action? Changed;

    /// <summary>Langue de Windows si elle est proposée, sinon l'anglais.</summary>
    public static string SystemLanguage =>
        Languages.Select(l => l.Code).FirstOrDefault(c => c == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? "en";

    /// <summary>Change la langue. Une valeur absente ou inconnue suit Windows.</summary>
    public static void Use(string? code)
    {
        if (code == null || Languages.All(l => l.Code != code)) code = SystemLanguage;
        if (code == Language) return;
        _texts = code == "fr" ? null : Load(code);
        Language = code;
        Changed?.Invoke();
    }

    /// <summary>Texte fixe.</summary>
    public static string T(string text) => _texts is { } texts && texts.TryGetValue(text, out var translated) ? translated : text;

    /// <summary>Texte dont la traduction dépend du contexte : « Bas » est une direction ou une position. La clé est « texte@contexte ».</summary>
    public static string T(string text, string context) =>
        _texts is { } texts && texts.TryGetValue($"{text}@{context}", out var translated) ? translated : T(text);

    /// <summary>Texte avec des valeurs : la clé est le modèle, par exemple « Carte {0:D3} créée. ».</summary>
    public static string F(FormattableString text) =>
        string.Format(CultureInfo.CurrentCulture, T(text.Format), text.GetArguments());

    public static IReadOnlyDictionary<string, string> Load(string code)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Localization.{code}.json")
            ?? throw new InvalidOperationException($"Localization.{code}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}
