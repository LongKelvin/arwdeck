using System.Windows;
using System.Windows.Media;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using Microsoft.Win32;

namespace SonyMediaManager.Theming;

/// <summary>
/// "Safelight" theme, v2 ("contact sheet"). Principles, so the UI never competes with the photos:
///  - surfaces are true neutral greys (R=G=B): a tinted surround shifts how colour in a photo is judged;
///  - the dark theme is a dark grey, not near-black (black surrounds exaggerate contrast/saturation),
///    the light theme is a mid-light print grey, not white (no glare around thumbnails);
///  - warmth lives only in the ink (text), like print on paper;
///  - the accent is rare: selection, focus, slider thumbs. The primary button is inverse neutral ink.
/// Resolves System / Light / Dark and the accent (Windows accent or a preset), then updates, live, in every window:
/// WPF's Fluent controls, the app's colour tokens (DynamicResource brushes), FluentDialogs and the native frame.
/// </summary>
public static class ThemeService
{
    public const string DefaultAccent = AppSettings.DefaultAccent; // darkroom safelight amber (OC filter), muted

    /// <summary>Named after photographic processes; all muted so they sit next to photos.</summary>
    public static readonly (string Name, string Hex)[] Presets =
    {
        ("Safelight", DefaultAccent), ("Cyanotype", "#5E8DB5"), ("Darkroom red", "#C4574B"), ("Verdigris", "#5F9C8A"), ("Silver", "#A8A49C"),
    };

    /// <summary>v1 preset colours, mapped to their v2 counterparts so saved settings follow the new palette.</summary>
    static readonly Dictionary<string, string> LegacyAccents = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#E8A33D"] = DefaultAccent, ["#4C8DFF"] = "#5E8DB5", ["#3FB97A"] = "#5F9C8A", ["#E06C9F"] = "#C4574B", ["#9AA4B2"] = "#A8A49C",
    };

    public static bool IsDark { get; private set; } = true;
    public static Color Accent { get; private set; }
    public static event Action? Changed;

    // Theme tokens. Keep in sync with SettingsWindow's theme swatches.
    public static readonly IReadOnlyDictionary<string, string> DarkTokens = new Dictionary<string, string>
    {
        ["Bg"] = "#1B1B1B", ["Chrome"] = "#151515", ["Raised"] = "#282828", ["Sunken"] = "#222222", ["Line"] = "#313131",
        ["Text"] = "#E9E6E1", ["Muted"] = "#9B978F", ["Hover"] = "#242424", ["Tile"] = "#1B1B1B", ["Thumb"] = "#121212",
        ["Danger"] = "#E58A7B", ["DangerLine"] = "#5C2F28", ["Notice"] = "#2C2822", ["Overlay"] = "#D91B1B1B",
        ["Ok"] = "#8DB282", ["BadgeRaw"] = "#E6C27A", ["BadgeJpg"] = "#F2F0EC", ["BadgeVideo"] = "#A9C3D6",
    };
    public static readonly IReadOnlyDictionary<string, string> LightTokens = new Dictionary<string, string>
    {
        ["Bg"] = "#EBEBEB", ["Chrome"] = "#E2E2E2", ["Raised"] = "#F6F6F6", ["Sunken"] = "#D9D9D9", ["Line"] = "#CDCDCD",
        ["Text"] = "#1E1C19", ["Muted"] = "#62605B", ["Hover"] = "#DEDEDE", ["Tile"] = "#EBEBEB", ["Thumb"] = "#D4D4D4",
        ["Danger"] = "#A33A2C", ["DangerLine"] = "#DDB3AB", ["Notice"] = "#E6DFD0", ["Overlay"] = "#E6EBEBEB",
        ["Ok"] = "#4F7A45", ["BadgeRaw"] = "#E6C27A", ["BadgeJpg"] = "#F2F0EC", ["BadgeVideo"] = "#A9C3D6",
    };

    static ISettingsStore _settings = null!;
    static IFluentDialogThemeService? _dialogTheme;

    public static void Initialize(ISettingsStore settings, IFluentDialogThemeService dialogTheme)
    {
        _settings = settings;
        _dialogTheme = dialogTheme;
        var s = settings.Current;
        if (LegacyAccents.TryGetValue(s.Accent, out var mapped)) s.Accent = mapped;
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
                Application.Current?.Dispatcher.BeginInvoke(Apply);
        };
        Apply();
    }

    /// <summary>Title-bar sun/moon button: switch to the opposite of what is showing and remember it.</summary>
    public static void ToggleLightDark()
    {
        _settings.Current.Theme = IsDark ? AppTheme.Light : AppTheme.Dark;
        _settings.Save();
        Apply();
    }

    /// <summary>Re-reads the saved settings and Windows, and restyles everything.</summary>
    public static void Apply()
    {
        var s = _settings.Current;
        IsDark = s.Theme switch { AppTheme.Light => false, AppTheme.Dark => true, _ => !WindowsUsesLightTheme() };
        var t = IsDark ? DarkTokens : LightTokens;
        var bg = Parse(t["Bg"]);

        // The accent is also used as text ("Add .cube"), focus and selection rings: keep it at >= 4.5:1 against the
        // background (WCAG AA text) by darkening (light theme) or lightening (dark theme) as needed.
        var accent = s.UseWindowsAccent ? (WindowsAccent() ?? Parse(DefaultAccent)) : Parse(s.Accent);
        for (int i = 0; i < 20 && Contrast(accent, bg) < 4.5; i++) accent = IsDark ? Lighten(accent, 0.06) : Darken(accent, 0.06);
        Accent = accent;

        var app = Application.Current;
#pragma warning disable WPF0001 // Fluent ThemeMode is marked experimental
        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var r = app.Resources;

        foreach (var (k, hex) in t) Set(r, k, Parse(hex));
        Set(r, "Accent", Accent);
        Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)0x2A : (byte)0x22, Accent.R, Accent.G, Accent.B));
        // text on accent fills: whichever of ink / white has the higher contrast
        var ink = Parse("#1A1712");
        Set(r, "OnAccent", Contrast(Accent, ink) >= Contrast(Accent, Colors.White) ? ink : Colors.White);
        // primary action = inverse ink, not accent: one quiet, unmistakable button per screen
        Set(r, "Primary", Parse(t["Text"]));
        Set(r, "OnPrimary", bg);

        // ---- WPF Fluent controls use the same accent
        r["SystemAccentColor"] = Accent;
        r["SystemAccentColorLight1"] = Lighten(Accent, 0.15); r["SystemAccentColorLight2"] = Lighten(Accent, 0.3); r["SystemAccentColorLight3"] = Lighten(Accent, 0.45);
        r["SystemAccentColorDark1"] = Darken(Accent, 0.15); r["SystemAccentColorDark2"] = Darken(Accent, 0.3); r["SystemAccentColorDark3"] = Darken(Accent, 0.45);

        // ---- FluentDialogs
        try
        {
            _dialogTheme?.ApplyPreset(IsDark ? MessageBoxTheme.Dark : MessageBoxTheme.Light);
            _dialogTheme?.SetAccentColor(Accent);
        }
        catch { /* dialogs fall back to their own theme */ }

        Changed?.Invoke();
    }

    static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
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
