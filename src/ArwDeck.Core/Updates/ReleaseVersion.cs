namespace ArwDeck.Core;

/// <summary>Parses release tags ("v1.2.0", "1.2.0.123", "ArwDeck 1.2.0") and compares them with the running version.</summary>
public static class ReleaseVersion
{
    /// <summary>The first dotted number in <paramref name="tag"/>, padded to four parts; null when there is none.</summary>
    public static Version? Parse(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(tag, @"\d+(\.\d+){1,3}");
        if (!m.Success || !Version.TryParse(m.Value, out var v)) return null;
        return Normalize(v);
    }

    /// <summary>Missing parts count as 0, so 1.2 == 1.2.0 == 1.2.0.0.</summary>
    public static Version Normalize(Version v) =>
        new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));

    /// <summary>
    /// True when the release is newer than <paramref name="current"/>. A tag without a build number (v1.2.0) is compared on
    /// the first three parts only, so the running 1.2.0.57 does not count as older than the release v1.2.0 it came from.
    /// </summary>
    public static bool IsNewer(string? releaseTag, Version current)
    {
        if (Parse(releaseTag) is not { } release) return false;
        var cur = Normalize(current);
        if (release.Revision == 0) cur = new Version(cur.Major, cur.Minor, cur.Build, 0);
        return release > cur;
    }
}
