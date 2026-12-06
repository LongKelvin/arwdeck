using System.IO;

namespace SonyMediaManager.Infrastructure;

/// <summary>All looks (.cube), parsed once per app run and shared by every window.</summary>
public sealed class LutLibrary : ILutLibrary
{
    public static string BuiltInDir => Path.Combine(AppContext.BaseDirectory, "luts");
    public static string UserDir => AppPaths.Combine("luts");

    Task<IReadOnlyList<CubeLut>>? _load;
    readonly List<string> _errors = new();

    public IReadOnlyList<string> Errors { get { lock (_errors) return _errors.ToList(); } }

    /// <summary>Starts loading in the background (call at startup); awaiting it again is free.</summary>
    public Task<IReadOnlyList<CubeLut>> GetAsync() => _load ??= Task.Run(LoadAll);

    public event Action? Changed;

    IReadOnlyList<CubeLut> LoadAll()
    {
        var list = new List<CubeLut>();
        foreach (var f in new[] { BuiltInDir, UserDir }.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.cube")))
        {
            try { list.Add(CubeLut.Load(f)); }
            catch (Exception ex) { lock (_errors) _errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
        }
        // later (user) entries override built-ins with the same name
        return list.GroupBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.Last())
                   .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<int> AddAsync(IEnumerable<string> files, Func<string, Exception, Task> onError)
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
}
