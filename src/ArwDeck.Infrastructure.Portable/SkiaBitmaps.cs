using SkiaSharp;

namespace ArwDeck.Infrastructure;

/// <summary>
/// Cross-platform JPEG decoding into <see cref="PixelImage"/> (BGRA32), the Skia counterpart of WpfBitmaps / WIC.
/// Large JPEGs are decoded with libjpeg-turbo's DCT scaling (1/2, 1/4, 1/8), then resampled to the exact size, which is
/// far faster than a full decode and shrink. Everything here is thread-safe; nothing touches the UI.
/// </summary>
public static unsafe class SkiaBitmaps
{
    // Trilinear (mipmapped): bilinear alone aliases fine highlights (hair, string lights) into sparkles past 2x.
    static readonly SKSamplingOptions Resample = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>Decodes to <paramref name="width"/> px wide (0 = full size), keeping the aspect ratio.</summary>
    public static PixelImage DecodeToWidth(ReadOnlySpan<byte> bytes, int width)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Not a decodable image.");
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        return width <= 0 || width >= w ? Decode(codec, w, h) : Decode(codec, width, Math.Max(1, (int)Math.Round((double)h * width / w)));
    }

    /// <summary>Decodes so the longer side is at most <paramref name="maxSide"/> px (0 = full size).</summary>
    public static PixelImage DecodeToMaxSide(ReadOnlySpan<byte> bytes, int maxSide)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Not a decodable image.");
        return DecodeToMaxSide(codec, maxSide);
    }

    /// <summary>File variant of <see cref="DecodeToMaxSide(ReadOnlySpan{byte},int)"/>: streams from disk, no managed copy of the file.</summary>
    public static PixelImage DecodeFileToMaxSide(string path, int maxSide)
    {
        using var data = SKData.Create(path) ?? throw new FileNotFoundException(path);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Not a decodable image: " + path);
        return DecodeToMaxSide(codec, maxSide);
    }

    public static PixelImage DecodeFileToWidth(string path, int width)
    {
        using var data = SKData.Create(path) ?? throw new FileNotFoundException(path);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Not a decodable image: " + path);
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        return width <= 0 || width >= w ? Decode(codec, w, h) : Decode(codec, width, Math.Max(1, (int)Math.Round((double)h * width / w)));
    }

    static PixelImage DecodeToMaxSide(SKCodec codec, int maxSide)
    {
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        double k = maxSide <= 0 ? 1 : Math.Min(1.0, (double)maxSide / Math.Max(w, h));
        return Decode(codec, Math.Max(1, (int)Math.Round(w * k)), Math.Max(1, (int)Math.Round(h * k)));
    }

    /// <summary>Decodes at the smallest DCT scale that is still at least the target, then resamples to the target exactly.</summary>
    static PixelImage Decode(SKCodec codec, int tw, int th)
    {
        var full = codec.Info;
        var size = new SKSizeI(full.Width, full.Height);
        foreach (var scale in new[] { 0.125f, 0.25f, 0.5f })
        {
            var s = codec.GetScaledDimensions(scale);
            if (s.Width >= tw && s.Height >= th) { size = s; break; }
        }

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        bool exact = size.Width == tw && size.Height == th;
        var px = exact ? PixelPool.Rent(info.BytesSize) : GC.AllocateUninitializedArray<byte>(info.BytesSize);
        fixed (byte* p = px)
        {
            var r = codec.GetPixels(info, (IntPtr)p);
            if (r is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                throw new InvalidDataException("Decode failed: " + r);
        }
        var img = new PixelImage { Pixels = px, Width = size.Width, Height = size.Height };
        return exact ? img : Resize(img, tw, th);
    }

    /// <summary>High-quality resample to exactly <paramref name="w"/>×<paramref name="h"/>.</summary>
    public static PixelImage Resize(PixelImage src, int w, int h)
    {
        if (src.Width == w && src.Height == h) return src;
        var dst = PixelPool.Rent(w * h * 4);
        fixed (byte* s = src.Pixels)
        fixed (byte* d = dst)
        {
            using var sp = new SKPixmap(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Opaque), (IntPtr)s, src.Stride);
            using var dp = new SKPixmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), (IntPtr)d, w * 4);
            if (!sp.ScalePixels(dp, Resample)) throw new InvalidOperationException("Resize failed.");
        }
        return new PixelImage { Pixels = dst, Width = w, Height = h };
    }

    /// <summary>Longest side at most <paramref name="maxSide"/>.</summary>
    public static PixelImage Downscaled(this PixelImage img, int maxSide)
    {
        double k = Math.Min(1.0, (double)maxSide / Math.Max(img.Width, img.Height));
        return k >= 1 ? img : Resize(img, Math.Max(1, (int)Math.Round(img.Width * k)), Math.Max(1, (int)Math.Round(img.Height * k)));
    }

    /// <summary>Shrinks to fit inside <paramref name="maxW"/>×<paramref name="maxH"/> (never enlarges).</summary>
    public static PixelImage FitWithin(PixelImage img, int maxW, int maxH)
    {
        double k = Math.Min(1.0, Math.Min((double)maxW / img.Width, (double)maxH / img.Height));
        return k >= 1 ? img : Resize(img, Math.Max(1, (int)Math.Round(img.Width * k)), Math.Max(1, (int)Math.Round(img.Height * k)));
    }

    public static byte[] EncodeJpeg(PixelImage img, int quality)
    {
        fixed (byte* p = img.Pixels)
        {
            using var pm = new SKPixmap(new SKImageInfo(img.Width, img.Height, SKColorType.Bgra8888, SKAlphaType.Opaque), (IntPtr)p, img.Stride);
            using var data = pm.Encode(SKEncodedImageFormat.Jpeg, quality) ?? throw new InvalidOperationException("JPEG encode failed.");
            return data.ToArray();
        }
    }

    /// <summary>Applies EXIF orientation (embedded previews are stored unrotated).</summary>
    public static PixelImage Orient(PixelImage img, int orientation) =>
        img.Rotated(orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 });

    // ------------------------------------------------------------------ thumbnails / previews (same rules as WpfBitmaps)

    /// <summary>The 160x120 EXIF/ARW thumbnail (header read only). Null for videos and when there is none.</summary>
    public static PixelImage? LoadQuickThumbnail(MediaItem item)
    {
        var src = item.ThumbnailSource;
        if (src == null || item.Kind != MediaKind.Photo) return null;
        try
        {
            if (EmbeddedJpeg.Thumbnail(src, out var orientation) is not { } bytes) return null;
            var img = DecodeToWidth(bytes, 0);
            // Sony EXIF thumbnails are 160x120 (4:3) with black bars around a 3:2 picture: crop them off.
            if (img.Width == 160 && img.Height == 120)
            {
                var crop = new byte[160 * 106 * 4];
                Buffer.BlockCopy(img.Pixels, 7 * 160 * 4, crop, 0, crop.Length);
                img = new PixelImage { Pixels = crop, Width = 160, Height = 106 };
            }
            return Orient(img, orientation);
        }
        catch { return null; }
    }

    /// <summary>
    /// Sharp thumbnail, <paramref name="width"/> px wide: from the ~1616px preview inside the ARW, else the camera JPG,
    /// else the video's THMBNL jpg. Falls back to the quick thumbnail.
    /// </summary>
    public static PixelImage? LoadSharpThumbnail(MediaItem item, int width)
    {
        try
        {
            if (item.Kind != MediaKind.Photo)
                return item.ThumbnailSource is { } th ? DecodeFileToWidth(th, width) : null;
            if (item.RawFile is { } raw && EmbeddedJpeg.LargestPreview(raw, out var o) is { } bytes)
                return Orient(DecodeToWidth(bytes, width), o);
            if (item.JpegFile is { } jpg)
            {
                EmbeddedJpeg.Thumbnail(jpg, out var orientation); // only reads the EXIF header
                return Orient(DecodeFileToWidth(jpg, width), orientation);
            }
        }
        catch { }
        return LoadQuickThumbnail(item);
    }

    /// <summary>Screen-size preview, upright: camera JPG, else the largest preview inside the ARW. Null if undecodable.</summary>
    public static PixelImage? LoadPreview(MediaItem item, int maxSide = 2560)
    {
        try
        {
            if (item.JpegFile is { } jpg)
            {
                EmbeddedJpeg.Thumbnail(jpg, out var orientation);
                return Orient(DecodeFileToMaxSide(jpg, maxSide), orientation);
            }
            if (item.RawFile is { } raw && EmbeddedJpeg.LargestPreview(raw, out var o) is { } bytes)
                return Orient(DecodeToMaxSide(bytes, maxSide), o);
        }
        catch { }
        return null;
    }
}
