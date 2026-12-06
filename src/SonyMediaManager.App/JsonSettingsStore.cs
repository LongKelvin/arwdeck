using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SonyMediaManager;

/// <summary>Saves <see cref="AppSettings"/> as JSON in %LOCALAPPDATA%\SonyMediaManager\settings.json.</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    // Temporary global access until every consumer gets it from DI.
    public static JsonSettingsStore Instance { get; } = new();

    static string FilePath => AppPaths.Combine("settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public AppSettings Current { get; } = Load();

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
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
        }
        catch { }
    }
}
