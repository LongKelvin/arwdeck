using System.IO;

namespace Darkslide.Infrastructure;

/// <summary>Per-user data folder (settings, thumbnail cache, user LUTs, card metadata backups).</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Resolve();

    /// <summary>
    /// %LOCALAPPDATA%\Darkslide. Data from an older name (SonyMediaManager, before that A6400MediaManager) is moved
    /// over once. If the move isn't possible (e.g. the old version is still running) the old folder keeps being used,
    /// so metadata backups are never left behind.
    /// </summary>
    static string Resolve()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(local, "Darkslide");
        if (Directory.Exists(dir)) return dir;
        foreach (var name in new[] { "SonyMediaManager", "A6400MediaManager" })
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
