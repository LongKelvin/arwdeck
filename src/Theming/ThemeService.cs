using System.Windows;
using System.Windows.Media;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace A6400MediaManager.Theming;

/// <summary>
/// "Safelight" theme: graphite darkroom surfaces with one accent. Resolves System / Light / Dark and the
/// accent (Windows accent or a preset), then updates, live, in every window:
///  - WPF's Fluent control theme (menus, combo boxes, scrollbars, text boxes) via Application.ThemeMode,
///  - the app's own colour tokens (DynamicResource brushes: Bg, Chrome, Raised, Line, Text, Muted, Accent…),
///  - FluentDialogs (dialogs, progress, toasts),
///  - each window's native frame (dark mode attribute) through <see cref="Changed"/>.
/// </summary>
public static class ThemeService
{
    public const string DefaultAccent = "#E8A33D"; // safelight amber

    public static readonly (string Name, string Hex)[] Presets =
    {
        ("Safelight amber", DefaultAccent), ("Blue", "#4C8DFF"), ("Green", "#3FB97A"), ("Rose", "#E06C9F"), ("Slate", "#9AA4B2"),
    };

    public static bool IsDark { get; private set; } = true;
    public static Color Accent { get; private set; }
    public static event Action? Changed;

    public static void Initialize()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
                Application.Current?.Dispatcher.BeginInvoke(Apply);
        };
        Apply();
    }

    /// <summary>Re-reads <see cref="AppSettings.Current"/> and Windows, and restyles everything.</summary>
    public static void Apply()
    {
        var s = AppSettings.Current;
        IsDark = s.Theme switch { AppTheme.Light => false, AppTheme.Dark => true, _ => !WindowsUsesLightTheme() };

        var baseAccent = s.UseWindowsAccent ? (WindowsAccent() ?? Parse(DefaultAccent)) : Parse(s.Accent);
        // Light surfaces need a deeper accent for text/borders to keep 4.5:1 contrast.
        Accent = IsDark ? baseAccent : Darken(baseAccent, s.UseWindowsAccent || s.Accent != DefaultAccent ? 0.12 : 0.22);

        var app = Application.Current;
#pragma warning disable WPF0001 // Fluent ThemeMode is marked experimental
        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var r = app.Resources;

        // ---- the app's own tokens (design "Safelight")
        var t = IsDark
            ? new Dictionary<string, string>
            {
                ["Bg"] = "#111214", ["Chrome"] = "#16171A", ["Raised"] = "#1E1F23", ["Sunken"] = "#0C0D0F", ["Line"] = "#2A2C31",
                ["Text"] = "#ECECEE", ["Muted"] = "#9A9DA5", ["Hover"] = "#24262B", ["Tile"] = "#1A1B1F", ["Thumb"] = "#0E0F12",
                ["Danger"] = "#FF8A80", ["DangerLine"] = "#5A2A28", ["Notice"] = "#2A2214", ["Overlay"] = "#CC0E0F12",
            }
            : new Dictionary<string, string>
            {
                ["Bg"] = "#F7F7F5", ["Chrome"] = "#EFEFEC", ["Raised"] = "#FFFFFF", ["Sunken"] = "#E9E9E6", ["Line"] = "#DCDCD8",
                ["Text"] = "#17181A", ["Muted"] = "#5C5F66", ["Hover"] = "#E6E6E2", ["Tile"] = "#FFFFFF", ["Thumb"] = "#E4E4E0",
                ["Danger"] = "#B3261E", ["DangerLine"] = "#E7B4AE", ["Notice"] = "#FBEFD9", ["Overlay"] = "#CCF7F7F5",
            };
        foreach (var (k, hex) in t) Set(r, k, Parse(hex));
        Set(r, "Accent", Accent);
        Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)0x33 : (byte)0x26, Accent.R, Accent.G, Accent.B));
        // text on accent fills: whichever of near-black / white has the higher contrast
        var ink = Parse("#1A1205");
        double la = Luminance(Accent), cw = 1.05 / (la + 0.05), cb = (la + 0.05) / (Luminance(ink) + 0.05);
        Set(r, "OnAccent", cb >= cw ? ink : Colors.White);

        // ---- WPF Fluent controls use the same accent
        r["SystemAccentColor"] = Accent;
        r["SystemAccentColorLight1"] = Lighten(Accent, 0.15); r["SystemAccentColorLight2"] = Lighten(Accent, 0.3); r["SystemAccentColorLight3"] = Lighten(Accent, 0.45);
        r["SystemAccentColorDark1"] = Darken(Accent, 0.15); r["SystemAccentColorDark2"] = Darken(Accent, 0.3); r["SystemAccentColorDark3"] = Darken(Accent, 0.45);

        // ---- FluentDialogs
        try
        {
            var dialogs = App.Services.GetRequiredService<IFluentDialogThemeService>();
            dialogs.ApplyPreset(IsDark ? MessageBoxTheme.Dark : MessageBoxTheme.Light);
            dialogs.SetAccentColor(Accent);
        }
        catch { /* dialogs fall back to their own theme */ }

        Changed?.Invoke();
    }

    static void Set(ResourceDictionary r, string key, Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        r[key + "Brush"] = b;
        r[key + "Color"] = c;
    }

    // ------------------------------------------------------------ Windows settings

    public static bool WindowsUsesLightTheme()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 1;
        }
        catch { return false; }
    }

    public static Color? WindowsAccent()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (k?.GetValue("AccentColor") is int abgr)
                return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------ colour helpers

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    static double Luminance(Color c)
    {
        static double L(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    static Color Darken(Color c, double k) => Color.FromRgb((byte)(c.R * (1 - k)), (byte)(c.G * (1 - k)), (byte)(c.B * (1 - k)));
    static Color Lighten(Color c, double k) => Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
}
