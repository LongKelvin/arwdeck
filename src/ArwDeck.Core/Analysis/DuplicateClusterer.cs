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

/// <summary>
/// Groups near-duplicate shots by complete linkage: a shot joins a group only if it matches every shot already in it, and the
/// strongest matches merge first. (Single linkage chains: in a long burst A~B~C~…~Z ends as one group although A and Z differ;
/// on real photos that produced 20-shot groups whose ends were only 0.82 similar.)
/// </summary>
public static class DuplicateClusterer
{
    /// <summary>Groups with more than one shot, each in shooting order; groups ordered by their first shot.</summary>
    public static IReadOnlyList<IReadOnlyList<HashedShot>> Cluster(IReadOnlyList<HashedShot> shots, ClusterOptions? options = null)
    {
        var o = options ?? new ClusterOptions();
        var s = shots.OrderBy(x => x.Taken).ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();

        // Every matching pair with its strength: near-identical (by hash distance) before same-scene (by similarity).
        var links = new List<(int I, int J, double Strength)>();
        for (int i = 0; i < s.Length; i++)
            for (int j = i + 1; j < s.Length; j++)
                if (Strength(s[i], s[j], o) is { } strength) links.Add((i, j, strength));

        var group = Enumerable.Range(0, s.Length).ToArray();                  // group id of each shot
        var members = Enumerable.Range(0, s.Length).Select(i => new List<int> { i }).ToArray();
        foreach (var (i, j, _) in links.OrderByDescending(l => l.Strength))
        {
            int a = group[i], b = group[j];
            if (a == b) continue;
            if (!members[a].All(x => members[b].All(y => Strength(s[x], s[y], o) != null))) continue;
            var (keep, gone) = a < b ? (a, b) : (b, a);
            foreach (var x in members[gone]) group[x] = keep;
            members[keep].AddRange(members[gone]);
            members[gone].Clear();
        }

        return members.Where(m => m.Count > 1)
            .Select(m => m.Order().ToList())
            .OrderBy(m => m[0])
            .Select(m => (IReadOnlyList<HashedShot>)m.Select(i => s[i]).ToList())
            .ToList();
    }

    /// <summary>How strongly two shots match, or null when they don't: about 2.8..3 for near-identical (closer hashes = stronger),
    /// 1 + similarity (below 2) for same scene, so every near-identical pair merges before any same-scene pair.</summary>
    static double? Strength(HashedShot a, HashedShot b, ClusterOptions o)
    {
        int d = PerceptualHash.Distance(a.DHash, b.DHash), p = PerceptualHash.Distance(a.PHash, b.PHash);
        if (d <= o.MaxDHashDistance && p <= o.MaxPHashDistance) return 3 - (d + p) / 128.0;
        if (o.MaxTimeGap is { } gap && (b.Taken - a.Taken).Duration() <= gap && a.Embedding is { } ea && b.Embedding is { } eb
            && VectorMath.Cosine(ea, eb) is var c && c >= o.MinEmbeddingSimilarity)
            return 1 + c;
        return null;
    }
}
