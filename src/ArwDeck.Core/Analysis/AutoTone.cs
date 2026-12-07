namespace ArwDeck.Core;

public sealed record AutoToneOptions
{
    /// <summary>Where the median luma should land (sRGB, 0..1).</summary>
    public double TargetMedian { get; init; } = 0.45;
    /// <summary>How far to move the median toward the target (0..1): low-key and high-key shots are often meant that way.</summary>
    public double Strength { get; init; } = 0.75;
    /// <summary>Largest exposure change, EV. Scene-aware callers lower the boost for night shots.</summary>
    public double MaxEv { get; init; } = 1.5;
    /// <summary>How much of the measured colour cast to remove (0..1). Camera white balance is usually intended (sunsets, tungsten).</summary>
    public double WhiteBalanceStrength { get; init; } = 0.5;
    /// <summary>Largest Temperature / Tint change (slider units; 20 ≈ a 6 % channel gain).</summary>
    public double MaxWhiteBalance { get; init; } = 20;
    /// <summary>Extra share of pixels the exposure may push into clipping.</summary>
    public double MaxNewClipping { get; init; } = 0.005;
}

/// <summary>Suggested slider values. <see cref="ApplyTo"/> leaves the look, geometry and source alone.</summary>
public sealed record AutoToneResult(
    double Exposure, double Contrast, double Highlights, double Shadows, double Whites, double Blacks, double Temperature, double Tint)
{
    public void ApplyTo(EditSettings s)
    {
        s.Exposure = Exposure; s.Contrast = Contrast; s.Highlights = Highlights; s.Shadows = Shadows;
        s.Whites = Whites; s.Blacks = Blacks; s.Temperature = Temperature; s.Tint = Tint;
    }
}

/// <summary>
/// Auto exposure and tone from <see cref="ToneStats"/>. Each step runs the photo's histogram through the colour engine's real
/// tone tables (<see cref="ColorEngine.BuildChannelTables"/>), so the suggested values do exactly what they were chosen for.
/// </summary>
public static class AutoTone
{
    const double ShadowFloor = 0.05, HighlightRoof = 0.92, WhitePoint = 0.92, BlackPoint = 0.04, MinSpread = 0.55;

    public static AutoToneResult Suggest(ToneStats stats, AutoToneOptions? options = null)
    {
        var o = options ?? new AutoToneOptions();
        var s = new EditSettings();
        if (stats.Count == 0) return Result(s);

        // 1. White balance: grey world on the midtones, partly applied.
        if (stats.MidFraction > 0.1 && stats.MidR > 0 && stats.MidG > 0 && stats.MidB > 0)
        {
            double q = stats.MidR / stats.MidB;                        // > 1: warm cast
            double t = (1 / q - 1) / (0.30 * (1 / q + 1));             // inverts the engine's gains (1 ± 0.30 t)
            double m = stats.MidG / ((stats.MidR + stats.MidB) / 2);   // > 1: green cast
            double tint = (1 - 1 / m) / (0.25 + 0.10 / m);             // inverts (1 - 0.25 tint) / (1 + 0.10 tint)
            s.Temperature = Math.Round(Math.Clamp(100 * t * o.WhiteBalanceStrength, -o.MaxWhiteBalance, o.MaxWhiteBalance));
            s.Tint = Math.Round(Math.Clamp(100 * tint * o.WhiteBalanceStrength, -o.MaxWhiteBalance, o.MaxWhiteBalance));
        }

        // 2. Exposure: median toward the target, then back off if it blows out more than allowed.
        double target = stats.P50 + o.Strength * (o.TargetMedian - stats.P50);
        double lo = -o.MaxEv, hi = o.MaxEv;
        for (int i = 0; i < 24; i++)
        {
            s.Exposure = (lo + hi) / 2;
            if (Simulate(stats, s).P50 < target) lo = s.Exposure; else hi = s.Exposure;
        }
        s.Exposure = RoundEv((lo + hi) / 2);
        var neutral = new EditSettings();
        double baseClip = Clipped(stats, neutral), baseCrush = Crushed(stats, neutral);
        bool Safe(EditSettings e) => Clipped(stats, e) - baseClip <= o.MaxNewClipping && Crushed(stats, e) - baseCrush <= o.MaxNewClipping;
        while (s.Exposure > 0 && !Safe(s)) s.Exposure = RoundEv(s.Exposure - 0.05);

        // 3. Tone sliders, each moved only as far as needed (steps of 5) and never into new clipping at either end.
        Step(stats, s, (e, v) => e.Shadows = v, 35, m => m.P5 >= ShadowFloor, Safe);
        Step(stats, s, (e, v) => e.Highlights = v, -60, m => m.P95 <= HighlightRoof, Safe);
        Step(stats, s, (e, v) => e.Whites = v, 40, m => m.P99 >= WhitePoint, Safe);
        Step(stats, s, (e, v) => e.Blacks = v, -40, m => m.P1 <= BlackPoint, Safe);
        Step(stats, s, (e, v) => e.Contrast = v, 30, m => m.P95 - m.P5 >= MinSpread, Safe);

        return Result(s);
    }

