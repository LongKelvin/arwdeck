namespace ArwDeck.Core;

/// <summary>Decodes a shot into upright BGRA pixels (JPG decode or RAW develop).</summary>
public interface IImageLoader
{
    /// <summary>True when a real RAW developer is available (otherwise RAW falls back to the embedded preview).</summary>
    bool HasRawDeveloper { get; }

    /// <summary>How many RAW develops can usefully run at once.</summary>
    int RawSlots { get; }

    /// <summary>Loads a photo upright (EXIF orientation + user rotation). maxSide = 0 means full resolution.</summary>
    PixelImage Load(MediaItem item, EditSettings settings, int maxSide, CancellationToken ct = default);
}

/// <summary>Writes rendered pixels to disk in the export format, carrying camera metadata over.</summary>
public interface IImageEncoder
{
    void Write(PixelImage img, string path, ExportOptions options, string? exifSource);
}

/// <summary>All looks (.cube): built-in and user-added.</summary>
public interface ILutLibrary
{
    Task<IReadOnlyList<CubeLut>> GetAsync();
    IReadOnlyList<string> Errors { get; }
    event Action? Changed;
    /// <summary>Folder of the user's own looks (one subfolder per group); created on first use.</summary>
    string UserFolder { get; }
    /// <summary>Validates, copies into the user folder (into group <paramref name="group"/>, empty = "My looks") and reloads. Returns how many were added and the group they went to.</summary>
    Task<LutAddResult> AddAsync(IEnumerable<string> files, string group, Func<string, Exception, Task> onError);
    /// <summary>Names of the user's own groups, "My looks" first when it has looks.</summary>
    Task<IReadOnlyList<string>> GetUserGroupsAsync();
    /// <summary>Rescans the built-in and user folders (after adding files in Explorer).</summary>
    Task ReloadAsync();
}

public static class LutLookup
{
    public static CubeLut? Find(this IReadOnlyList<CubeLut> luts, string? path) =>
        path == null ? null : luts.FirstOrDefault(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));
}
