using ArwDeck.Core;

namespace ArwDeck.Core.Tests;

/// <summary>Deterministic synthetic photos: random hard-edged shapes on a gradient, plus variants of them.</summary>
static class TestImages
{
    public static PixelImage Scene(int seed, int w = 640, int h = 427)
    {
        var rnd = new Random(seed);
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                Set(px, w, x, y, (byte)(40 + 150 * x / w), (byte)(60 + 120 * y / h), (byte)(90 + 80 * (x + y) / (w + h)));
        for (int k = 0; k < 25; k++)
        {
            int x0 = rnd.Next(w), y0 = rnd.Next(h), rw = rnd.Next(20, w / 3), rh = rnd.Next(20, h / 3);
            byte r = (byte)rnd.Next(256), g = (byte)rnd.Next(256), b = (byte)rnd.Next(256);
            for (int y = y0; y < Math.Min(h, y0 + rh); y++)
                for (int x = x0; x < Math.Min(w, x0 + rw); x++) Set(px, w, x, y, r, g, b);
        }
        return new PixelImage { Pixels = px, Width = w, Height = h };
    }

    public static PixelImage Uniform(byte r, byte g, byte b, int w = 64, int h = 64)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Set(px, w, x, y, r, g, b);
        return new PixelImage { Pixels = px, Width = w, Height = h };
    }

    /// <summary>Box blur (separable, repeated twice ≈ a soft Gaussian).</summary>
    public static PixelImage Blurred(PixelImage img, int radius)
    {
        var a = (byte[])img.Pixels.Clone();
        for (int pass = 0; pass < 2; pass++) { a = Box(a, img.Width, img.Height, radius, true); a = Box(a, img.Width, img.Height, radius, false); }
        return new PixelImage { Pixels = a, Width = img.Width, Height = img.Height };
    }

    /// <summary>Per-channel multiply (then clamp): exposure changes and colour casts.</summary>
    public static PixelImage Scaled(PixelImage img, double r, double g, double b)
    {
        var px = (byte[])img.Pixels.Clone();
        for (int i = 0; i < px.Length; i += 4)
        {
            px[i] = Clamp(px[i] * b); px[i + 1] = Clamp(px[i + 1] * g); px[i + 2] = Clamp(px[i + 2] * r);
        }
        return new PixelImage { Pixels = px, Width = img.Width, Height = img.Height };
    }

    public static PixelImage Scaled(PixelImage img, double k) => Scaled(img, k, k, k);

    static byte Clamp(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    static void Set(byte[] px, int w, int x, int y, byte r, byte g, byte b)
    {
        int i = (y * w + x) * 4;
        px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255;
    }

    static byte[] Box(byte[] src, int w, int h, int r, bool horizontal)
    {
        var dst = new byte[src.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0, n = 0;
                    for (int d = -r; d <= r; d++)
                    {
                        int sx = horizontal ? Math.Clamp(x + d, 0, w - 1) : x, sy = horizontal ? y : Math.Clamp(y + d, 0, h - 1);
                        sum += src[(sy * w + sx) * 4 + c]; n++;
                    }
                    dst[(y * w + x) * 4 + c] = (byte)(sum / n);
                }
        return dst;
    }
}
