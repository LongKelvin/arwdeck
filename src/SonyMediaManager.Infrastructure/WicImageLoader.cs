using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SonyMediaManager.Core;

namespace SonyMediaManager.Infrastructure;

/// <summary>WPF/WIC conversions for <see cref="PixelImage"/>.</summary>
public static class PixelImageWpf
{
    public static BitmapSource ToBitmap(this PixelImage img)
    {
        var b = BitmapSource.Create(img.Width, img.Height, 96, 96, PixelFormats.Bgra32, null, img.Pixels, img.Stride);
        b.Freeze();
        return b;
    }

    public static PixelImage From(BitmapSource src)
    {
        if (src.Format != PixelFormats.Bgra32) src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        return new PixelImage { Pixels = px, Width = w, Height = h };
    }

    public static PixelImage Downscaled(this PixelImage img, int maxSide)
    {
        double k = Math.Min(1.0, (double)maxSide / Math.Max(img.Width, img.Height));
        if (k >= 1) return img;
        return From(new TransformedBitmap(img.ToBitmap(), new ScaleTransform(k, k)));
    }
}

public sealed class WicImageLoader : IImageLoader
{
    // ------------------------------------------------------------------ RAW developer (bionz-cli)

    readonly Lazy<string?> _bionzPath = new(() =>
    {
        string[] candidates =
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "bionz-cli.exe"),
            Path.Combine(AppContext.BaseDirectory, "bionz-cli.exe"),
            @"C:\Workloads\camera\ilce-6400\sony-a6400-camset\a6400-lut-app\bin\bionz-cli.exe",
        };
        return candidates.FirstOrDefault(File.Exists);
    });

    /// <summary>bionz-cli.exe (ILCE-6400 stock colour model) if available, else null.</summary>
    public string? Bionz => _bionzPath.Value;
    public bool HasRawDeveloper => Bionz != null;

    /// <summary>
    /// Concurrent RAW develops. bionz-cli decodes the ARW on the CPU (~1 s) and runs the chain on the GPU (~0.7 s),
    /// so a few processes overlap well: measured 2.0 s/photo alone, 1.0 s with 3, 0.83 s with 4 (RTX 5060 Ti, 28 threads).
    /// </summary>
    public int RawSlots { get; } = Math.Clamp(Environment.ProcessorCount / 8, 1, 3);
    readonly SemaphoreSlim _rawGate;

    public WicImageLoader() => _rawGate = new(RawSlots, RawSlots);

    // RAW->JPG colour fits are cheap but need the JPG decoded: cache per shot for preview + export.
    readonly ConcurrentDictionary<string, ColorMatch> _matchCache = new();

    // ------------------------------------------------------------------ loading

    /// <summary>
    /// Loads a photo upright (EXIF orientation + user rotation applied) from the source the settings ask for.
    /// maxSide = 0 means full resolution.
    /// </summary>
    public PixelImage Load(MediaItem item, EditSettings s, int maxSide, CancellationToken ct = default)
    {
        var mode = SourceModes.Effective(item, s.Source);
        PixelImage img;
        int orientation;

        if (SourceModes.IsRaw(mode))
        {
            var raw = item.RawFile!;
            EmbeddedJpeg.Thumbnail(raw, out orientation);
            img = DevelopRaw(raw, maxSide, ct);
            if (mode == SourceMode.RawMatched)
            {
                var match = _matchCache.GetOrAdd(item.Key, _ =>
                {
                    // Fit on ~1500 px versions of both. For a full-size export the develop we already have is box-averaged
                    // down (one bionz run per photo instead of two); previews (<= 1800 px) use their develop as is.
                    var rawSmall = maxSide is > 0 and <= 1800 ? img : img.BoxDownscaled((int)Math.Round(Math.Max(img.Width, img.Height) / 1500.0));
                    var jpgSmall = PixelImageWpf.From(DecodeJpeg(item.JpegFile!, 1500));
                    return ColorMatch.Fit(rawSmall.Pixels, rawSmall.Width, rawSmall.Height, jpgSmall.Pixels, jpgSmall.Width, jpgSmall.Height);
                });
                match.Apply(img.Pixels, img.Width, img.Height, img.Stride);
            }
        }
        else
        {
            var file = item.JpegFile ?? item.PrimaryFile;
            EmbeddedJpeg.Thumbnail(file, out orientation);
            img = DecodeJpegPixels(file, maxSide);
        }

        int angle = (orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } + s.Rotation) % 360;
        var upright = img.Rotated(angle);
        if (upright != img) PixelPool.Return(img.Pixels);
        return upright;
    }

    /// <summary>
    /// Decodes a JPEG straight into BGRA pixels (stored orientation). Full size streams from the file through
    /// WIC without a cached copy: for a 24 MP photo that avoids ~100 MB of native cache plus the 10 MB file buffer.
    /// </summary>
    public static PixelImage DecodeJpegPixels(string path, int maxSide)
    {
        if (maxSide > 0) return PixelImageWpf.From(DecodeJpeg(path, maxSide));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        return CopyToPooled(frame);
    }

    /// <summary>Decodes a JPEG (stored orientation, not rotated). maxSide = 0 for full size.</summary>
    public static BitmapSource DecodeJpeg(string path, int maxSide)
    {
        var bytes = File.ReadAllBytes(path);
        var mem = new MemoryStream(bytes);
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.StreamSource = mem;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (maxSide > 0)
        {
            // JPEG DCT scaling in WIC: far faster than decoding 24 MP and shrinking.
            var probe = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (probe.PixelWidth >= probe.PixelHeight) bi.DecodePixelWidth = Math.Min(maxSide, probe.PixelWidth);
            else bi.DecodePixelHeight = Math.Min(maxSide, probe.PixelHeight);
        }
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    static PixelImage CopyToPooled(BitmapSource frame)
    {
        var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = PixelPool.Rent(w * h * 4);
        conv.CopyPixels(px, w * 4, 0);
        return new PixelImage { Pixels = px, Width = w, Height = h };
    }

    PixelImage DevelopRaw(string arw, int maxSide, CancellationToken ct)
    {
        var bionz = Bionz;
        if (bionz == null)
        {
            // No developer available: fall back to the ~1616 px preview embedded in the ARW.
            var bytes = EmbeddedJpeg.LargestPreview(arw, out _) ?? throw new InvalidOperationException("No RAW developer and no embedded preview.");
            return PixelImageWpf.From(WpfBitmaps.Decode(bytes, 0));
        }

        // Uncompressed TIFF: bionz-cli writes it slightly faster than PNG, and reading it back is a memcpy
        // instead of inflating ~40 MB of PNG.
        var tmp = Path.Combine(Path.GetTempPath(), "sonymm-" + Guid.NewGuid().ToString("N") + ".tif");
        try
        {
            _rawGate.Wait(ct);
            try
            {
                var psi = new ProcessStartInfo(bionz)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardError = true, RedirectStandardOutput = true,
                };
                foreach (var a in new[] { "render", arw, "--stock", "--max-side", maxSide.ToString(),
                                          "--demosaic", maxSide == 0 || maxSide > 3000 ? "directional" : "superpixel", "-o", tmp })
                    psi.ArgumentList.Add(a);
                using var p = Process.Start(psi)!;
                var errTask = p.StandardError.ReadToEndAsync();
                _ = p.StandardOutput.ReadToEndAsync();
                while (!p.WaitForExit(50))
                    if (ct.IsCancellationRequested) { try { p.Kill(); } catch { } ct.ThrowIfCancellationRequested(); }
                if (p.ExitCode != 0 || !File.Exists(tmp))
                    throw new InvalidOperationException("bionz-cli failed: " + errTask.Result.Trim());
            }
            finally { _rawGate.Release(); } // free the slot before the CPU-side read, so the next develop starts

            using var fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
            return CopyToPooled(BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]);
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }
}
