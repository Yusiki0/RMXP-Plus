using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RPGMakerXP.Modern;

public partial class App : Application
{
    /// <summary>Nuances « ThemeColorXXXXXX » : valeur en mode sombre, puis en mode clair. Les fonds et les bordures sont des gris neutres.</summary>
    private static readonly Dictionary<string, (string Dark, string Light)> ThemeColors = new()
    {
        ["E6EDF5"] = ("F2F2F2", "1E1E1E"),
        ["FFFFFF"] = ("FFFFFF", "FFFFFF"),
        ["E2EAF3"] = ("F2F2F2", "1E1E1E"),
        ["F0F4F9"] = ("F7F7F7", "1E1E1E"),
        ["D5DFEB"] = ("E6E6E6", "2C2C2C"),
        ["DDE6F0"] = ("E6E6E6", "2C2C2C"),
        ["E2E8F0"] = ("E6E6E6", "2C2C2C"),
        ["F4F8FC"] = ("FFFFFF", "FFFFFF"),
        ["C5D0DE"] = ("CFCFCF", "3D3D3D"),
        ["C7D2E0"] = ("CFCFCF", "3D3D3D"),
        ["CAD5DF"] = ("DADADA", "333333"),
        ["CBD5E1"] = ("CFCFCF", "3D3D3D"),
        ["AAB7C7"] = ("B3B3B3", "595959"),
        ["AAB7BF"] = ("B3B3B3", "595959"),
        ["A7B5C7"] = ("B3B3B3", "595959"),
        ["A5B2C2"] = ("B3B3B3", "595959"),
        ["91A0B4"] = ("A8A8A8", "666666"),
        ["8292A7"] = ("A8A8A8", "666666"),
        ["788791"] = ("A8A8A8", "666666"),
        ["65758A"] = ("8F8F8F", "757575"),
        ["10151E"] = ("1E1E1E", "F5F5F5"),
        ["0D1219"] = ("191919", "E9E9E9"),
        ["0A0E14"] = ("191919", "F5F5F5"),
        ["171E29"] = ("262626", "FFFFFF"),
        ["121923"] = ("262626", "FFFFFF"),
        ["141B25"] = ("262626", "FFFFFF"),
        ["202B39"] = ("333333", "F0F0F0"),
        ["202A37"] = ("333333", "F0F0F0"),
        ["222D3B"] = ("363636", "F0F0F0"),
        ["222D3D"] = ("4A4A4A", "D4D4D4"),
        ["17212D"] = ("2B2B2B", "F5F5F5"),
        ["2B394A"] = ("404040", "E6E6E6"),
        ["2B3747"] = ("383838", "E4E4E4"),
        ["344255"] = ("404040", "DCDCDC"),
        ["3E526C"] = ("5C5C5C", "BDBDBD"),
        ["34465C"] = ("444444", "DEDEDE"),
        ["526B88"] = ("666666", "B3B3B3"),
        ["536277"] = ("525252", "C4C4C4"),
        ["8293AA"] = ("757575", "9E9E9E"),
        ["17395D"] = ("24405E", "E0EFFE"),
        ["29435F"] = ("2C4E72", "D2E7FD"),
        ["1768C4"] = ("0B72CF", "0B72CF"),
        ["2379D8"] = ("1B82DF", "0A65B8"),
        ["378CE8"] = ("1B82DF", "0B72CF"),
        ["347DC5"] = ("4DA3FF", "0B6BC4"),
        ["4EA1FF"] = ("4DA3FF", "0B6BC4"),
        ["5A91C5"] = ("4DA3FF", "0B6BC4"),
        ["72B7FF"] = ("72B7FF", "0B6BC4"),
        ["73B4FF"] = ("73B4FF", "0B6BC4"),
        ["83BFFF"] = ("83BFFF", "0B6BC4"),
        ["82AAFF"] = ("82AAFF", "2467B2"),
        ["93C5FD"] = ("93C5FD", "2467B2"),
        ["7DD3FC"] = ("7DD3FC", "0077A8"),
        ["D9A95D"] = ("E0B068", "8A5A00"),
        ["FDE047"] = ("F0D264", "856000"),
        ["60B98A"] = ("71C69A", "14794A"),
        ["71C69A"] = ("71C69A", "14794A"),
        ["86EFAC"] = ("86EFAC", "14794A"),
        ["FCA5A5"] = ("FCA5A5", "B42318"),
        ["F472B6"] = ("F48DC2", "B81F60"),
        ["D8B4FE"] = ("D3B3FB", "7040A8"),
    };

    private static readonly (string Key, string Dark, string Light)[] ThemeBrushes =
    [
        ("WindowBrush", "1E1E1E", "F5F5F5"),
        ("PanelBrush", "262626", "FFFFFF"),
        ("PanelRaisedBrush", "2E2E2E", "FFFFFF"),
        ("PanelInsetBrush", "202020", "FAFAFA"),
        ("FieldBrush", "333333", "F2F2F2"),
        ("FieldBorderBrush", "3D3D3D", "E0E0E0"),
        ("ControlBorderBrush", "6E6E6E", "A3A3A3"),
        ("BorderBrush", "383838", "E4E4E4"),
        ("TextBrush", "F2F2F2", "1E1E1E"),
        ("MutedBrush", "A8A8A8", "666666"),
        ("AccentBrush", "4DA3FF", "0B6BC4"),
        ("PrimaryBrush", "0B72CF", "0B72CF"),
        ("PrimaryHoverBrush", "1B82DF", "0A65B8"),
        ("SelectionBrush", "24405E", "E0EFFE"),
        ("HoverBrush", "333333", "F0F0F0"),
        ("ContextMenuHoverBrush", "3D3D3D", "F0F0F0")
    ];

    public bool IsDarkTheme { get; private set; } = true;

    public App()
    {
        InitializeComponent();
        // La barre de titre de chaque fenêtre suit le thème de l'éditeur.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) => Services.WindowFrame.Apply((Window)sender, IsDarkTheme)));
        // Les menus de Windows et les messages de .NET suivent aussi la langue choisie.
        var system = L.SystemLanguage;
        L.Changed += () => CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(L.Language);
        L.Use(Services.UserSettings.Current.Language ?? system);
        ApplyTheme(Services.UserSettings.Current.IsDark);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Services.SoundPlayer.Cleanup();
        base.OnExit(e);
    }

    public void ApplyTheme(bool isDark)
    {
        IsDarkTheme = isDark;
        foreach (var (key, color) in ThemeColors) SetBrush($"ThemeColor{key}", isDark ? color.Dark : color.Light);
        foreach (var (key, dark, light) in ThemeBrushes) SetBrush(key, isDark ? dark : light);

        SetBrush(SystemColors.MenuBrushKey, isDark ? "2E2E2E" : "FFFFFF");
        SetBrush(SystemColors.MenuTextBrushKey, isDark ? "F2F2F2" : "1E1E1E");
        SetBrush(SystemColors.MenuHighlightBrushKey, isDark ? "3D3D3D" : "F0F0F0");
        SetBrush(SystemColors.HighlightBrushKey, isDark ? "24405E" : "E0EFFE");
        SetBrush(SystemColors.HighlightTextBrushKey, isDark ? "FFFFFF" : "1E1E1E");
        foreach (Window window in Windows) Services.WindowFrame.Apply(window, isDark);
    }

    private void SetBrush(object key, string hex) =>
        Resources[key] = new SolidColorBrush(ParseColor(hex));

    private static Color ParseColor(string hex) =>
        Color.FromRgb(
            byte.Parse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
}
