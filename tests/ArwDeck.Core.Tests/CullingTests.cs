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

    [Fact]
    public void A_slowly_drifting_burst_does_not_chain_into_one_group()
    {
        // Each frame 12° from the previous one: neighbours match (cos 0.978), frames two apart don't (cos 0.914).
        float[] At(double deg) => [(float)Math.Cos(deg * Math.PI / 180), (float)Math.Sin(deg * Math.PI / 180)];
        var shots = Enumerable.Range(0, 5).Select(i => Shot($"F{i}", i, TestImages.Scene(40 + i), At(12 * i))).ToArray();

        var groups = DuplicateClusterer.Cluster(shots);

        Assert.All(groups, g => Assert.Equal(2, g.Count));
        Assert.Equal(2, groups.Count); // F0+F1, F2+F3 (or another pairing); never three in one group
    }
}

public class CullingPlanTests
{
    static MediaItem Item(string name, int seconds) =>
        new() { Key = name, DisplayName = name, Kind = MediaKind.Photo, Taken = new DateTime(2026, 5, 1, 10, 0, 0).AddSeconds(seconds) };

    [Fact]
    public void Sharp_frame_of_a_burst_is_kept_and_an_unrelated_photo_is_left_alone()
    {
        var scene = TestImages.Scene(30);
        var photos = new Dictionary<MediaItem, PhotoFeatures>
        {
            [Item("DSC1", 0)] = PhotoFeatures.Measure(TestImages.Blurred(scene, 2)),
            [Item("DSC2", 1)] = PhotoFeatures.Measure(scene),
            [Item("DSC3", 2)] = PhotoFeatures.Measure(TestImages.Blurred(scene, 1)),
            [Item("DSC4", 9)] = PhotoFeatures.Measure(TestImages.Scene(31)),
        };

        var group = Assert.Single(Culling.Plan(photos, []));

        Assert.Equal(3, group.Shots.Count);
        Assert.Equal("DSC2", group.Shots[0].Item.DisplayName);
        Assert.True(group.Shots[0].Suggestion.IsRecommendedKeep);
        Assert.All(group.Shots.Skip(1), s => Assert.Equal(SuggestedAction.Delete, s.Suggestion.SuggestedAction));
    }

    [Fact]
    public void Shots_with_the_same_name_in_different_folders_stay_distinct()
    {
        var scene = TestImages.Scene(32);
        var photos = new Dictionary<MediaItem, PhotoFeatures>
        {
            [Item("DSC1", 0)] = PhotoFeatures.Measure(scene),
            [Item("DSC1", 1)] = PhotoFeatures.Measure(TestImages.Blurred(scene, 2)),
        };
        Assert.Equal(2, Assert.Single(Culling.Plan(photos, [])).Shots.Select(s => s.Item).Distinct().Count());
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
