using System.IO;
using A6400MediaManager.Core;
using ImageMagick;
using ImageMagick.Formats;

namespace A6400MediaManager;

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

    [System.Text.Json.Serialization.JsonIgnore]
    public string Extension => Format switch { ExportFormat.Tiff => ".tif", ExportFormat.Png => ".png", _ => ".jpg" };

    /// <summary>Last used options (saved in settings.json), shared by the editor, batch looks and Quick export.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public static ExportOptions Last
    {
        get => Theming.AppSettings.Current.Export;
        set { Theming.AppSettings.Current.Export = value; Theming.AppSettings.Current.Save(); }
    }
}

public static class Exporter
{
    /// <summary>Renders and writes one photo. Returns the files written.</summary>
    public static List<string> Export(MediaItem item, EditSettings s, CubeLut? lut, ExportOptions o, CancellationToken ct)
    {
        Directory.CreateDirectory(o.Folder);
        var written = new List<string>();

        if (o.Format != ExportFormat.OriginalsOnly)
        {
            var img = ImageIO.Load(item, s, 0, ct);
            ct.ThrowIfCancellationRequested();
            ColorEngine.Apply(img.Pixels, img.Width, img.Height, img.Stride, s, lut);
            var suffix = lut != null ? "_" + Slug(lut.Name) : s.IsDefault ? "" : "_edit";
            var path = UniquePath(Path.Combine(o.Folder, item.DisplayName + suffix + o.Extension));
            try { Write(img, path, o, ImageIO.JpegFile(item)); }
            finally { PixelPool.Return(img.Pixels); } // Magick copied it; the next photo reuses the buffer
            written.Add(path);
        }

        if (o.CopyOriginalRaw || o.Format == ExportFormat.OriginalsOnly)
            if (ImageIO.RawFile(item) is { } raw) written.Add(CopyOriginal(raw, o.Folder));
        if (o.CopyOriginalJpeg || (o.Format == ExportFormat.OriginalsOnly && ImageIO.RawFile(item) == null))
            if (ImageIO.JpegFile(item) is { } jpg) written.Add(CopyOriginal(jpg, o.Folder));
        return written;
    }

    static string CopyOriginal(string src, string folder)
    {
        var dest = Path.Combine(folder, Path.GetFileName(src));
        if (File.Exists(dest) && new FileInfo(dest).Length == new FileInfo(src).Length) return dest; // already there
        dest = UniquePath(dest);
        File.Copy(src, dest);
        File.SetLastWriteTime(dest, File.GetLastWriteTime(src));
        return dest;
    }

