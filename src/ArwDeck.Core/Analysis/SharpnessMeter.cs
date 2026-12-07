namespace ArwDeck.Core;

/// <param name="Global">Variance of the Laplacian over the whole frame.</param>
/// <param name="Peak">Mean of the three sharpest tiles of a 4×4 grid: the in-focus subject, so a portrait with a soft
/// background is not mistaken for a blurry shot.</param>
public readonly record struct Sharpness(double Global, double Peak);

/// <summary>
/// Variance of the Laplacian (the classic focus measure). Values only compare between images of the same size, so every photo is
/// measured at <see cref="AnalysisSide"/>; within a group of near-duplicates (same scene) a lower value means a blurrier shot.
/// </summary>
public static class SharpnessMeter
{
    public const int AnalysisSide = 1024;
    const int Grid = 4, TopTiles = 3;

    public static Sharpness Measure(PixelImage img) => Measure(GrayImage.From(img, AnalysisSide));

    public static Sharpness Measure(GrayImage g)
    {
        int w = g.Width, h = g.Height;
        if (w < 3 || h < 3) return default;
        var v = g.Values;

        // Running sums per tile, plus the whole frame.
        var tSum = new double[Grid * Grid];
        var tSq = new double[Grid * Grid];
        var tN = new long[Grid * Grid];
        double sum = 0, sq = 0; long n = 0;

        for (int y = 1; y < h - 1; y++)
        {
            int ty = Math.Min(Grid - 1, y * Grid / h), row = y * w;
            for (int x = 1; x < w - 1; x++)
            {
                int i = row + x;
                double lap = 255.0 * (4 * v[i] - v[i - 1] - v[i + 1] - v[i - w] - v[i + w]);
                double l2 = lap * lap;
                int t = ty * Grid + Math.Min(Grid - 1, x * Grid / w);
                tSum[t] += lap; tSq[t] += l2; tN[t]++;
                sum += lap; sq += l2; n++;
            }
        }

        static double Var(double s, double q, long c) => c < 2 ? 0 : Math.Max(0, q / c - (s / c) * (s / c));

        var tiles = new double[Grid * Grid];
        for (int t = 0; t < tiles.Length; t++) tiles[t] = Var(tSum[t], tSq[t], tN[t]);
        Array.Sort(tiles);
        double peak = 0;
        for (int k = 0; k < TopTiles; k++) peak += tiles[^(k + 1)];
        return new Sharpness(Var(sum, sq, n), peak / TopTiles);
    }
}
