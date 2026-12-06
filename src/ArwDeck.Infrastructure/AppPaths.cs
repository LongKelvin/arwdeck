using System.IO;

namespace ArwDeck.Infrastructure;

/// <summary>Per-user data folder (settings, thumbnail cache, user LUTs, card metadata backups).</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Resolve();

    /// <summary>
    /// %LOCALAPPDATA%\ArwDeck. Data from an older name (Darkslide, SonyMediaManager, A6400MediaManager) is moved
    /// over once. If the move isn't possible (e.g. the old version is still running) the old folder keeps being used,
    /// so metadata backups are never left behind.
    /// </summary>
    static string Resolve()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(local, "ArwDeck");
        if (Directory.Exists(dir)) return dir;
        foreach (var name in new[] { "Darkslide", "SonyMediaManager", "A6400MediaManager" })
        {
            var legacy = Path.Combine(local, name);
            if (!Directory.Exists(legacy)) continue;
            try { Directory.Move(legacy, dir); return dir; }
            catch { return legacy; }
        }
        return dir;
    }

    public static string Combine(params string[] parts) => Path.Combine([DataDir, .. parts]);
}
