using System.IO;

namespace SonyMediaManager.Infrastructure;

/// <summary>Per-user data folder (settings, thumbnail cache, user LUTs, card metadata backups).</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Resolve();

    /// <summary>
    /// %LOCALAPPDATA%\SonyMediaManager. Data from the old name (A6400MediaManager) is moved over once. If the move
    /// isn't possible (e.g. the old version is still running) the old folder keeps being used, so metadata backups
    /// are never left behind.
    /// </summary>
    static string Resolve()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(local, "SonyMediaManager");
        var legacy = Path.Combine(local, "A6400MediaManager");
        if (!Directory.Exists(dir) && Directory.Exists(legacy))
        {
            try { Directory.Move(legacy, dir); }
            catch { return legacy; }
        }
        return dir;
    }

    public static string Combine(params string[] parts) => Path.Combine([DataDir, .. parts]);
}
