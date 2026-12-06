using System.Runtime.InteropServices;

namespace SonyMediaManager.Core;

/// <summary>Decoded BGRA32 pixels.</summary>
public sealed class PixelImage
{
    public required byte[] Pixels { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public int Stride => Width * 4;

    public PixelImage Copy() => new() { Pixels = (byte[])Pixels.Clone(), Width = Width, Height = Height };

    /// <summary>Clockwise rotation by a multiple of 90°, done directly on the pixel array (one copy, no WPF round trip).</summary>
    public PixelImage Rotated(int angle)
    {
        angle = ((angle % 360) + 360) % 360;
        if (angle == 0) return this;
        int w = Width, h = Height;
        int nw = angle == 180 ? w : h, nh = angle == 180 ? h : w;
        var src = Pixels;
        var dst = PixelPool.Rent(nw * nh * 4);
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

    /// <summary>Averages factor×factor blocks (fast, and exactly what colour statistics need).</summary>
    public PixelImage BoxDownscaled(int factor)
    {
        if (factor <= 1) return this;
        int w = Width / factor, h = Height / factor, sw = Width * 4;
        var src = Pixels;
        var dst = new byte[w * h * 4];
        int area = factor * factor;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int b = 0, g = 0, r = 0;
                for (int dy = 0; dy < factor; dy++)
                {
                    int i = (y * factor + dy) * sw + x * factor * 4;
                    for (int dx = 0; dx < factor; dx++, i += 4) { b += src[i]; g += src[i + 1]; r += src[i + 2]; }
                }
                int o = (y * w + x) * 4;
                dst[o] = (byte)((b + area / 2) / area); dst[o + 1] = (byte)((g + area / 2) / area); dst[o + 2] = (byte)((r + area / 2) / area); dst[o + 3] = 255;
            }
        });
        return new PixelImage { Pixels = dst, Width = w, Height = h };
    }
}