    /// <summary>Encodes with ImageMagick, carrying the camera EXIF over (orientation reset: pixels are upright).</summary>
    public static void Write(PixelImage img, string path, ExportOptions o, string? exifSource)
    {
        using var image = new MagickImage(img.Pixels, new PixelReadSettings((uint)img.Width, (uint)img.Height, StorageType.Char, PixelMapping.BGRA));
        image.Alpha(AlphaAction.Off);
        image.Orientation = Orientation.TopLeft; // pixels are already upright; ImageMagick writes this into EXIF
        if (o.LongSide > 0 && Math.Max(img.Width, img.Height) > o.LongSide)
        {
            image.FilterType = FilterType.Lanczos;
            image.Resize(new MagickGeometry((uint)o.LongSide, (uint)o.LongSide)); // keeps aspect ratio
        }

        if (exifSource != null)
        {
            try
            {
                using var src = new MagickImage();
                src.Ping(exifSource);
                if (src.GetExifProfile() is { } exif)
                {
                    exif.SetValue(ExifTag.Orientation, (ushort)1);
                    exif.SetValue(ExifTag.Software, "a6400 Media Manager");
                    exif.SetValue(ExifTag.PixelXDimension, (Number)image.Width);
                    exif.SetValue(ExifTag.PixelYDimension, (Number)image.Height);
                    exif.RemoveThumbnail(); // stale, unedited
                    image.SetProfile(exif);
                    if (o.Format == ExportFormat.Tiff) AddTiffMetadata(image, exif); // TIFF writer ignores the EXIF profile
                }
            }
            catch { /* metadata is best effort; never lose the pixels over it */ }
        }

        var tmp = path + ".part";
        switch (o.Format)
        {
            case ExportFormat.Tiff:
                image.Settings.Compression = CompressionMethod.Zip; // lossless
                image.Write(tmp, MagickFormat.Tiff);
                break;
            case ExportFormat.Png:
                image.Write(tmp, MagickFormat.Png24);
                break;
            default:
                image.Quality = (uint)Math.Clamp(o.JpegQuality, 1, 100);
                image.Write(tmp, new JpegWriteDefines
                {
                    SamplingFactor = o.FullChroma ? JpegSamplingFactor.Ratio444 : JpegSamplingFactor.Ratio420,
                    OptimizeCoding = true,
                });
                break;
        }
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Camera info for TIFF: baseline make/model tags + an XMP packet (read by Lightroom, Photoshop, Explorer).</summary>
    static void AddTiffMetadata(MagickImage image, IExifProfile exif)
    {
        string? Str(ExifTag<string> t) => exif.GetValue(t)?.Value?.Trim('\0', ' ');
        string? Rat(ExifTag<Rational> t) => exif.GetValue(t) is { } v ? $"{v.Value.Numerator}/{v.Value.Denominator}" : null;
        string? SRat(ExifTag<SignedRational> t) => exif.GetValue(t) is { } v ? $"{v.Value.Numerator}/{v.Value.Denominator}" : null;
        static string X(string s) => System.Security.SecurityElement.Escape(s);

        var make = Str(ExifTag.Make); var model = Str(ExifTag.Model);
        if (make != null) image.SetAttribute("tiff:make", make);
        if (model != null) image.SetAttribute("tiff:model", model);
        image.SetAttribute("tiff:software", "a6400 Media Manager");

        string? date = null;
        if (Str(ExifTag.DateTimeOriginal) is { } d &&
            DateTime.TryParseExact(d, "yyyy:MM:dd HH:mm:ss", null, System.Globalization.DateTimeStyles.None, out var dt))
        {
            date = dt.ToString("yyyy-MM-ddTHH:mm:ss");
            image.SetAttribute("tiff:timestamp", d);
        }
        var attrs = new List<string>();
        void A(string name, string? v) { if (!string.IsNullOrEmpty(v)) attrs.Add($"{name}=\"{X(v)}\""); }
        A("tiff:Make", make); A("tiff:Model", model);
        A("exif:DateTimeOriginal", date); A("xmp:CreateDate", date);
        A("exif:ExposureTime", Rat(ExifTag.ExposureTime)); A("exif:FNumber", Rat(ExifTag.FNumber));
        A("exif:FocalLength", Rat(ExifTag.FocalLength)); A("exif:ExposureBiasValue", SRat(ExifTag.ExposureBiasValue));
        A("exifEX:LensModel", Str(ExifTag.LensModel)); A("xmp:CreatorTool", "a6400 Media Manager");
        var iso = exif.GetValue(ExifTag.ISOSpeedRatings)?.Value?.FirstOrDefault();
        var isoXml = iso is > 0 ? $"<exif:ISOSpeedRatings><rdf:Seq><rdf:li>{iso}</rdf:li></rdf:Seq></exif:ISOSpeedRatings>" : "";

        var xmp = "<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>" +
                  "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">" +
                  "<rdf:Description rdf:about=\"\" xmlns:tiff=\"http://ns.adobe.com/tiff/1.0/\" xmlns:exif=\"http://ns.adobe.com/exif/1.0/\" " +
                  "xmlns:exifEX=\"http://cipa.jp/exif/1.0/\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" " + string.Join(" ", attrs) + ">" +
                  isoXml + "</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";
        image.SetProfile(new XmpProfile(System.Text.Encoding.UTF8.GetBytes(xmp)));
    }

    public static string Slug(string s) => string.Concat(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');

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
