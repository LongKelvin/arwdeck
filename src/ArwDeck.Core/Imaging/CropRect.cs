namespace ArwDeck.Core;

/// <summary>
/// A crop region as fractions (0..1) of the upright, flipped picture, so it is independent of resolution (the preview
/// is 1800 px, the export full size) and can follow the picture through rotate and flip.
/// <c>default(CropRect)</c> is an empty region: always start from <see cref="Full"/>.
/// </summary>
public readonly record struct CropRect(double X, double Y, double W, double H)
{
    public static readonly CropRect Full = new(0, 0, 1, 1);

    /// <summary>Smallest selectable side, as a fraction (a crop is never a sliver or empty).</summary>
    public const double MinSide = 0.02;

    const double Eps = 1e-4;

    public double Right => X + W;
    public double Bottom => Y + H;

    /// <summary>Covers the whole picture (nothing to crop).</summary>
    public bool IsFull => X <= Eps && Y <= Eps && Right >= 1 - Eps && Bottom >= 1 - Eps;

    /// <summary>Kept inside the picture and at least <see cref="MinSide"/> wide and high.</summary>
    public CropRect Clamped()
    {
        double w = Math.Clamp(W, MinSide, 1), h = Math.Clamp(H, MinSide, 1);
        return new(Math.Clamp(X, 0, 1 - w), Math.Clamp(Y, 0, 1 - h), w, h);
    }

    /// <summary>The same region after the picture is rotated clockwise by a multiple of 90°.</summary>
    public CropRect Rotated(int angle) => (((angle % 360) + 360) % 360) switch
    {
        90 => new(1 - Bottom, X, H, W),          // (x,y) -> (1-y, x)
        180 => new(1 - Right, 1 - Bottom, W, H),
        270 => new(Y, 1 - Right, H, W),          // (x,y) -> (y, 1-x)
        _ => this,
    };

    public CropRect FlippedHorizontally() => new(1 - Right, Y, W, H);
    public CropRect FlippedVertically() => new(X, 1 - Bottom, W, H);

    /// <summary>Pixel rectangle inside an image of the given size: at least 1×1, never outside it.</summary>
    public (int X, int Y, int W, int H) ToPixels(int imageWidth, int imageHeight)
    {
        int x0 = Math.Clamp((int)Math.Round(X * imageWidth), 0, imageWidth - 1);
        int y0 = Math.Clamp((int)Math.Round(Y * imageHeight), 0, imageHeight - 1);
        int x1 = Math.Clamp((int)Math.Round(Right * imageWidth), x0 + 1, imageWidth);
        int y1 = Math.Clamp((int)Math.Round(Bottom * imageHeight), y0 + 1, imageHeight);
        return (x0, y0, x1 - x0, y1 - y0);
    }
}
