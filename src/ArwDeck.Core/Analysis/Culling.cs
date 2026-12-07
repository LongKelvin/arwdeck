namespace ArwDeck.Core;

/// <summary>One group of near-duplicates, best shot first.</summary>
public sealed record CullGroup(IReadOnlyList<CullShot> Shots)
{
    public DateTime Taken => Shots.Min(s => s.Item.Taken);
}

public sealed record CullShot(MediaItem Item, ShotSuggestion Suggestion);

/// <summary>Analysed photos in, groups of near-duplicates with a keep / delete suggestion out.</summary>
public static class Culling
{
    /// <summary>
    /// Temperature for the good-vs-bad quality prompts. CLIP's own (100) makes a tiny embedding difference look decisive
    /// (scores spread 0.01..0.9 over ordinary photos); 25 keeps the score a gentle tie-break.
    /// </summary>
    public const float QualityLogitScale = 25f;

    /// <param name="quality">The "quality" prompt set (good, bad); empty = no aesthetic tie-break.</param>
    public static IReadOnlyList<CullGroup> Plan(IReadOnlyDictionary<MediaItem, PhotoFeatures> photos, IReadOnlyList<PromptSet> quality,
                                                ClusterOptions? options = null, ScoreWeights? weights = null)
    {
        var good = quality.FirstOrDefault(q => q.Label == PromptCategories.QualityGood)?.Embedding;
        var bad = quality.FirstOrDefault(q => q.Label == PromptCategories.QualityBad)?.Embedding;

        // Keys must be unique per item: two shots can share a display name across folders.
        var byKey = photos.Keys.Select((item, i) => (key: $"{i}", item)).ToDictionary(x => x.key, x => x.item);
        var shots = byKey.Select(kv => new HashedShot(kv.Key, kv.Value.Taken, photos[kv.Value].DHash, photos[kv.Value].PHash, photos[kv.Value].Embedding)).ToList();

        return DuplicateClusterer.Cluster(shots, options)
            .Select(cluster =>
            {
                var quality = cluster.Select(s =>
                {
                    var f = photos[byKey[s.Key]];
                    float? aes = good != null && bad != null && f.Embedding is { } e ? ZeroShot.Contrastive(e, good, bad, QualityLogitScale) : null;
                    return new ShotQuality(s.Key, f.Sharpness, f.Tone, aes);
                }).ToList();
                return new CullGroup(ShotScorer.Rank(quality, weights).Select(r => new CullShot(byKey[r.Key], r)).ToList());
            })
            .OrderBy(g => g.Taken)
            .ToList();
    }
}
