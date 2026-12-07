using System.IO;

namespace ArwDeck;

public static class AppInfo
{
    public const string Author = "Long Kelvin";
    public const string AuthorUrl = "https://github.com/LongKelvin";
    public const string UserGuideFile = "Arw-Deck-User-Guide.pdf";

    /// <summary>Major.Minor.Patch.Build (the build number is the commit count, set by installer\build.ps1).</summary>
    public static Version Version { get; } = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0, 0);

    /// <summary>"Version 1.2.0 (build 123)"; no build part for a local build (build number 0).</summary>
    public static string VersionString
    {
        get
        {
            var v = Version;
            var text = $"Version {v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            return v.Revision > 0 ? $"{text} (build {v.Revision})" : text;
        }
    }

    /// <summary>The PDF user guide next to the exe (installed into docs\), or null when missing (e.g. a build without it).</summary>
    public static string? UserGuidePath
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "docs", UserGuideFile);
            return File.Exists(path) ? path : null;
        }
    }
}