    static AutoToneResult Result(EditSettings s) =>
        new(s.Exposure, s.Contrast, s.Highlights, s.Shadows, s.Whites, s.Blacks, s.Temperature, s.Tint);

    static double RoundEv(double ev) => Math.Round(ev * 20) / 20;

    /// <summary>
    /// Moves one slider from 0 toward <paramref name="limit"/> until <paramref name="done"/> holds; stops at the limit, or one step
    /// back as soon as a step is no longer <paramref name="safe"/>.
    /// </summary>
    static void Step(ToneStats stats, EditSettings s, Action<EditSettings, double> set, double limit, Func<Mapped, bool> done, Func<EditSettings, bool> safe)
    {
        double dir = Math.Sign(limit), prev = 0;
        for (double v = 0; dir * (limit - v) >= 0; prev = v, v += 5 * dir)
        {
            set(s, v);
            if (v != 0 && !safe(s)) { set(s, prev); return; }
            if (done(Simulate(stats, s))) return;
        }
    }

    readonly record struct Mapped(double P1, double P5, double P50, double P95, double P99);

    /// <summary>Luma each histogram bin ends up at under <paramref name="s"/> (neutral pixels; white balance included).</summary>
    static double[] MapBins(EditSettings s)
    {
        var t = ColorEngine.BuildChannelTables(s); // B, G, R
        var m = new double[256];
        for (int i = 0; i < 256; i++) m[i] = 0.0722 * t[0][i] + 0.7152 * t[1][i] + 0.2126 * t[2][i];
        return m;
    }

    static Mapped Simulate(ToneStats stats, EditSettings s)
    {
        var map = MapBins(s);
        var hist = new long[256];
        for (int i = 0; i < 256; i++) hist[(int)Math.Round(map[i] * 255)] += stats.Histogram[i];
        double P(double p) => ToneStats.Percentile(hist, stats.Count, p);
        return new Mapped(P(0.01), P(0.05), P(0.50), P(0.95), P(0.99));
    }

    /// <summary>Share of pixels whose brightest channel lands at 254+ (blown), through the brightest channel's table.</summary>
    static double Clipped(ToneStats stats, EditSettings s)
    {
        var t = ColorEngine.BuildChannelTables(s);
        long n = 0;
        for (int i = 0; i < 256; i++)
            if (Math.Max(t[0][i], Math.Max(t[1][i], t[2][i])) * 255 >= 253.5) n += stats.MaxChannelHistogram[i];
        return (double)n / stats.Count;
    }

    /// <summary>Share of pixels whose luma lands at 2 or below (crushed).</summary>
    static double Crushed(ToneStats stats, EditSettings s)
    {
        var map = MapBins(s);
        long n = 0;
        for (int i = 0; i < 256; i++) if (map[i] * 255 < 2.5) n += stats.Histogram[i];
        return (double)n / stats.Count;
    }
}
