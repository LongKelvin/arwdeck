using System.IO;
using A6400MediaManager.Core;

namespace A6400MediaManager;

/// <summary>All looks (.cube), parsed once per app run and shared by every window.</summary>
public static class LutLibrary
{
    public static string BuiltInDir => Path.Combine(AppContext.BaseDirectory, "luts");
    public static string UserDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A6400MediaManager", "luts");

    static Task<IReadOnlyList<CubeLut>>? _load;
    public static List<string> Errors { get; } = new();

    /// <summary>Starts loading in the background (call at startup); awaiting it again is free.</summary>
    public static Task<IReadOnlyList<CubeLut>> GetAsync() => _load ??= Task.Run(LoadAll);

    public static event Action? Changed;

    static IReadOnlyList<CubeLut> LoadAll()
    {
        var list = new List<CubeLut>();
        foreach (var f in new[] { BuiltInDir, UserDir }.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.cube")))
        {
            try { list.Add(CubeLut.Load(f)); }
            catch (Exception ex) { lock (Errors) Errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
        }
        // later (user) entries override built-ins with the same name
        return list.GroupBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.Last())
                   .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Validates, copies into the user folder and reloads. Returns the number added.</summary>
    public static async Task<int> AddAsync(IEnumerable<string> files, Func<string, Exception, Task> onError)
    {
        Directory.CreateDirectory(UserDir);
        int added = 0;
        foreach (var f in files)
        {
            try
            {
                CubeLut.Load(f); // validate before copying
                File.Copy(f, Path.Combine(UserDir, Path.GetFileName(f)), overwrite: true);
                added++;
            }
            catch (Exception ex) { await onError(f, ex); }
        }
        if (added > 0)
        {
            _load = Task.Run(LoadAll);
            await _load;
            Changed?.Invoke();
        }
        return added;
    }

    public static CubeLut? Find(IReadOnlyList<CubeLut> luts, string? path) =>
        path == null ? null : luts.FirstOrDefault(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));
}
