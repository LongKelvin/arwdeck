namespace ArwDeck.Core;

/// <summary>
/// CLIP input: the centre square of the photo (what "resize shortest side, centre crop" keeps), area-resampled to
/// <see cref="Size"/>², RGB, scaled to 0..1 and normalised with CLIP's mean / std, planar (CHW). Area averaging stands in for
/// the reference's antialiased bicubic; the embeddings differ only in noise-level detail.
/// </summary>
public static class ClipPreprocess
{
    public const int Size = 224;
    static readonly float[] Mean = [0.48145466f, 0.4578275f, 0.40821073f];
    static readonly float[] Std = [0.26862954f, 0.26130258f, 0.27577711f];

    /// <summary>Writes the 3 × 224 × 224 tensor into <paramref name="dst"/> (length 3 · 224²).</summary>
    public static void ToTensor(PixelImage img, Span<float> dst)
    {
        const int plane = Size * Size;
        if (dst.Length < 3 * plane) throw new ArgumentException("Destination too small.", nameof(dst));
        int side = Math.Min(img.Width, img.Height);
        int x0 = (img.Width - side) / 2, y0 = (img.Height - side) / 2;

        // Separable area resample: rows first (side × Size per channel), then columns.
        var tmp = new float[3 * side * Size];
        var xs = Spans(side, Size);
        var px = img.Pixels;
        for (int y = 0; y < side; y++)
        {
            int row = (y0 + y) * img.Stride;
            for (int ox = 0; ox < Size; ox++)
            {
                float r = 0, g = 0, b = 0;
                foreach (var (sx, w) in xs[ox])
                {
                    int i = row + (x0 + sx) * 4;
                    b += w * px[i]; g += w * px[i + 1]; r += w * px[i + 2];
                }
                int o = y * Size + ox;
                tmp[o] = r; tmp[side * Size + o] = g; tmp[2 * side * Size + o] = b;
            }
        }

        var ys = Spans(side, Size);
        for (int c = 0; c < 3; c++)
        {
            int src = c * side * Size;
            float k = 1f / 255f / Std[c], m = Mean[c] / Std[c];
            for (int oy = 0; oy < Size; oy++)
                for (int ox = 0; ox < Size; ox++)
                {
                    float v = 0;
                    foreach (var (sy, w) in ys[oy]) v += w * tmp[src + sy * Size + ox];
                    dst[c * plane + oy * Size + ox] = v * k - m;
                }
        }
    }

    public static float[] ToTensor(PixelImage img)
    {
        var t = new float[3 * Size * Size];
        ToTensor(img, t);
        return t;
    }

    /// <summary>For each output index, the source indices it covers and their weights (summing to 1).</summary>
    static (int Index, float Weight)[][] Spans(int src, int dst)
    {
        var spans = new (int, float)[dst][];
        double scale = (double)src / dst;
        for (int o = 0; o < dst; o++)
        {
            double a = o * scale, b = (o + 1) * scale;
            if (b - a < 1) // growing: linear interpolation between the two nearest samples
            {
                double c = Math.Clamp((o + 0.5) * scale - 0.5, 0, src - 1);
                int i0 = (int)c, i1 = Math.Min(src - 1, i0 + 1);
                float f = (float)(c - i0);
                spans[o] = i1 == i0 ? [(i0, 1f)] : [(i0, 1 - f), (i1, f)];
                continue;
            }
            var list = new List<(int, float)>();
            for (int i = (int)a; i < Math.Min(src, (int)Math.Ceiling(b)); i++)
            {
                double w = Math.Min(b, i + 1) - Math.Max(a, i);
                if (w > 1e-9) list.Add((i, (float)(w / (b - a))));
            }
            spans[o] = list.ToArray();
        }
        return spans;
    }
}
