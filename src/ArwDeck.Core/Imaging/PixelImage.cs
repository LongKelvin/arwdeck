using System.Runtime.InteropServices;

namespace ArwDeck.Core;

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

    /// <summary>Mirrored copy (or this image when neither flag is set).</summary>
    public PixelImage Flipped(bool horizontal, bool vertical)
    {
        if (!horizontal && !vertical) return this;
        int w = Width, h = Height;
        var src = Pixels;
        var dst = PixelPool.Rent(w * h * 4);
        Parallel.For(0, h, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * w * 4, w * 4));
            var d = MemoryMarshal.Cast<byte, uint>(dst.AsSpan((vertical ? h - 1 - y : y) * w * 4, w * 4));
            if (horizontal) for (int x = 0; x < w; x++) d[w - 1 - x] = s[x];
            else s.CopyTo(d);
        });
        return new PixelImage { Pixels = dst, Width = w, Height = h };
    }

    /// <summary>The cropped region as a new image (or this image when the crop covers everything).</summary>
    public PixelImage Cropped(CropRect crop)
    {
        if (crop.IsFull) return this;
        var (x0, y0, cw, ch) = crop.ToPixels(Width, Height);
        if (cw == Width && ch == Height) return this;
        var src = Pixels;
        int stride = Stride;
        var dst = PixelPool.Rent(cw * ch * 4);
        Parallel.For(0, ch, y => Buffer.BlockCopy(src, (y0 + y) * stride + x0 * 4, dst, y * cw * 4, cw * 4));
        return new PixelImage { Pixels = dst, Width = cw, Height = ch };
    }

    /// <summary>
    /// Flip then crop, as the recipe says. <paramref name="recycleSource"/>: this image's buffer is not needed afterwards,
    /// so give it back to <see cref="PixelPool"/> when a copy replaces it (export). The preview keeps its base and passes false.
    /// </summary>
    public PixelImage WithGeometry(EditSettings s, bool recycleSource = false)
    {
        var cur = this;
        bool owned = recycleSource;
        var next = cur.Flipped(s.FlipH, s.FlipV);
        if (next != cur) { if (owned) PixelPool.Return(cur.Pixels); cur = next; owned = true; }
        next = cur.Cropped(s.Crop);
        if (next != cur) { if (owned) PixelPool.Return(cur.Pixels); cur = next; }
        return cur;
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
