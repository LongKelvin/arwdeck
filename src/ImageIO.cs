using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using A6400MediaManager.Core;

namespace A6400MediaManager;

/// <summary>Decoded BGRA32 pixels.</summary>
public sealed class PixelImage
{
    public required byte[] Pixels { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public int Stride => Width * 4;

    public PixelImage Copy() => new() { Pixels = (byte[])Pixels.Clone(), Width = Width, Height = Height };

    public BitmapSource ToBitmap()
    {
        var b = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Pixels, Stride);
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

    /// <summary>Clockwise rotation by a multiple of 90°, done directly on the pixel array (one copy, no WPF round trip).</summary>
    public PixelImage Rotated(int angle)
    {
        angle = ((angle % 360) + 360) % 360;
        if (angle == 0) return this;
        int w = Width, h = Height;
        int nw = angle == 180 ? w : h, nh = angle == 180 ? h : w;
        var src = Pixels;
        var dst = GC.AllocateUninitializedArray<byte>(nw * nh * 4);
        Parallel.For(0, h, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * w * 4, w * 4));
            var d = MemoryMarshal.Cast<byte, uint>(dst.AsSpan());
            switch (angle)
            {
                case 90:  for (int x = 0; x < w; x++) d[x * nw + (h - 1 - y)] = s[x]; break;            // (x,y) -> (h-1-y, x)
                case 180: for (int x = 0; x < w; x++) d[(h - 1 - y) * nw + (w - 1 - x)] = s[x]; break;  // (x,y) -> (w-1-x, h-1-y)
                default:  for (int x = 0; x < w; x++) d[(w - 1 - x) * nw + y] = s[x]; break;            // 270: (x,y) -> (y, w-1-x)
            }
        });
        return new PixelImage { Pixels = dst, Width = nw, Height = nh };
    }

    public PixelImage Downscaled(int maxSide)
    {
        double k = Math.Min(1.0, (double)maxSide / Math.Max(Width, Height));
        if (k >= 1) return this;
        return From(new TransformedBitmap(ToBitmap(), new ScaleTransform(k, k)));
    }
}

public static class ImageIO
{
    // ------------------------------------------------------------------ RAW developer (bionz-cli)

    static readonly Lazy<string?> BionzPath = new(() =>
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
    public static string? Bionz => BionzPath.Value;

    /// <summary>One RAW develop at a time: bionz-cli runs on the GPU and is fastest serialised.</summary>
    static readonly SemaphoreSlim RawGate = new(1, 1);

    public static string? RawFile(MediaItem item) => item.Files.FirstOrDefault(f => f.EndsWith(".ARW", StringComparison.OrdinalIgnoreCase));
    public static string? JpegFile(MediaItem item) => item.Files.FirstOrDefault(MediaItem.IsJpeg);

    /// <summary>Resolves Auto / impossible choices to what will really be used for this shot.</summary>
    public static SourceMode Effective(MediaItem item, SourceMode wanted)
    {
        bool raw = RawFile(item) != null, jpg = JpegFile(item) != null;
        return wanted switch
        {
            SourceMode.CameraJpeg or SourceMode.Auto when jpg => SourceMode.CameraJpeg,
            SourceMode.RawMatched when raw && jpg => SourceMode.RawMatched,
            SourceMode.RawStock or SourceMode.RawMatched when raw => SourceMode.RawStock,
            _ => jpg ? SourceMode.CameraJpeg : SourceMode.RawStock,
        };
    }

    public static bool IsRaw(SourceMode effective) => effective is SourceMode.RawMatched or SourceMode.RawStock;

    public static string Describe(SourceMode m) => m switch
    {
        SourceMode.Auto => "Auto (camera JPG when available)",
        SourceMode.CameraJpeg => "Camera JPG",
        SourceMode.RawMatched => "RAW → matched to camera colours (best for looks)",
        SourceMode.RawStock => "RAW → Sony stock develop (no matching)",
        _ => m.ToString(),
    };

    // RAW->JPG colour fits are cheap but need the JPG decoded: cache per shot for preview + export.
    static readonly ConcurrentDictionary<string, ColorMatch> MatchCache = new();

    // ------------------------------------------------------------------ loading

    /// <summary>
    /// Loads a photo upright (EXIF orientation + user rotation applied) from the source the settings ask for.
    /// maxSide = 0 means full resolution.
    /// </summary>
    public static PixelImage Load(MediaItem item, EditSettings s, int maxSide, CancellationToken ct = default)
    {
        var mode = Effective(item, s.Source);
        PixelImage img;
        int orientation;

        if (IsRaw(mode))
        {
            var raw = RawFile(item)!;
            EmbeddedJpeg.Thumbnail(raw, out orientation);
            img = PixelImage.From(DevelopRaw(raw, maxSide, ct));
            if (mode == SourceMode.RawMatched)
            {
                var match = MatchCache.GetOrAdd(item.Key, _ =>
                {
                    // Fit on a medium-size develop of both: framing is identical (both unrotated sensor orientation).
                    var rawSmall = maxSide is > 0 and <= 1800 ? img : PixelImage.From(DevelopRaw(raw, 1500, ct));
                    var jpgSmall = PixelImage.From(DecodeJpeg(JpegFile(item)!, 1500));
                    return ColorMatch.Fit(rawSmall.Pixels, rawSmall.Width, rawSmall.Height, jpgSmall.Pixels, jpgSmall.Width, jpgSmall.Height);
                });
                match.Apply(img.Pixels, img.Width, img.Height, img.Stride);
            }
        }
        else
        {
            var file = JpegFile(item) ?? item.PrimaryFile;
            EmbeddedJpeg.Thumbnail(file, out orientation);
            img = DecodeJpegPixels(file, maxSide);
        }

        int angle = (orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } + s.Rotation) % 360;
        return img.Rotated(angle);
    }

    /// <summary>
    /// Decodes a JPEG straight into BGRA pixels (stored orientation). Full size streams from the file through
    /// WIC without a cached copy: for a 24 MP photo that avoids ~100 MB of native cache plus the 10 MB file buffer.
    /// </summary>
    public static PixelImage DecodeJpegPixels(string path, int maxSide)
    {
        if (maxSide > 0) return PixelImage.From(DecodeJpeg(path, maxSide));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = GC.AllocateUninitializedArray<byte>(w * h * 4);
        conv.CopyPixels(px, w * 4, 0);
        return new PixelImage { Pixels = px, Width = w, Height = h };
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

    static BitmapSource DevelopRaw(string arw, int maxSide, CancellationToken ct)
    {
        var bionz = Bionz;
        if (bionz == null)
        {
            // No developer available: fall back to the ~1616 px preview embedded in the ARW.
            var bytes = EmbeddedJpeg.LargestPreview(arw, out _) ?? throw new InvalidOperationException("No RAW developer and no embedded preview.");
            return ItemViewModel.Decode(bytes, 0);
        }

        RawGate.Wait(ct);
        var tmp = Path.Combine(Path.GetTempPath(), "a6400mm-" + Guid.NewGuid().ToString("N") + ".png");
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
            while (!p.WaitForExit(100))
                if (ct.IsCancellationRequested) { try { p.Kill(); } catch { } ct.ThrowIfCancellationRequested(); }
            if (p.ExitCode != 0 || !File.Exists(tmp))
                throw new InvalidOperationException("bionz-cli failed: " + errTask.Result.Trim());

            var bytes = File.ReadAllBytes(tmp);
            var dec = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var f = dec.Frames[0];
            f.Freeze();
            return f;
        }
        finally
        {
            RawGate.Release();
            try { File.Delete(tmp); } catch { }
        }
    }
}
