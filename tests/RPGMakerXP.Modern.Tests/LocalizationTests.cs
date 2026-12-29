using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Localization;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

/// <summary>La langue est globale : ces tests ne doivent pas tourner en même temps que ceux qui vérifient des textes français.</summary>
[CollectionDefinition("Langue", DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection("Langue")]
public sealed class LocalizationTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    public void EveryTextOfTheSourceCodeIsTranslated(string language)
    {
        var texts = L.Load(language);
        var keys = SourceKeys().ToHashSet();
        Assert.True(keys.Count > 1000, $"{keys.Count} textes trouvés : la lecture du code a échoué.");
        Assert.Empty(keys.Where(k => !texts.ContainsKey(k)));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    public void TranslationsKeepTheInsertedValues(string language)
    {
        static string Values(string text) => string.Join(" ", Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Order());
        Assert.Empty(L.Load(language).Where(t => t.Value.Trim().Length == 0 || Values(t.Key) != Values(t.Value)).Select(t => t.Key));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    public void EveryCommandNameIsTranslated(string language)
    {
        var texts = L.Load(language);
        Assert.Empty(EventCommandRegistry.Supported.SelectMany(d => new[] { d.FrenchName, d.Category }).Concat(CommandSummary.MoveCommandNames.Values).Where(k => !texts.ContainsKey(k)));
    }

    [Fact]
    public void ChangingTheLanguageAppliesAtOnceAndLeavesProjectTextsAlone()
    {
        try
        {
            L.Use("en");
            Assert.Equal(("Cancel", "Down", "Bottom", "Map 007 created."), (L.T("Annuler"), L.T("Bas"), L.T("Bas", "position"), L.F($"Carte {7:D3} créée.")));
            Assert.Equal("Show Text", EventCommandRegistry.Supported.Single(d => d.Code == 101).Name);
            Assert.Contains("Annuler", CommandSummary.Describe(119, new RubyArray { Elements = { new RubyString("Annuler") } }, null) ?? "Annuler");
            L.Use("es");
            Assert.Equal("Cancelar", L.T("Annuler"));
        }
        finally { L.Use("fr"); }
        Assert.Equal(("Annuler", "Bas"), (L.T("Annuler"), L.T("Bas", "position")));
    }

    private static IEnumerable<string> SourceKeys([CallerFilePath] string file = "")
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src"));
        foreach (var path in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories).Where(p => !p.Contains(@"\obj\") && !p.Contains(@"\bin\")))
        {
            if (path.EndsWith(".xaml"))
                foreach (Match m in Regex.Matches(File.ReadAllText(path), @"\{l:T '((?:\\'|[^'])*)'\}")) yield return m.Groups[1].Value.Replace("\\'", "'");
            if (!path.EndsWith(".cs")) continue;
            var code = File.ReadAllText(path);
            foreach (Match m in Regex.Matches(code, """L\.T\("((?:\\.|[^"\\])*)"(?:, "(\w+)")?\)"""))
                yield return Regex.Unescape(m.Groups[1].Value) + (m.Groups[2].Success ? "@" + m.Groups[2].Value : "");
            foreach (Match m in Regex.Matches(code, """L\.F\(\$"(?!")""")) yield return Template(code, m.Index + m.Length);
        }
    }

    /// <summary>Modèle d'une chaîne interpolée, avec ses valeurs numérotées comme le fait le compilateur.</summary>
    private static string Template(string code, int i)
    {
        var text = new StringBuilder();
        for (var value = 0; code[i] != '"'; i++)
        {
            if (code[i] == '\\') { text.Append(code[i]).Append(code[++i]); continue; }
            if (code[i] != '{') { text.Append(code[i]); continue; }
            var (start, format) = (i, -1);
            for (var depth = 0; ; i++)
            {
                if (code[i] == '"') { var close = SkipString(code, i); i = close; continue; }
                if (code[i] is '{' or '(' or '[') depth++;
                if (code[i] is '}' or ')' or ']' && --depth == 0) break;
                if (depth == 1 && format < 0 && code[i] is ':' or ',' && depth == 1 && format < 0) format = i;
            }
            text.Append('{').Append(value++).Append(format < 0 ? "" : code[format..i]).Append('}');
        }
        return Regex.Unescape(text.ToString());
    }

    private static int SkipString(string code, int i)
    {
        var interpolated = code[i - 1] == '$';
        for (i++; code[i] != '"'; i++)
        {
            if (code[i] == '\\') { i++; continue; }
            if (!interpolated || code[i] != '{') continue;
            for (var depth = 0; ; i++)
            {
                if (code[i] == '"') { i = SkipString(code, i); continue; }
                if (code[i] == '{') depth++;
                if (code[i] == '}' && --depth == 0) break;
            }
        }
        return i;
    }
}
