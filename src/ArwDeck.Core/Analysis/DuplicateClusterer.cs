namespace ArwDeck.Core;

/// <summary>What clustering needs to know about one shot. <paramref name="Embedding"/> is optional (CLIP image embedding).</summary>
public sealed record HashedShot(string Key, DateTime Taken, ulong DHash, ulong PHash, float[]? Embedding = null);

public sealed record ClusterOptions
{
    /// <summary>Near-identical: both hashes within these distances (out of 64 bits). Not limited by time (catches copies too).</summary>
    public int MaxDHashDistance { get; init; } = 10;
    public int MaxPHashDistance { get; init; } = 12;

    /// <summary>Same scene: embeddings at least this similar, taken at most <see cref="MaxTimeGap"/> apart (bursts, retakes with a
    /// slightly different framing that the hashes no longer match). Needs embeddings; null gap turns this rule off.</summary>
    public float MinEmbeddingSimilarity { get; init; } = 0.95f;
    public TimeSpan? MaxTimeGap { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Groups near-duplicate shots. Matching is transitive (A~B and B~C puts A, B, C together), like a burst.</summary>
public static class DuplicateClusterer
{
    /// <summary>Groups with more than one shot, each in shooting order; groups ordered by their first shot.</summary>
    public static IReadOnlyList<IReadOnlyList<HashedShot>> Cluster(IReadOnlyList<HashedShot> shots, ClusterOptions? options = null)
    {
        var o = options ?? new ClusterOptions();
        var s = shots.OrderBy(x => x.Taken).ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();
        var parent = Enumerable.Range(0, s.Length).ToArray();

        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b); }

        for (int i = 0; i < s.Length; i++)
            for (int j = i + 1; j < s.Length; j++)
            {
                if (IsNearIdentical(s[i], s[j], o)) { Union(i, j); continue; }
                if (o.MaxTimeGap is { } gap && s[j].Taken - s[i].Taken <= gap
                    && s[i].Embedding is { } a && s[j].Embedding is { } b
                    && VectorMath.Cosine(a, b) >= o.MinEmbeddingSimilarity)
                    Union(i, j);
            }

        return Enumerable.Range(0, s.Length)
            .GroupBy(Find)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<HashedShot>)g.Select(i => s[i]).ToList())
            .ToList();
    }

    static bool IsNearIdentical(HashedShot a, HashedShot b, ClusterOptions o) =>
        PerceptualHash.Distance(a.DHash, b.DHash) <= o.MaxDHashDistance &&
        PerceptualHash.Distance(a.PHash, b.PHash) <= o.MaxPHashDistance;
}
