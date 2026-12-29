using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Services;

/// <summary>Accorde le cadre dessiné par Windows (barre de titre, coins) au thème de l'éditeur. Sans effet sur les versions qui ne le permettent pas.</summary>
public static class WindowFrame
{
    private const int UseDarkMode = 20, CornerPreference = 33, BorderColor = 34, CaptionColor = 35, Rounded = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void Apply(Window window, bool isDark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        Set(handle, UseDarkMode, isDark ? 1 : 0);
        if (window.TryFindResource("PanelBrush") is SolidColorBrush panel) Set(handle, CaptionColor, ToColorRef(panel.Color));
        if (window.WindowStyle != WindowStyle.None) return;
        Set(handle, CornerPreference, Rounded);
        if (window.TryFindResource("ControlBorderBrush") is SolidColorBrush border) Set(handle, BorderColor, ToColorRef(border.Color));
    }

    private static void Set(IntPtr handle, int attribute, int value) => _ = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
    private static int ToColorRef(Color c) => c.R | c.G << 8 | c.B << 16;
}
