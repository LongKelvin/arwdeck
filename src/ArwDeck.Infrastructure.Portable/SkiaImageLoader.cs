using System.Collections.Concurrent;
using System.Diagnostics;
using ImageMagick;

namespace ArwDeck.Infrastructure;

/// <summary>
/// Cross-platform <see cref="IImageLoader"/>: Skia JPEG decoding, and the same source rules as WicImageLoader.
/// RAW: bionz-cli when available (Windows, or a wrapper given by ARWDECK_BIONZ, e.g. one that runs it under Wine),
/// else the ~1616 px preview embedded in the ARW.
/// </summary>
public sealed class SkiaImageLoader : IImageLoader
{
    readonly Lazy<string?> _bionzPath = new(() =>
    {
        if (Environment.GetEnvironmentVariable("ARWDECK_BIONZ") is { Length: > 0 } custom && File.Exists(custom)) return custom;
        if (!OperatingSystem.IsWindows()) return null;
        string[] candidates =
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "bionz-cli.exe"),
            Path.Combine(AppContext.BaseDirectory, "bionz-cli.exe"),
        };
        return candidates.FirstOrDefault(File.Exists);
    });

    public string? Bionz => _bionzPath.Value;
    public bool HasRawDeveloper => Bionz != null;
    public int RawSlots { get; } = Math.Clamp(Environment.ProcessorCount / 8, 1, 3);
    readonly SemaphoreSlim _rawGate;
    readonly ConcurrentDictionary<string, ColorMatch> _matchCache = new();

    public SkiaImageLoader() => _rawGate = new(RawSlots, RawSlots);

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
            if (mode == SourceMode.RawMatched && item.JpegFile != null)
            {
                var match = _matchCache.GetOrAdd(item.Key, _ =>
                {
                    var rawSmall = maxSide is > 0 and <= 1800 ? img : img.BoxDownscaled((int)Math.Round(Math.Max(img.Width, img.Height) / 1500.0));
                    var jpgSmall = SkiaBitmaps.DecodeFileToMaxSide(item.JpegFile!, 1500);
                    return ColorMatch.Fit(rawSmall.Pixels, rawSmall.Width, rawSmall.Height, jpgSmall.Pixels, jpgSmall.Width, jpgSmall.Height);
                });
                match.Apply(img.Pixels, img.Width, img.Height, img.Stride);
            }
        }
        else
        {
            var file = item.JpegFile ?? item.PrimaryFile;
            EmbeddedJpeg.Thumbnail(file, out orientation);
            img = SkiaBitmaps.DecodeFileToMaxSide(file, maxSide);
        }

        int angle = (orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } + s.Rotation) % 360;
        var upright = img.Rotated(angle);
        if (upright != img) PixelPool.Return(img.Pixels);
        return upright;
    }

    PixelImage DevelopRaw(string arw, int maxSide, CancellationToken ct)
    {
        var bionz = Bionz;
        if (bionz == null)
        {
            var bytes = EmbeddedJpeg.LargestPreview(arw, out _) ?? throw new InvalidOperationException("No RAW developer and no embedded preview.");
            return SkiaBitmaps.DecodeToMaxSide(bytes, maxSide);
        }

        var tmp = Path.Combine(Path.GetTempPath(), "arwdeck-" + Guid.NewGuid().ToString("N") + ".tif");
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
            finally { _rawGate.Release(); }

            // Skia has no TIFF decoder: Magick reads it straight into BGRA.
            using var mi = new MagickImage(tmp);
            mi.Depth = 8;
            var px = mi.GetPixelsUnsafe().ToByteArray(PixelMapping.BGRA)!;
            return new PixelImage { Pixels = px, Width = (int)mi.Width, Height = (int)mi.Height };
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }
}
