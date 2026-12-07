using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

public class DuplicateClustererTests
{
    static readonly DateTime T0 = new(2026, 5, 1, 10, 0, 0);

    static HashedShot Shot(string key, int seconds, PixelImage img, float[]? emb = null)
    {
        var g = GrayImage.From(img);
        return new HashedShot(key, T0.AddSeconds(seconds), PerceptualHash.DHash(g), PerceptualHash.PHash(g), emb);
    }

    [Fact]
    public void Near_identical_shots_group_and_others_stay_out()
    {
        var a = TestImages.Scene(10);
        var shots = new[]
        {
            Shot("A1", 0, a),
            Shot("B", 5, TestImages.Scene(11)),
            Shot("A2", 1, TestImages.Scaled(a, 1.1)),
            Shot("A3", 2, TestImages.Blurred(a, 2)),
        };

        var groups = DuplicateClusterer.Cluster(shots);

        var group = Assert.Single(groups);
        Assert.Equal(["A1", "A2", "A3"], group.Select(s => s.Key));
    }

    [Fact]
    public void Similar_embeddings_group_only_within_the_time_gap()
    {
        float[] e1 = [1, 0, 0], e2 = [0.99f, 0.1f, 0];
        var shots = new[]
        {
            Shot("X", 0, TestImages.Scene(20), e1),
            Shot("Y", 10, TestImages.Scene(21), e2),
            Shot("Z", 3600, TestImages.Scene(22), e1),
        };

        var group = Assert.Single(DuplicateClusterer.Cluster(shots));
        Assert.Equal(["X", "Y"], group.Select(s => s.Key));

        Assert.Empty(DuplicateClusterer.Cluster(shots, new ClusterOptions { MaxTimeGap = null }));
    }
}

public class ShotScorerTests
{
    static ShotQuality Q(string key, double peak, ToneStats tone, float? aes = null) => new(key, new Sharpness(peak, peak), tone, aes);

    static readonly ToneStats Good = ToneStats.Measure(TestImages.Uniform(115, 115, 115));
    static readonly ToneStats Blown = ToneStats.Measure(TestImages.Uniform(255, 255, 255));

    [Fact]
    public void Sharpest_shot_is_kept_and_the_rest_flagged()
    {
        var ranked = ShotScorer.Rank([Q("soft", 50, Good), Q("sharp", 400, Good), Q("mid", 200, Good)]);

        Assert.Equal(["sharp", "mid", "soft"], ranked.Select(r => r.Key));
        Assert.True(ranked[0].IsRecommendedKeep);
        Assert.Equal(SuggestedAction.Keep, ranked[0].SuggestedAction);
        Assert.All(ranked.Skip(1), r => { Assert.False(r.IsRecommendedKeep); Assert.Equal(SuggestedAction.Delete, r.SuggestedAction); });
    }

    [Fact]
    public void Blown_exposure_loses_at_equal_sharpness()
    {
        Assert.Equal("ok", ShotScorer.Rank([Q("blown", 300, Blown), Q("ok", 300, Good)])[0].Key);
    }

    [Fact]
    public void Aesthetic_breaks_a_tie_and_ties_go_to_the_earlier_shot()
    {
        Assert.Equal("nicer", ShotScorer.Rank([Q("plain", 300, Good, 0.4f), Q("nicer", 300, Good, 0.7f)])[0].Key);
        Assert.Equal("first", ShotScorer.Rank([Q("first", 300, Good), Q("second", 300, Good)])[0].Key);
    }

    [Fact]
    public void Missing_aesthetic_is_ignored()
    {
        var r = ShotScorer.Rank([Q("a", 300, Good, 0.9f), Q("b", 300, Good)]);
        Assert.All(r, x => Assert.Null(x.AestheticScore));
    }
}
