namespace ArwDeck.Core;

/// <summary>Small helpers for embedding vectors (CLIP: 512 floats).</summary>
public static class VectorMath
{
    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length) throw new ArgumentException("Vectors differ in length.");
        float s = 0;
        for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    public static float Norm(ReadOnlySpan<float> a) => MathF.Sqrt(Dot(a, a));

    /// <summary>Cosine similarity, -1..1 (0 when either vector is zero).</summary>
    public static float Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        float n = Norm(a) * Norm(b);
        return n == 0 ? 0 : Dot(a, b) / n;
    }

    /// <summary>Scales <paramref name="a"/> to unit length in place and returns it.</summary>
    public static float[] Normalize(float[] a)
    {
        float n = Norm(a);
        if (n > 0) for (int i = 0; i < a.Length; i++) a[i] /= n;
        return a;
    }

    /// <summary>Unit-length mean of unit-length copies of the vectors (prompt ensembling).</summary>
    public static float[] MeanDirection(IEnumerable<float[]> vectors)
    {
        float[]? acc = null;
        foreach (var v in vectors)
        {
            acc ??= new float[v.Length];
            if (v.Length != acc.Length) throw new ArgumentException("Vectors differ in length.");
            float n = Norm(v);
            if (n == 0) continue;
            for (int i = 0; i < v.Length; i++) acc[i] += v[i] / n;
        }
        return acc == null ? [] : Normalize(acc);
    }
}
