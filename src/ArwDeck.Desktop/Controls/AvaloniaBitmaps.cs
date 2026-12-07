using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ArwDeck.Controls;

/// <summary><see cref="PixelImage"/> (BGRA32) to Avalonia bitmaps: one copy of the pixels, safe on any thread.</summary>
public static unsafe class AvaloniaBitmaps
{
    static readonly Vector Dpi = new(96, 96);

    /// <summary>An immutable bitmap (thumbnails, previews, look tiles).</summary>
    public static Bitmap ToBitmap(this PixelImage img)
    {
        fixed (byte* p = img.Pixels)
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, (IntPtr)p, new PixelSize(img.Width, img.Height), Dpi, img.Stride);
    }

    public static WriteableBitmap NewWriteable(int width, int height) =>
        new(new PixelSize(width, height), Dpi, PixelFormat.Bgra8888, AlphaFormat.Opaque);

    /// <summary>Copies BGRA rows into a writeable bitmap of the same size.</summary>
    public static void Write(this WriteableBitmap wb, byte[] pixels, int width, int height)
    {
        using var fb = wb.Lock();
        int stride = width * 4;
        fixed (byte* src = pixels)
        {
            if (fb.RowBytes == stride) Buffer.MemoryCopy(src, (void*)fb.Address, (long)fb.RowBytes * height, (long)stride * height);
            else
                for (int y = 0; y < height; y++)
                    Buffer.MemoryCopy(src + y * stride, (byte*)fb.Address + y * fb.RowBytes, fb.RowBytes, stride);
        }
    }
}
