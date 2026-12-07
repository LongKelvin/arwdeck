using System.Security.Cryptography;
using System.Text;

namespace ArwDeck.Infrastructure;

/// <summary>
/// Gallery thumbnails in two passes (same design and cache keys as the WPF ThumbnailCache): <see cref="LoadQuick"/>
/// is the tiny embedded EXIF thumbnail, <see cref="LoadSharp"/> a <see cref="SharpWidth"/>px decode cached on disk as JPEG.
/// Returns plain BGRA pixels; the UI turns them into bitmaps. Thread-safe.
/// </summary>
public sealed class ThumbnailCache
{
    public const int SharpWidth = 360;

    public string CacheDir { get; } = AppPaths.Combine("thumbs");

    public ThumbnailCache() => Directory.CreateDirectory(CacheDir);

    string? CachePath(MediaItem item) => item.ThumbnailSource is { } src
        ? Path.Combine(CacheDir, Convert.ToHexString(SHA1.HashData(
            Encoding.UTF8.GetBytes($"{src}|{item.TotalBytes}|{item.Taken.Ticks}|v3-{SharpWidth}"))) + ".jpg")
        : null;

    public PixelImage? LoadCached(MediaItem item)
    {
        if (CachePath(item) is not { } cached || !File.Exists(cached)) return null;
        try { return SkiaBitmaps.DecodeFileToWidth(cached, 0); }
        catch { try { File.Delete(cached); } catch { } return null; }
    }

    public PixelImage? LoadQuick(MediaItem item) => SkiaBitmaps.LoadQuickThumbnail(item);

    public PixelImage? LoadSharp(MediaItem item)
    {
        var img = SkiaBitmaps.LoadSharpThumbnail(item, SharpWidth);
        if (img != null && CachePath(item) is { } cached)
        {
            try { File.WriteAllBytes(cached, SkiaBitmaps.EncodeJpeg(img, 88)); }
            catch { try { File.Delete(cached); } catch { } }
        }
        return img;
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
