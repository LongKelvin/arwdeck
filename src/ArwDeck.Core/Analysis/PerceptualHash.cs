using System.Numerics;

namespace ArwDeck.Core;

/// <summary>
/// 64-bit perceptual hashes. Near-identical pictures (re-encodes, small exposure or crop differences, burst frames) have hashes a
/// few bits apart; unrelated pictures are around 32 bits apart. dHash follows gradients, pHash low frequencies; requiring both to
/// agree cuts false matches.
/// </summary>
public static class PerceptualHash
{
    public static int Distance(ulong a, ulong b) => BitOperations.PopCount(a ^ b);

    /// <summary>Difference hash: 9×8 thumbnail, one bit per horizontal neighbour pair (left brighter than right).</summary>
    public static ulong DHash(GrayImage g)
    {
        var s = g.Resized(9, 8);
        ulong hash = 0;
        int bit = 0;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++, bit++)
                if (s[x, y] > s[x + 1, y]) hash |= 1UL << bit;
        return hash;
    }

    const int N = 32, K = 8;
    static readonly double[] Cos = BuildCos();

    static double[] BuildCos()
    {
        var c = new double[K * N];
        for (int u = 0; u < K; u++)
            for (int x = 0; x < N; x++)
                c[u * N + x] = Math.Cos((2 * x + 1) * u * Math.PI / (2 * N));
        return c;
    }

    /// <summary>DCT hash: 32×32 thumbnail, the 8×8 lowest frequencies, one bit per coefficient above their median (DC excluded from the median).</summary>
    public static ulong PHash(GrayImage g)
    {
        var s = g.Resized(N, N).Values;

        // Separable 2D DCT, only the first K rows/columns are needed.
        var rows = new double[N * K]; // rows[y, u]
        for (int y = 0; y < N; y++)
            for (int u = 0; u < K; u++)
            {
                double acc = 0;
                for (int x = 0; x < N; x++) acc += s[y * N + x] * Cos[u * N + x];
                rows[y * K + u] = acc;
            }
        var coef = new double[K * K]; // coef[v, u]
        for (int v = 0; v < K; v++)
            for (int u = 0; u < K; u++)
            {
                double acc = 0;
                for (int y = 0; y < N; y++) acc += rows[y * K + u] * Cos[v * N + y];
                coef[v * K + u] = acc;
            }

        var ac = coef.Skip(1).OrderBy(c => c).ToArray();
        double median = (ac[ac.Length / 2 - 1] + ac[ac.Length / 2]) / 2;
        ulong hash = 0;
        for (int i = 0; i < coef.Length; i++)
            if (coef[i] > median) hash |= 1UL << i;
        return hash;
    }
}
