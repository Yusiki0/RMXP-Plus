using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.IO;
using System.Text.Json;

namespace RPGMakerXP.Modern;

public partial class App : Application
{
    private static readonly string[] ThemeColors =
    [
        "E6EDF5", "171E29", "10151E", "FFFFFF", "121923", "8292A7", "E2EAF3",
        "1D2633", "2B3747", "29435F", "4EA1FF", "202B39", "2379D8", "378CE8",
        "73B4FF", "0D1219", "65758A", "1D3557", "8B9AAF", "C5D0DE", "1768C4",
        "17395D", "F0F4F9", "3A485B", "91A0B4", "AAB7C7", "CAD5DF", "3E526C",
        "131A24", "526B88", "344255", "788791", "A7B5C7", "72B7FF", "141B25",
        "347DC5", "D9A95D", "5A91C5", "F4F8FC", "AAB7BF", "77879C", "71C69A",
        "A5B2C2", "354254", "DDE6F0", "60B98A", "D5DFEB", "83BFFF", "C7D2E0",
        "2E3B4E", "1F2A38", "222D3D", "E2E8F0", "1B2430", "253243", "17212D",
        "2B394A", "222D3B", "0A0E14", "8293AA", "536277", "8793A2", "86EFAC",
        "F472B6", "202A37", "34465C", "F1F5F9", "D8B4FE", "7DD3FC", "CBD5E1",
        "FCA5A5", "93C5FD", "FDE047", "080B10", "D9E2EC", "344154", "98A7BA",
        "3A4B61", "283548", "202B3A", "18212D", "DDE7F3", "82AAFF"
    ];

