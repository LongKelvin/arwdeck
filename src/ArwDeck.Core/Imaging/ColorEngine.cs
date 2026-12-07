namespace ArwDeck.Core;

/// <summary>Which file a photo is developed from.</summary>
public enum SourceMode
{
    /// <summary>Camera JPG if the shot has one, otherwise RAW matched/stock.</summary>
    Auto,
    /// <summary>The in-camera JPEG (what the looks were designed on).</summary>
    CameraJpeg,
    /// <summary>RAW developed by bionz-cli, then colour-matched to the camera JPG twin. Best for looks on RAW.</summary>
    RawMatched,
    /// <summary>RAW developed by bionz-cli with Sony stock colour, no matching.</summary>
    RawStock,
}

/// <summary>Non-destructive edit recipe for one photo. Slider values are -100..100 unless noted.</summary>
public sealed class EditSettings
{
    public double Exposure { get; set; }      // EV, -3..+3
    public double Contrast { get; set; }
    public double Highlights { get; set; }
    public double Shadows { get; set; }
    public double Whites { get; set; }
    public double Blacks { get; set; }
    public double Temperature { get; set; }   // + warmer
    public double Tint { get; set; }          // + magenta
    public double Vibrance { get; set; }
    public double Saturation { get; set; }
    public string? LutPath { get; set; }      // null = no look
    public double LutStrength { get; set; } = 100; // 0..100
    public int Rotation { get; set; }         // extra user rotation, 0/90/180/270 (on top of EXIF)
    public bool FlipH { get; set; }           // mirror left-right, after rotation
    public bool FlipV { get; set; }           // mirror top-bottom, after rotation
    /// <summary>Crop, as fractions of the picture after rotation and flip. Order: load, rotate, flip, crop, colour.</summary>
    public CropRect Crop { get; set; } = CropRect.Full;
    public SourceMode Source { get; set; } = SourceMode.Auto;

    public EditSettings Clone() => (EditSettings)MemberwiseClone();

    public bool IsDefault =>
        Exposure == 0 && Contrast == 0 && Highlights == 0 && Shadows == 0 && Whites == 0 && Blacks == 0 &&
        Temperature == 0 && Tint == 0 && Vibrance == 0 && Saturation == 0 && LutPath == null && Rotation == 0 &&
        !FlipH && !FlipV && Crop.IsFull;

    /// <summary>Same look, keeping per-photo rotation (source is copied too).</summary>
    public void CopyLookFrom(EditSettings o)
    {
        Exposure = o.Exposure; Contrast = o.Contrast; Highlights = o.Highlights; Shadows = o.Shadows;
        Whites = o.Whites; Blacks = o.Blacks; Temperature = o.Temperature; Tint = o.Tint;
        Vibrance = o.Vibrance; Saturation = o.Saturation; LutPath = o.LutPath; LutStrength = o.LutStrength; Source = o.Source;
    }
}

/// <summary>
/// Pixel pipeline (input is display-referred sRGB, like the camera JPEG and the LUTs' domain):
///   per channel: sRGB -> linear -> white balance, exposure -> sRGB -> tone curve
///                (contrast, highlights, shadows, whites, blacks)       [folded into 3 x 256 tables]
///   per pixel:   vibrance / saturation around luma -> 3D LUT (blended by strength)
/// </summary>
public static class ColorEngine
{
    internal static readonly float[] SrgbToLinear = Enumerable.Range(0, 256).Select(i =>
    {
        double c = i / 255.0;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }).ToArray();

    static double LinearToSrgb(double l) =>
        l <= 0 ? 0 : l >= 1 ? 1 : l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055;

