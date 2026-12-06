using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SonyMediaManager.Infrastructure;

/// <summary>
/// Thumbnails cached on disk as small JPEGs, keyed by path + size + date, so reopening the same card is instant.
/// Thread-safe; returns frozen bitmaps.
/// </summary>
public sealed class ThumbnailCache
{
    public string CacheDir { get; } = AppPaths.Combine("thumbs");

    public ThumbnailCache() => Directory.CreateDirectory(CacheDir);

    public ImageSource? Load(MediaItem item)
    {
        var src = item.ThumbnailSource;
        if (src == null) return null;
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{src}|{item.TotalBytes}|{item.Taken.Ticks}|v2")));
        var cached = Path.Combine(CacheDir, key + ".jpg");
        if (File.Exists(cached))
            return WpfBitmaps.Decode(File.ReadAllBytes(cached), 0);

        var bmp = WpfBitmaps.LoadThumbnail(item);
        if (bmp is BitmapSource bs)
        {
            try
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 85 };
                enc.Frames.Add(BitmapFrame.Create(bs));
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