    private static readonly IReadOnlyDictionary<string, string> LightThemeOverrides =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["E6EDF5"] = "202B3A",
            ["171E29"] = "F8FAFC",
            ["10151E"] = "F1F3F6",
            ["121923"] = "F3F5F8",
            ["8292A7"] = "65748A",
            ["E2EAF3"] = "263548",
            ["1D2633"] = "E9EDF2",
            ["2B3747"] = "D7DFE9",
            ["29435F"] = "D9EAFB",
            ["4EA1FF"] = "2467B2",
            ["202B39"] = "E9EEF4",
            ["2379D8"] = "1C66B5",
            ["378CE8"] = "2467B2",
            ["73B4FF"] = "4B8ED0",
            ["0D1219"] = "ECEFF3",
            ["65758A"] = "748196",
            ["1D3557"] = "DCEBFA",
            ["8B9AAF"] = "65748A",
            ["C5D0DE"] = "334155",
            ["17395D"] = "DCEBFA",
            ["F0F4F9"] = "1C2736",
            ["3A485B"] = "C7D0DC",
            ["91A0B4"] = "65748A",
            ["AAB7C7"] = "46566B",
            ["CAD5DF"] = "3B4A5E",
            ["3E526C"] = "A3B3C7",
            ["131A24"] = "F5F6F8",
            ["526B88"] = "7186A0",
            ["344255"] = "B9C5D3",
            ["788791"] = "667788",
            ["A7B5C7"] = "53657B",
            ["72B7FF"] = "2467B2",
            ["141B25"] = "F4F6FA",
            ["347DC5"] = "2467B2",
            ["D9A95D"] = "946200",
            ["5A91C5"] = "4B8ED0",
            ["F4F8FC"] = "263548",
            ["AAB7BF"] = "53657B",
            ["77879C"] = "65748A",
            ["71C69A"] = "16834B",
            ["A5B2C2"] = "53657B",
            ["354254"] = "B9C5D3",
            ["DDE6F0"] = "263548",
            ["60B98A"] = "16834B",
            ["D5DFEB"] = "263548",
            ["83BFFF"] = "2467B2",
            ["C7D2E0"] = "334155",
            ["2E3B4E"] = "B9C5D3",
            ["1F2A38"] = "D7DFE9",
            ["222D3D"] = "B9C5D3",
            ["E2E8F0"] = "263548",
            ["1B2430"] = "F1F4F8",
            ["253243"] = "B9C5D3",
            ["17212D"] = "DDE5EE",
            ["2B394A"] = "DCE3EB",
            ["222D3B"] = "E4E8ED",
            ["0A0E14"] = "0F1720",
            ["8293AA"] = "65748A",
            ["536277"] = "B9C5D3",
            ["8793A2"] = "6B778A",
            ["86EFAC"] = "16834B",
            ["F472B6"] = "C22568",
            ["202A37"] = "E8EEF5",
            ["34465C"] = "C3CEDB",
            ["F1F5F9"] = "202B3A",
            ["D8B4FE"] = "7040A8",
            ["7DD3FC"] = "0077A8",
            ["CBD5E1"] = "E2E8F0",
            ["FCA5A5"] = "B42318",
            ["93C5FD"] = "2467B2",
            ["FDE047"] = "946200",
            ["080B10"] = "F1F3F6",
            ["D9E2EC"] = "263548",
            ["344154"] = "B9C5D3",
            ["98A7BA"] = "65748A",
            ["3A4B61"] = "C7D0DC",
            ["283548"] = "D7DFE9",
            ["202B3A"] = "DDE3EA",
            ["18212D"] = "E8ECF1",
            ["DDE7F3"] = "263548",
            ["82AAFF"] = "2467B2"
        };

    private static readonly IReadOnlyDictionary<string, string> DarkThemeOverrides =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["171E29"] = "0D1420",
            ["10151E"] = "070B12",
            ["121923"] = "090F19",
            ["1D2633"] = "111B29",
            ["2B3747"] = "1C2939",
            ["29435F"] = "182A40",
            ["202B39"] = "111C2A",
            ["0D1219"] = "060B13",
            ["1D3557"] = "142A45",
            ["17395D"] = "142A45",
            ["3A485B"] = "26364A",
            ["3E526C"] = "263A52",
            ["131A24"] = "0A111C",
            ["526B88"] = "344B68",
            ["344255"] = "202F43",
            ["354254"] = "202F43",
            ["2E3B4E"] = "1B293A",
            ["1F2A38"] = "101A28",
            ["222D3D"] = "111C2A",
            ["1B2430"] = "0D1622",
            ["253243"] = "142235",
            ["17212D"] = "0C1521",
            ["2B394A"] = "19283A",
            ["222D3B"] = "111D2B",
            ["0A0E14"] = "050910",
            ["080B10"] = "04070D",
            ["202A37"] = "111C2A",
            ["34465C"] = "1D2D41",
            ["283548"] = "172538",
            ["18212D"] = "0C1521"
        };

    private static readonly string ThemeSettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RPGMakerXP.Modern", "settings.json");

    public bool IsDarkTheme { get; private set; } = true;

    public App()
    {
        InitializeComponent();
        ApplyTheme(LoadThemePreference());
    }

    private static bool LoadThemePreference()
    {
        try
        {
            if (File.Exists(ThemeSettingsPath))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(ThemeSettingsPath));
                if (document.RootElement.TryGetProperty("isDark", out var value) &&
                    value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    return value.GetBoolean();
            }
        }
        catch { /* Une configuration invalide ne doit pas empêcher le démarrage. */ }
        return true;
    }

    public void ApplyTheme(bool isDark)
    {
        IsDarkTheme = isDark;
        foreach (var hex in ThemeColors)
        {
            var colorHex = isDark
                ? DarkThemeOverrides.GetValueOrDefault(hex, hex)
                : LightThemeOverrides.GetValueOrDefault(hex, hex);
            Resources[$"ThemeColor{hex}"] = new SolidColorBrush(ParseColor(colorHex));
        }

        SetBrush("WindowBrush", isDark ? "070B12" : "F1F3F6");
        SetBrush("PanelBrush", isDark ? "0D1420" : "F8FAFC");
        SetBrush("PanelRaisedBrush", isDark ? "111B29" : "E9EDF2");
        SetBrush("PanelInsetBrush", isDark ? "0A111C" : "FFFFFF");
        SetBrush("BorderBrush", isDark ? "1C2939" : "CBD3DD");
        SetBrush("TextBrush", isDark ? "E6EDF5" : "202B3A");
        SetBrush("MutedBrush", isDark ? "8B9AAF" : "65748A");
        SetBrush("AccentBrush", isDark ? "4EA1FF" : "2467B2");
        SetBrush("SelectionBrush", isDark ? "142A45" : "DCEBFA");
        SetBrush("HoverBrush", isDark ? "111C2A" : "E2E7ED");
        SetBrush("ContextMenuHoverBrush", isDark ? "29435F" : "DCE8F5");

        Resources[SystemColors.MenuBrushKey] = new SolidColorBrush(ParseColor(isDark ? "111B29" : "E9EDF2"));
        Resources[SystemColors.MenuTextBrushKey] = new SolidColorBrush(ParseColor(isDark ? "E6EDF5" : "202B3A"));
        Resources[SystemColors.MenuHighlightBrushKey] = new SolidColorBrush(ParseColor(isDark ? "182A40" : "D9EAFB"));
        Resources[SystemColors.HighlightBrushKey] = new SolidColorBrush(ParseColor(isDark ? "142A45" : "DCEBFA"));
        Resources[SystemColors.HighlightTextBrushKey] = new SolidColorBrush(ParseColor(isDark ? "FFFFFF" : "202B3A"));

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeSettingsPath)!);
            File.WriteAllText(ThemeSettingsPath, JsonSerializer.Serialize(new { isDark }));
        }
        catch { /* La préférence reste appliquée à la session même si l'écriture échoue. */ }
    }

    private void SetBrush(string key, string hex) =>
        Resources[key] = new SolidColorBrush(ParseColor(hex));

    private static Color ParseColor(string hex) =>
        Color.FromRgb(
            byte.Parse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
}
