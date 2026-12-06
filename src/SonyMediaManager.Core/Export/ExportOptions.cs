using System.Text.Json.Serialization;

namespace SonyMediaManager.Core;

public enum ExportFormat { Jpeg, Tiff, Png, OriginalsOnly }

public sealed class ExportOptions
{
    public ExportFormat Format { get; set; } = ExportFormat.Jpeg;
    public int JpegQuality { get; set; } = 95;
    /// <summary>4:4:4 = full colour resolution (camera itself uses 4:2:2, typical apps 4:2:0).</summary>
    public bool FullChroma { get; set; } = true;
    /// <summary>0 = original size.</summary>
    public int LongSide { get; set; }
    public bool CopyOriginalRaw { get; set; }
    public bool CopyOriginalJpeg { get; set; }
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "a6400");

    public ExportOptions Clone() => (ExportOptions)MemberwiseClone();

    [JsonIgnore]
    public string Extension => Format switch { ExportFormat.Tiff => ".tif", ExportFormat.Png => ".png", _ => ".jpg" };
}

public sealed record ExportJob(MediaItem Item, EditSettings Settings, CubeLut? Lut);

public static class ExportNaming
{
    public static string Slug(string s) => string.Concat(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');

    /// <summary>Output file name for an edited photo: DSC01234_portra-400.jpg, DSC01234_edit.jpg or DSC01234.jpg.</summary>
    public static string EditedName(MediaItem item, EditSettings s, CubeLut? lut, ExportOptions o) =>
        item.DisplayName + (lut != null ? "_" + Slug(lut.Name) : s.IsDefault ? "" : "_edit") + o.Extension;

    public static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!; var name = Path.GetFileNameWithoutExtension(path); var ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{name}-{i}{ext}");
            if (!File.Exists(p)) return p;
        }
    }
}
