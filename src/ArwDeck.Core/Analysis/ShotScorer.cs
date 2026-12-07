namespace ArwDeck.Core;

public enum SuggestedAction { Keep, Delete }

/// <summary>What the scorer needs about one shot of a group. <paramref name="Aesthetic"/> is the CLIP quality score (0..1), if any.</summary>
public sealed record ShotQuality(string Key, Sharpness Sharpness, ToneStats Tone, float? Aesthetic = null);

/// <summary>One shot's verdict. Part scores are 0..1; sharpness and aesthetic are relative to the best in the group.</summary>
public sealed record ShotSuggestion(
    string Key, double Score, double SharpnessScore, double ExposureScore, double? AestheticScore,
    bool IsRecommendedKeep, SuggestedAction SuggestedAction);

public sealed record ScoreWeights(double Sharpness = 0.55, double Exposure = 0.30, double Aesthetic = 0.15);

/// <summary>
/// Picks the shot to keep from a group of near-duplicates. Only a suggestion: deleting is the user's call and goes through
/// the card's own delete (which also repairs the camera's database).
/// </summary>
public static class ShotScorer
{
    /// <summary>0..1: penalises blown highlights, crushed shadows, and a median far from mid-grey.</summary>
    public static double ExposureScore(ToneStats t)
    {
        double penalty =
            6.0 * Math.Max(0, t.ClippedHighlights - 0.005) +
            4.0 * Math.Max(0, t.ClippedShadows - 0.01) +
            0.8 * Math.Abs(t.P50 - 0.45);
        return Math.Clamp(1 - penalty, 0, 1);
    }

    /// <summary>The group, best first. The first is the one to keep, the rest are suggested for deletion.</summary>
    public static IReadOnlyList<ShotSuggestion> Rank(IReadOnlyList<ShotQuality> group, ScoreWeights? weights = null)
    {
        if (group.Count == 0) return [];
        var w = weights ?? new ScoreWeights();

        double maxPeak = group.Max(q => q.Sharpness.Peak);
        bool hasAesthetic = group.All(q => q.Aesthetic.HasValue);
        double aMin = hasAesthetic ? group.Min(q => q.Aesthetic!.Value) : 0, aMax = hasAesthetic ? group.Max(q => q.Aesthetic!.Value) : 0;
        double wa = hasAesthetic ? w.Aesthetic : 0, total = w.Sharpness + w.Exposure + wa;

        var scored = group.Select((q, index) =>
        {
            // Laplacian variance grows with the square of edge contrast: the square root makes the ratio roughly linear in sharpness.
            double sharp = maxPeak <= 0 ? 1 : Math.Sqrt(q.Sharpness.Peak / maxPeak);
            double expo = ExposureScore(q.Tone);
            double? aes = !hasAesthetic ? null : aMax - aMin < 1e-6 ? 1 : (q.Aesthetic!.Value - aMin) / (aMax - aMin);
            double score = (w.Sharpness * sharp + w.Exposure * expo + wa * (aes ?? 0)) / total;
            return (q, index, sharp, expo, aes, score);
        })
        .OrderByDescending(x => x.score)
        .ThenBy(x => x.index) // tie: the earlier shot
        .ToList();

        return scored.Select((x, rank) => new ShotSuggestion(
            x.q.Key, x.score, x.sharp, x.expo, x.aes,
            IsRecommendedKeep: rank == 0,
            SuggestedAction: rank == 0 ? SuggestedAction.Keep : SuggestedAction.Delete)).ToList();
    }
}
