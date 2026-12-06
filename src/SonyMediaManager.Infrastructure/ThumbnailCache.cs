using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SonyMediaManager.Infrastructure;

/// <summary>
/// Gallery thumbnails in two passes. <see cref="LoadQuick"/> is the tiny embedded EXIF thumbnail (header read only),
/// shown at once; <see cref="LoadSharp"/> decodes a <see cref="SharpWidth"/>px version from the real image and caches it
/// on disk as a JPEG, keyed by path + size + date, so reopening the same card shows sharp thumbnails straight away.
/// Thread-safe; returns frozen bitmaps.
/// </summary>
public sealed class ThumbnailCache
{
    /// <summary>Covers the default tile (~184 DIP) up to 200% display scaling and the largest tile at 100%.</summary>
    public const int SharpWidth = 360;

    public string CacheDir { get; } = AppPaths.Combine("thumbs");

    public ThumbnailCache() => Directory.CreateDirectory(CacheDir);

    string? CachePath(MediaItem item) => item.ThumbnailSource is { } src
        ? Path.Combine(CacheDir, Convert.ToHexString(SHA1.HashData(
            Encoding.UTF8.GetBytes($"{src}|{item.TotalBytes}|{item.Taken.Ticks}|v3-{SharpWidth}"))) + ".jpg")
        : null;

    /// <summary>The sharp thumbnail from the disk cache, or null if it hasn't been built yet.</summary>
    public ImageSource? LoadCached(MediaItem item)
    {
        if (CachePath(item) is not { } cached || !File.Exists(cached)) return null;
        try { return WpfBitmaps.Decode(File.ReadAllBytes(cached), 0); }
        catch { try { File.Delete(cached); } catch { } return null; } // truncated / corrupt: rebuild it
    }

    /// <summary>Low-res placeholder (photos only), cheap to read even over USB 2.0. Not cached.</summary>
    public ImageSource? LoadQuick(MediaItem item) => WpfBitmaps.LoadQuickThumbnail(item);

    /// <summary>Decodes the sharp thumbnail from the card and stores it in the disk cache.</summary>
    public ImageSource? LoadSharp(MediaItem item)
    {
        var bmp = WpfBitmaps.LoadSharpThumbnail(item, SharpWidth);
        if (bmp != null && CachePath(item) is { } cached)
        {
            try
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 88 };
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using var fs = new FileStream(cached, FileMode.Create, FileAccess.Write, FileShare.None, 16384);
                enc.Save(fs);
            }
            catch { try { File.Delete(cached); } catch { } }
        }
        return bmp;
    }

    public (long Bytes, int Files) Measure()
    {
        long bytes = 0; int files = 0;
        try
        {
            if (Directory.Exists(CacheDir))
                foreach (var f in new DirectoryInfo(CacheDir).EnumerateFiles()) { bytes += f.Length; files++; }
        }
        catch { }
        return (bytes, files);
    }

    public void Clear()
    {
        foreach (var f in Directory.EnumerateFiles(CacheDir)) File.Delete(f);
    }
}