    /// <summary>Per-channel tables mapping input byte -> output value 0..1, in B,G,R order.</summary>
    public static float[][] BuildChannelTables(EditSettings s)
    {
        double ev = Math.Pow(2, s.Exposure);
        double t = s.Temperature / 100.0, tint = s.Tint / 100.0;
        // gentle white balance gains in linear light, normalised to keep brightness roughly constant
        double gr = 1 + 0.30 * t + 0.10 * tint, gg = 1 - 0.25 * tint, gb = 1 - 0.30 * t + 0.10 * tint;
        double norm = 0.2126 * gr + 0.7152 * gg + 0.0722 * gb;
        var gains = new[] { gb / norm, gg / norm, gr / norm }; // B,G,R

        double p = Math.Exp(s.Contrast / 100.0 * 0.85);
        double h = s.Highlights / 100.0, sh = s.Shadows / 100.0, wh = s.Whites / 100.0, bl = s.Blacks / 100.0;

        var tables = new float[3][];
        for (int c = 0; c < 3; c++)
        {
            var tab = new float[256];
            for (int i = 0; i < 256; i++)
            {
                double x = LinearToSrgb(SrgbToLinear[i] * gains[c] * ev);
                // contrast: symmetric power S-curve around mid grey
                x = x < 0.5 ? 0.5 * Math.Pow(2 * x, p) : 1 - 0.5 * Math.Pow(2 - 2 * x, p);
                // region weights peak in their tonal range and fade to 0 at the ends
                // x^3(1-x) peaks at 0.75 (value 0.105), x(1-x)^3 at 0.25: normalise to 1
                x += h * 0.30 * (x * x * x * (1 - x)) / 0.10546875;
                x += sh * 0.30 * (x * (1 - x) * (1 - x) * (1 - x)) / 0.10546875;
                x += wh * 0.20 * Math.Pow(x, 3);
                x += bl * 0.15 * Math.Pow(1 - x, 3);
                tab[i] = (float)Math.Clamp(x, 0, 1);
            }
            tables[c] = tab;
        }
        return tables;
    }

    /// <summary>Applies the recipe in place to a BGRA32 buffer.</summary>
    public static void Apply(byte[] bgra, int width, int height, int stride, EditSettings s, CubeLut? lut) =>
        Apply(bgra, bgra, width, height, stride, s, lut);

    /// <summary>Renders <paramref name="src"/> into <paramref name="dst"/> (same size; may be the same array). Alpha is copied.</summary>
    public static void Apply(byte[] src, byte[] dst, int width, int height, int stride, EditSettings s, CubeLut? lut)
    {
        var tabs = BuildChannelTables(s);
        float[] tB = tabs[0], tG = tabs[1], tR = tabs[2];
        float sat = (float)(1 + s.Saturation / 100.0);
        float vib = (float)(s.Vibrance / 100.0);
        float strength = lut == null ? 0 : (float)Math.Clamp(s.LutStrength / 100.0, 0, 1);
        bool doSat = sat != 1 || vib != 0;

        Parallel.For(0, height, y =>
        {
            var sp = src.AsSpan(y * stride, width * 4);
            var dp = dst.AsSpan(y * stride, width * 4);
            for (int i = 0; i < sp.Length; i += 4)
            {
                float b = tB[sp[i]], g = tG[sp[i + 1]], r = tR[sp[i + 2]];

                if (doSat)
                {
                    float luma = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    float max = MathF.Max(r, MathF.Max(g, b)), min = MathF.Min(r, MathF.Min(g, b));
                    float k = sat * (1 + vib * (1 - (max - min)) * (vib > 0 ? 1f : 0.6f));
                    r = luma + (r - luma) * k; g = luma + (g - luma) * k; b = luma + (b - luma) * k;
                    r = Clamp01(r); g = Clamp01(g); b = Clamp01(b);
                }

                if (strength > 0)
                {
                    lut!.Sample(r, g, b, out var lr, out var lg, out var lb);
                    r += (lr - r) * strength; g += (lg - g) * strength; b += (lb - b) * strength;
                }

                dp[i] = ToByte(b); dp[i + 1] = ToByte(g); dp[i + 2] = ToByte(r); dp[i + 3] = sp[i + 3];
            }
        });
    }

    static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    static byte ToByte(float v) => (byte)(v <= 0 ? 0 : v >= 1 ? 255 : v * 255 + 0.5f);
}
