using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace StlBibliotek;

internal static class ThemePalette
{
    private static readonly string[] Keys =
    [
        "Canvas", "Surface", "Text", "Muted", "Stroke", "Raised", "Accent", "OnAccent",
        "Selected", "SelectedInactive", "ViewSelected", "PrintedFill", "PrintedText",
        "MissingFill", "MissingText", "Splitter", "ModelBackground"
    ];

    private static readonly string[] White =
    [
        "#F1F4F8", "#FFFFFF", "#172740", "#4F6079", "#CBD5E1", "#EEF2F7", "#2059AD", "#FFFFFF",
        "#D6E6FC", "#E4EEFC", "#17478D", "#DDF2E5", "#19613C", "#FCEBDD", "#864315", "#A6B5C8", "#202B3A"
    ];

    private static readonly string[] Black =
    [
        "#101114", "#1B1D22", "#F0F2F5", "#B3BDC9", "#3D4653", "#262932", "#74AFF8", "#101827",
        "#284670", "#29394E", "#B3D7FF", "#1E4134", "#A4E9C5", "#523524", "#FFD2A8", "#64758D", "#141922"
    ];

    private static readonly string[] Slate =
    [
        "#1B2A38", "#253646", "#F0F6FA", "#B8CCDC", "#486175", "#304657", "#90DDDE", "#14282E",
        "#315B6E", "#304D5D", "#A5E6E9", "#245047", "#B1F1D6", "#59452E", "#FFDFB4", "#7399AB", "#182B3B"
    ];

    public static void ApplyTitleBar(Window window, AppTheme theme)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) return;

        const int immersiveDarkMode = 20;
        int enabled = theme == AppTheme.White ? 0 : 1;
        DwmSetWindowAttribute(handle, immersiveDarkMode, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void Apply(ResourceDictionary resources, AppTheme theme)
    {
        var colors = theme switch { AppTheme.Black => Black, AppTheme.Slate => Slate, _ => White };
        for (int i = 0; i < Keys.Length; i++)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
            brush.Freeze();
            resources[Keys[i]] = brush;
        }

        resources[SystemColors.HighlightBrushKey] = resources["Selected"];
        resources[SystemColors.HighlightTextBrushKey] = resources["Text"];
        resources[SystemColors.InactiveSelectionHighlightBrushKey] = resources["SelectedInactive"];
        resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = resources["Text"];
        resources[SystemColors.WindowBrushKey] = resources["Surface"];
        resources[SystemColors.WindowTextBrushKey] = resources["Text"];
        resources[SystemColors.ControlBrushKey] = resources["Raised"];
        resources[SystemColors.ControlTextBrushKey] = resources["Text"];
    }
}