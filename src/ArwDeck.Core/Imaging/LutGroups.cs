namespace ArwDeck.Core;

/// <summary>Where a look comes from. The order is the order groups are listed in: yours first, never mixed with the shipped brands.</summary>
public enum LutKind
{
    /// <summary>The user's own groups (folders in the user looks folder).</summary>
    User,
    /// <summary>The app's own default looks.</summary>
    Default,
    /// <summary>The shipped camera and film brand looks.</summary>
    Brand,
}

/// <summary>A named group of looks. Names are unique across kinds (the library renames a clash), so the name alone identifies a group.</summary>
public readonly record struct LutGroup(string Name, LutKind Kind);

public static class LutGroups
{
    /// <summary>Folder in the built-in looks that holds the app's own default looks.</summary>
    public const string DefaultFolder = "Sony";
    /// <summary>What the default looks are called in the UI.</summary>
    public const string DefaultName = "Default looks";
    /// <summary>User looks that sit directly in the user folder (no group).</summary>
    public const string UserRootName = "My looks";
    public const string OtherName = "Other";
    /// <summary>Appended to a user group that would otherwise share a name with a shipped group.</summary>
    public const string MineSuffix = " (mine)";

    /// <summary>The groups of <paramref name="luts"/> in display order (the library already sorts the looks that way).</summary>
    public static IReadOnlyList<LutGroup> Of(IEnumerable<CubeLut> luts) =>
        luts.Select(l => new LutGroup(l.Category, l.Kind)).Distinct().ToList();

    /// <summary>Makes <paramref name="name"/> a safe, single-level folder name; empty / "My looks" means the root.</summary>
    public static string CleanUserName(string? name)
    {
        var bad = System.IO.Path.GetInvalidFileNameChars();
        var clean = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
        if (clean.Length > 40) clean = clean[..40].TrimEnd();
        return string.Equals(clean, UserRootName, StringComparison.CurrentCultureIgnoreCase) ? "" : clean;
    }
}

/// <summary>Result of adding looks: how many, and the group they ended up in (after cleaning and a possible "(mine)" rename).</summary>
public readonly record struct LutAddResult(int Added, string Group);
