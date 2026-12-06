using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace A6400MediaManager.Theming;

public enum AppTheme { System, Light, Dark }

/// <summary>User preferences, saved as JSON in %LOCALAPPDATA%\A6400MediaManager\settings.json.</summary>
public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool UseWindowsAccent { get; set; }
    public string Accent { get; set; } = ThemeService.DefaultAccent;
    public double TileSize { get; set; } = 184;
    public ExportOptions Export { get; set; } = new();

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A6400MediaManager", "settings.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static AppSettings Current { get; private set; } = Load();

    static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { /* a broken file just means defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}
