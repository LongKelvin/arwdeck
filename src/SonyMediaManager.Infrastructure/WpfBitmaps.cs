using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SonyMediaManager.Core;

namespace SonyMediaManager.Infrastructure;

/// <summary>Small WIC decoding helpers for thumbnails and previews. Everything returned is frozen (thread-safe).</summary>
public static class WpfBitmaps
{
    /// <summary>Runs on a worker thread; returns a frozen bitmap.</summary>
    public static ImageSource? LoadThumbnail(MediaItem item)
    {
        var src = item.ThumbnailSource;
        if (src == null) return null;
        try
        {
            // Video THMBNL jpgs are small already; for stills use the embedded EXIF/ARW thumbnail.
            int orientation = 1;
            byte[]? bytes = item.Kind == MediaKind.Photo ? EmbeddedJpeg.Thumbnail(src, out orientation) : null;
            var bmp = bytes != null ? Decode(bytes, 0) : DecodeFile(src, 240);
            // Sony EXIF thumbnails are 160x120 (4:3) with black bars around a 3:2 picture: crop them off.
            if (bytes != null && bmp.PixelWidth == 160 && bmp.PixelHeight == 120)
            {
                var crop = new CroppedBitmap(bmp, new Int32Rect(0, 7, 160, 106));
                crop.Freeze();
                bmp = crop;
            }
            return Compact(Orient(bmp, orientation));
        }
        catch { return null; }
    }

    /// <summary>Applies EXIF orientation (embedded previews are stored unrotated).</summary>
    public static BitmapSource Orient(BitmapSource bmp, int orientation)
    {
        int angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        if (angle == 0) return bmp;
        var tb = new TransformedBitmap(bmp, new RotateTransform(angle));
        tb.Freeze();
        return tb;
    }

    public static BitmapSource Decode(byte[] bytes, int width)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.DecodePixelWidth = width;
        bmp.StreamSource = new MemoryStream(bytes, writable: false);
        bmp.EndInit();
        return Compact(bmp);
    }

    /// <summary>
    /// Copies a decoded image into a standalone, frozen Bgr32 bitmap. A BitmapImage keeps its StreamSource
    /// (and so the whole compressed file) alive as long as the image lives; for thousands of thumbnails that
    /// doubles their memory. Also flattens Cropped/Transformed chains into one buffer.
    /// </summary>
    public static BitmapSource Compact(BitmapSource src)
    {
        if (src.Format != PixelFormats.Bgr32) src = new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(px, stride, 0);
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, stride);
        b.Freeze();
        return b;
    }

    public static BitmapSource DecodeFile(string path, int width)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;   // read fully so the file handle is released
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.DecodePixelWidth = width;
        bmp.StreamSource = fs;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Screen-size preview of a photo, upright: camera JPG, else the largest preview inside the ARW. Null if undecodable.</summary>
    public static BitmapSource? LoadPreview(MediaItem item, int maxSide = 2560)
    {
        try
        {
            if (item.JpegFile is { } jpg)
            {
                EmbeddedJpeg.Thumbnail(jpg, out var orientation); // only reads the EXIF header
                return Orient(DecodeFile(jpg, maxSide), orientation);
            }
            if (item.RawFile is { } raw && EmbeddedJpeg.LargestPreview(raw, out var o) is { } bytes)
                return Orient(Decode(bytes, maxSide), o);
        }
        catch { }
        return null;
    }
}
