using System.Collections.Concurrent;
using System.Globalization;
using ImageMagick;

namespace SonyMediaManager.Infrastructure;

/// <summary>EXIF via ImageMagick "ping" (header only, no pixel decode). Results are cached per shot.</summary>
public sealed class MagickMetadataReader : IPhotoMetadataReader
{
    readonly ConcurrentDictionary<string, PhotoMetadata?> _cache = new();

    public PhotoMetadata? Read(MediaItem item) => _cache.GetOrAdd(item.Key, _ => ReadFile(item.JpegFile ?? item.RawFile));

    static PhotoMetadata? ReadFile(string? path)
    {
        if (path == null) return null;
        try
        {
            using var img = new MagickImage();
            img.Ping(path);
            var exif = img.GetExifProfile();
            if (exif == null) return new PhotoMetadata { Width = (int)img.Width, Height = (int)img.Height };

            string? Str(ExifTag<string> t) => exif.GetValue(t)?.Value?.Trim('\0', ' ') is { Length: > 0 } s ? s : null;
            double? Rat(ExifTag<Rational> t) => exif.GetValue(t) is { } v && v.Value.Denominator != 0 ? v.Value.ToDouble() : null;
            double? SRat(ExifTag<SignedRational> t) => exif.GetValue(t) is { } v && v.Value.Denominator != 0 ? v.Value.ToDouble() : null;
            ushort? U16(ExifTag<ushort> t) => exif.GetValue(t)?.Value;

            var make = Str(ExifTag.Make); var model = Str(ExifTag.Model);
            var camera = model == null ? make : make != null && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? $"{make} {model}" : model;

            DateTime? taken = Str(ExifTag.DateTimeOriginal) is { } d &&
                DateTime.TryParseExact(d, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;

            string? shutter = Rat(ExifTag.ExposureTime) is { } t && t > 0
                ? t >= 0.3 ? $"{t:0.#} s" : $"1/{Math.Round(1 / t):0} s" : null;
            string? focal = Rat(ExifTag.FocalLength) is { } f
                ? $"{f:0.#} mm" + (U16(ExifTag.FocalLengthIn35mmFilm) is { } f35 and > 0 && Math.Abs(f35 - f) > 0.5 ? $" ({f35} mm equiv.)" : "") : null;
            string? bias = SRat(ExifTag.ExposureBiasValue) is { } b ? (Math.Abs(b) < 0.05 ? "0 EV" : $"{b:+0.0;-0.0} EV") : null;
            int? iso = exif.GetValue(ExifTag.ISOSpeedRatings)?.Value?.FirstOrDefault() is { } i and > 0 ? i : null;

            return new PhotoMetadata
            {
                Camera = camera,
                Lens = Str(ExifTag.LensModel),
                Taken = taken,
                Width = (int)img.Width, Height = (int)img.Height,
                Aperture = Rat(ExifTag.FNumber) is { } fn ? $"f/{fn:0.#}" : null,
                Shutter = shutter,
                Iso = iso,
                FocalLength = focal,
                ExposureBias = bias,
                ExposureProgram = U16(ExifTag.ExposureProgram) switch
                {
                    1 => "Manual", 2 => "Program", 3 => "Aperture priority", 4 => "Shutter priority",
                    5 => "Creative", 6 => "Action", 7 => "Portrait", 8 => "Landscape", _ => null,
                },
                Metering = U16(ExifTag.MeteringMode) switch
                {
                    1 => "Average", 2 => "Centre-weighted", 3 => "Spot", 4 => "Multi-spot", 5 => "Multi-segment", 6 => "Partial", _ => null,
                },
                WhiteBalance = U16(ExifTag.WhiteBalance) switch { 0 => "Auto", 1 => "Manual", _ => null },
                Flash = U16(ExifTag.Flash) is { } fl ? ((fl & 1) != 0 ? "Fired" : "Off") : null,
                Software = Str(ExifTag.Software),
            };
        }
        catch { return null; }
    }
}
