using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace ArwDeck.Theming;

/// <summary>
/// "Safelight" theme (same tokens and rules as the WPF app's ThemeService): neutral grey surfaces, warmth only in the ink,
/// a rare accent kept at 4.5:1 against the background. Follows the OS light/dark mode and accent colour live (Linux portals,
/// macOS, Windows) through Avalonia's platform settings. Every colour is an app resource "{Name}Brush" / "{Name}Color".
/// </summary>
public static class ThemeService
{
    public const string DefaultAccent = AppSettings.DefaultAccent;

    public static readonly (string Name, string Hex)[] Presets =
    {
        ("Safelight", DefaultAccent), ("Cyanotype", "#5E8DB5"), ("Darkroom red", "#C4574B"), ("Verdigris", "#5F9C8A"), ("Silver", "#A8A49C"),
    };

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

    public static bool IsDark { get; private set; } = true;
    public static Color Accent { get; private set; }
    public static event Action? Changed;

    static ISettingsStore _settings = null!;

    public static void Initialize(ISettingsStore settings)
    {
        _settings = settings;
        if (Application.Current?.PlatformSettings is { } ps)
            ps.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(Apply);
        Apply();
    }

    public static void ToggleLightDark()
    {
        _settings.Current.Theme = IsDark ? AppTheme.Light : AppTheme.Dark;
        _settings.Save();
        Apply();
    }

    static PlatformColorValues? Platform => Application.Current?.PlatformSettings?.GetColorValues();

    public static void Apply()
    {
        var app = Application.Current!;
        var s = _settings.Current;
        IsDark = s.Theme switch { AppTheme.Light => false, AppTheme.Dark => true, _ => Platform?.ThemeVariant != PlatformThemeVariant.Light };
        var t = IsDark ? DarkTokens : LightTokens;
        var bg = Parse(t["Bg"]);

        var accent = s.UseWindowsAccent ? (Platform is { } p && p.AccentColor1.A > 0 ? p.AccentColor1 : Parse(DefaultAccent)) : Parse(s.Accent);
        for (int i = 0; i < 20 && Contrast(accent, bg) < 4.5; i++) accent = IsDark ? Lighten(accent, 0.06) : Darken(accent, 0.06);
        Accent = accent;

        app.RequestedThemeVariant = IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var r = app.Resources;
        foreach (var (k, hex) in t) Set(r, k, Parse(hex));
        Set(r, "Accent", Accent);
        Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)0x2A : (byte)0x22, Accent.R, Accent.G, Accent.B));
        var ink = Parse("#1A1712");
        Set(r, "OnAccent", Contrast(Accent, ink) >= Contrast(Accent, Colors.White) ? ink : Colors.White);
        Set(r, "Primary", Parse(t["Text"]));
        Set(r, "OnPrimary", bg);

        // Fluent controls (sliders, check boxes, focus) pick the same accent
        r["SystemAccentColor"] = Accent;
        r["SystemAccentColorLight1"] = Lighten(Accent, 0.15); r["SystemAccentColorLight2"] = Lighten(Accent, 0.3); r["SystemAccentColorLight3"] = Lighten(Accent, 0.45);
        r["SystemAccentColorDark1"] = Darken(Accent, 0.15); r["SystemAccentColorDark2"] = Darken(Accent, 0.3); r["SystemAccentColorDark3"] = Darken(Accent, 0.45);
        Changed?.Invoke();
    }

    static void Set(Avalonia.Controls.IResourceDictionary r, string key, Color c)
    {
        r[key + "Brush"] = new ImmutableSolidColorBrush(c);
        r[key + "Color"] = c;
    }

    public static Color Parse(string hex) => Color.Parse(hex);
    public static IBrush BrushOf(string hex) => new ImmutableSolidColorBrush(Parse(hex));

    static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    static double Luminance(Color c)
    {
        static double L(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    static Color Darken(Color c, double k) => Color.FromRgb((byte)(c.R * (1 - k)), (byte)(c.G * (1 - k)), (byte)(c.B * (1 - k)));
    static Color Lighten(Color c, double k) => Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
}
