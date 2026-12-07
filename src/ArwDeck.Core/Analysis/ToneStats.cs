namespace ArwDeck.Core;

/// <summary>
/// Tonal statistics of one photo: the luma histogram and what is read off it, clipping, and the colour cast of the midtones.
/// Luma values are sRGB-encoded 0..1 (what the sliders and the tone curve work on).
/// </summary>
public sealed class ToneStats
{
    /// <summary>256-bin histogram of Rec. 709 luma.</summary>
    public required long[] Histogram { get; init; }
    /// <summary>256-bin histogram of each pixel's brightest channel (what clips first: a red flower blows out long before its luma does).</summary>
    public required long[] MaxChannelHistogram { get; init; }
    public long Count { get; init; }
    public double Mean { get; init; }
    public double P1 { get; init; }
    public double P5 { get; init; }
    public double P50 { get; init; }
    public double P95 { get; init; }
    public double P99 { get; init; }
    /// <summary>Fraction of pixels with a channel at 254+ (blown).</summary>
    public double ClippedHighlights { get; init; }
    /// <summary>Fraction of pixels with luma at 2 or below (crushed).</summary>
    public double ClippedShadows { get; init; }
    /// <summary>
    /// Mean linear R, G, B of the near-neutral midtones (luma 0.2..0.8, low saturation): the colour cast estimate. Only
    /// near-grey pixels count, so a green landscape or a blue sky is not mistaken for a cast; a cast of up to about
    /// 1.5× between channels still passes the filter.
    /// </summary>
    public double MidR { get; init; }
    public double MidG { get; init; }
    public double MidB { get; init; }
    /// <summary>Fraction of pixels that counted as near-neutral midtones (a small value means the cast estimate is unreliable).</summary>
    public double MidFraction { get; init; }

    /// <summary>Reads the statistics from a BGRA image, sampling at most ~1 M pixels.</summary>
    public static ToneStats Measure(PixelImage img)
    {
        var hist = new long[256];
        var maxHist = new long[256];
        long count = 0, clipHi = 0, mid = 0;
        double sum = 0, mr = 0, mg = 0, mb = 0;
        var lin = ColorEngine.SrgbToLinear;
        var px = img.Pixels;
        int step = Math.Max(1, (int)Math.Sqrt((double)img.Width * img.Height / 1_000_000));

        for (int y = 0; y < img.Height; y += step)
        {
            int row = y * img.Stride;
            for (int x = 0; x < img.Width; x += step)
            {
                int i = row + x * 4;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                int l = (54 * r + 183 * g + 19 * b + 128) >> 8; // Rec. 709 weights in 1/256ths (they sum to 256)
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                hist[l]++; maxHist[max]++; count++; sum += l;
                if (max >= 254) clipHi++;
                if (l is >= 51 and <= 204 && (max - min) * 10 <= max * 4) { mid++; mr += lin[r]; mg += lin[g]; mb += lin[b]; }
            }
        }

        return new ToneStats
        {
            Histogram = hist,
            MaxChannelHistogram = maxHist,
            Count = count,
            Mean = count == 0 ? 0 : sum / count / 255.0,
            P1 = Percentile(hist, count, 0.01),
            P5 = Percentile(hist, count, 0.05),
            P50 = Percentile(hist, count, 0.50),
            P95 = Percentile(hist, count, 0.95),
            P99 = Percentile(hist, count, 0.99),
            ClippedHighlights = count == 0 ? 0 : (double)clipHi / count,
            ClippedShadows = count == 0 ? 0 : (double)(hist[0] + hist[1] + hist[2]) / count,
            MidR = mid == 0 ? 0 : mr / mid,
            MidG = mid == 0 ? 0 : mg / mid,
            MidB = mid == 0 ? 0 : mb / mid,
            MidFraction = count == 0 ? 0 : (double)mid / count,
        };
    }

    /// <summary>The luma (0..1) below which <paramref name="p"/> of the pixels fall.</summary>
    public static double Percentile(long[] hist, long count, double p)
    {
        if (count == 0) return 0;
        long target = (long)Math.Ceiling(p * count), seen = 0;
        for (int i = 0; i < hist.Length; i++)
        {
            seen += hist[i];
            if (seen >= target && seen > 0) return i / (double)(hist.Length - 1);
        }
        return 1;
    }
}
