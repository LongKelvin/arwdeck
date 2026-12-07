using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

public class PerceptualHashTests
{
    static (ulong D, ulong P) Hash(PixelImage img)
    {
        var g = GrayImage.From(img);
        return (PerceptualHash.DHash(g), PerceptualHash.PHash(g));
    }

    [Fact]
    public void Same_picture_hashes_the_same()
    {
        Assert.Equal(Hash(TestImages.Scene(1)), Hash(TestImages.Scene(1)));
    }

    [Fact]
    public void Brighter_or_softer_copies_stay_close()
    {
        var a = Hash(TestImages.Scene(1));
        foreach (var variant in new[] { TestImages.Scaled(TestImages.Scene(1), 1.15), TestImages.Blurred(TestImages.Scene(1), 2) })
        {
            var b = Hash(variant);
            Assert.InRange(PerceptualHash.Distance(a.D, b.D), 0, 10);
            Assert.InRange(PerceptualHash.Distance(a.P, b.P), 0, 12);
        }
    }

    [Fact]
    public void Different_pictures_are_far_apart()
    {
        var a = Hash(TestImages.Scene(1));
        var b = Hash(TestImages.Scene(2));
        Assert.True(PerceptualHash.Distance(a.D, b.D) > 14);
        Assert.True(PerceptualHash.Distance(a.P, b.P) > 14);
    }
}

public class SharpnessTests
{
    [Fact]
    public void Blur_lowers_sharpness()
    {
        var sharp = SharpnessMeter.Measure(TestImages.Scene(3));
        var soft = SharpnessMeter.Measure(TestImages.Blurred(TestImages.Scene(3), 3));
        Assert.True(sharp.Global > 3 * soft.Global);
        Assert.True(sharp.Peak > 3 * soft.Peak);
    }

    [Fact]
    public void Flat_image_has_no_sharpness()
    {
        Assert.Equal(0, SharpnessMeter.Measure(TestImages.Uniform(128, 128, 128)).Global, 6);
    }
}

public class ToneStatsTests
{
    [Fact]
    public void Uniform_grey_reads_its_level()
    {
        var t = ToneStats.Measure(TestImages.Uniform(128, 128, 128));
        Assert.Equal(128 / 255.0, t.P50, 3);
        Assert.Equal(128 / 255.0, t.Mean, 3);
        Assert.Equal(0, t.ClippedHighlights);
        Assert.Equal(0, t.ClippedShadows);
        Assert.Equal(1, t.MidFraction);
    }

    [Fact]
    public void White_is_clipped_and_black_is_crushed()
    {
        Assert.Equal(1, ToneStats.Measure(TestImages.Uniform(255, 255, 255)).ClippedHighlights);
        Assert.Equal(1, ToneStats.Measure(TestImages.Uniform(0, 0, 0)).ClippedShadows);
    }

    [Fact]
    public void Warm_cast_shows_in_the_midtones()
    {
        var t = ToneStats.Measure(TestImages.Uniform(160, 128, 100));
        Assert.True(t.MidR > t.MidG && t.MidG > t.MidB);
    }
}
