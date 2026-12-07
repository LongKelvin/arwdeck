using System.IO;

namespace ArwDeck.Infrastructure;

/// <summary>
/// All looks (.cube), parsed once per app run and shared by every window.
/// Three kinds of group, kept apart and listed in this order: the user's own groups (one subfolder each in the user looks
/// folder, looks directly in it are "My looks"), the app's default looks, then the shipped camera / film brands.
/// </summary>
public sealed class LutLibrary : ILutLibrary
{
    readonly string _builtInDir, _userDir;

    public LutLibrary() : this(Path.Combine(AppContext.BaseDirectory, "luts"), AppPaths.Combine("luts")) { }

    /// <summary>Custom folders (tests).</summary>
    public LutLibrary(string builtInDir, string userDir) { _builtInDir = builtInDir; _userDir = userDir; }

    Task<IReadOnlyList<CubeLut>>? _load;
    readonly List<string> _errors = new();

    public IReadOnlyList<string> Errors { get { lock (_errors) return _errors.ToList(); } }

    public string UserFolder { get { Directory.CreateDirectory(_userDir); return _userDir; } }

    /// <summary>Starts loading in the background (call at startup); awaiting it again is free.</summary>
    public Task<IReadOnlyList<CubeLut>> GetAsync() => _load ??= Task.Run(LoadAll);

    public event Action? Changed;

    static string FirstFolder(string root, string file) =>
        Path.GetRelativePath(root, Path.GetDirectoryName(file)!).Split(Path.DirectorySeparatorChar)[0];

    IReadOnlyList<CubeLut> LoadAll()
    {
        lock (_errors) _errors.Clear();
        var builtIn = new List<CubeLut>();
        var user = new List<(CubeLut Lut, string Folder)>();

        foreach (var (dir, isUser) in new[] { (_builtInDir, false), (_userDir, true) })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*.cube", SearchOption.AllDirectories))
            {
                try
                {
                    var lut = CubeLut.Load(f);
                    var folder = FirstFolder(dir, f);
                    if (isUser) user.Add((lut, folder == "." ? "" : folder));
                    else
                    {
                        // Built-in: the default looks folder, or a brand folder (luts\Fujifilm\velvia.cube)
                        lut.Kind = string.Equals(folder, LutGroups.DefaultFolder, StringComparison.OrdinalIgnoreCase) ? LutKind.Default : LutKind.Brand;
                        lut.Category = lut.Kind == LutKind.Default ? LutGroups.DefaultName : folder == "." ? LutGroups.OtherName : folder;
                        builtIn.Add(lut);
                    }
                }
                catch (Exception ex) { lock (_errors) _errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
            }
        }

        // A user group never takes a shipped group's name: it would mix the two in the picker.
        var taken = builtIn.Select(l => l.Category).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        foreach (var (lut, folder) in user)
        {
            lut.Kind = LutKind.User;
            lut.Category = folder == "" ? LutGroups.UserRootName : taken.Contains(folder) || folder.Equals(LutGroups.UserRootName, StringComparison.CurrentCultureIgnoreCase)
                ? folder + LutGroups.MineSuffix : folder;
        }

        // Within a group a later file with the same look name wins; the same name in different groups is kept (different looks).
        return builtIn.Concat(user.Select(u => u.Lut))
            .GroupBy(l => (l.Kind, l.Category.ToUpperInvariant(), l.Name.ToUpperInvariant())).Select(g => g.Last())
            .OrderBy(l => l.Kind)                                                                      // yours, default, brands
            .ThenBy(l => l.Kind == LutKind.User ? (l.Category == LutGroups.UserRootName ? 0 : 1) : l.Category == LutGroups.OtherName ? 1 : 0)
            .ThenBy(l => l.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<string>> GetUserGroupsAsync() =>
        (await GetAsync()).Where(l => l.Kind == LutKind.User).Select(l => l.Category).Distinct().ToList();

    public async Task<LutAddResult> AddAsync(IEnumerable<string> files, string group, Func<string, Exception, Task> onError)
    {
        var shipped = (await GetAsync()).Where(l => l.Kind != LutKind.User).Select(l => l.Category).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var name = LutGroups.CleanUserName(group);
        if (name != "" && shipped.Contains(name)) name += LutGroups.MineSuffix;   // same rule as when loading a hand-made folder
        var target = name == "" ? UserFolder : Path.Combine(UserFolder, name);
        Directory.CreateDirectory(target);

        int added = 0;
        foreach (var f in files)
        {
            try
            {
                CubeLut.Load(f); // validate before copying
                File.Copy(f, Path.Combine(target, Path.GetFileName(f)), overwrite: true);
                added++;
            }
            catch (Exception ex) { await onError(f, ex); }
        }
        if (added > 0) await ReloadAsync();
        return new LutAddResult(added, name == "" ? LutGroups.UserRootName : name);
    }

    public async Task ReloadAsync()
    {
        _load = Task.Run(LoadAll);
        await _load;
        Changed?.Invoke();
    }
}
