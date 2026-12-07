namespace ArwDeck.Core;

/// <summary>
/// Single-channel luma (sRGB-encoded, 0..1) used by the analysis code: hashing, sharpness. Analysis runs many photos in
/// parallel, so the loops here are deliberately single-threaded (the caller parallelises across photos).
/// </summary>
public sealed class GrayImage
{
    public float[] Values { get; }
    public int Width { get; }
    public int Height { get; }

    public GrayImage(float[] values, int width, int height)
    {
        if (values.Length != width * height) throw new ArgumentException("Size does not match the pixel count.", nameof(values));
        Values = values; Width = width; Height = height;
    }

    public float this[int x, int y] => Values[y * Width + x];

    /// <summary>
    /// Rec. 709 luma of a BGRA image, box-averaged down by a whole factor so the long side is at most <paramref name="maxSide"/>
    /// (0 = keep the size). Box averaging also tames sensor noise a little, which keeps sharpness comparable across ISOs.
    /// </summary>
    public static GrayImage From(PixelImage img, int maxSide = 0)
    {
        int f = maxSide > 0 ? Math.Max(1, (int)Math.Ceiling(Math.Max(img.Width, img.Height) / (double)maxSide)) : 1;
        int w = Math.Max(1, img.Width / f), h = Math.Max(1, img.Height / f), stride = img.Stride;
        var src = img.Pixels;
        var dst = new float[w * h];
        float k = 1f / (255f * f * f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0;
                for (int dy = 0; dy < f; dy++)
                {
                    int i = (y * f + dy) * stride + x * f * 4;
                    for (int dx = 0; dx < f; dx++, i += 4)
                        sum += 0.0722f * src[i] + 0.7152f * src[i + 1] + 0.2126f * src[i + 2];
                }
                dst[y * w + x] = sum * k;
            }
        return new GrayImage(dst, w, h);
    }

    /// <summary>Area-average resample (meant for shrinking; growing falls back to nearest neighbour).</summary>
    public GrayImage Resized(int width, int height)
    {
        var dst = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            int y0 = y * Height / height, y1 = Math.Max(y0 + 1, (y + 1) * Height / height);
            for (int x = 0; x < width; x++)
            {
                int x0 = x * Width / width, x1 = Math.Max(x0 + 1, (x + 1) * Width / width);
                float sum = 0;
                for (int sy = y0; sy < y1; sy++)
                    for (int sx = x0; sx < x1; sx++) sum += Values[sy * Width + sx];
                dst[y * width + x] = sum / ((y1 - y0) * (x1 - x0));
            }
        }
        return new GrayImage(dst, width, height);
    }
}
