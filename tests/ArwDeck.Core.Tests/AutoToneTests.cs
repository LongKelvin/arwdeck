using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

public class AutoToneTests
{
    /// <summary>Renders the suggestion with the real colour engine and measures the result.</summary>
    static ToneStats Render(PixelImage img, AutoToneResult r)
    {
        var s = new EditSettings();
        r.ApplyTo(s);
        var copy = img.Copy();
        ColorEngine.Apply(copy.Pixels, copy.Width, copy.Height, copy.Stride, s, null);
        return ToneStats.Measure(copy);
    }

    [Fact]
    public void Dark_photo_is_brightened_toward_mid_grey()
    {
        var dark = TestImages.Scaled(TestImages.Scene(4), 0.35);
        var before = ToneStats.Measure(dark);
        var r = AutoTone.Suggest(before);

        Assert.True(r.Exposure > 0.3, $"exposure {r.Exposure}");
        var after = Render(dark, r);
        Assert.True(Math.Abs(after.P50 - 0.45) < Math.Abs(before.P50 - 0.45));
    }

    [Fact]
    public void Bright_photo_is_darkened()
    {
        var bright = TestImages.Scaled(TestImages.Scene(4), 1.6);
        var r = AutoTone.Suggest(ToneStats.Measure(bright));
        Assert.True(r.Exposure < 0 || r.Highlights < 0, $"exposure {r.Exposure}, highlights {r.Highlights}");
    }

    [Fact]
    public void Exposure_respects_the_limit()
    {
        var black = TestImages.Scaled(TestImages.Scene(4), 0.05);
        var r = AutoTone.Suggest(ToneStats.Measure(black), new AutoToneOptions { MaxEv = 1 });
        Assert.InRange(r.Exposure, -1, 1);
    }

    [Fact]
    public void Warm_cast_is_cooled_and_green_cast_gets_magenta()
    {
        var scene = TestImages.Scene(5);
        Assert.True(AutoTone.Suggest(ToneStats.Measure(TestImages.Scaled(scene, 1.2, 1.0, 0.8))).Temperature < 0);
        Assert.True(AutoTone.Suggest(ToneStats.Measure(TestImages.Scaled(scene, 0.85, 1.1, 0.85))).Tint > 0);
    }

    [Fact]
    public void Neutral_grey_needs_no_white_balance()
    {
        var r = AutoTone.Suggest(ToneStats.Measure(TestImages.Uniform(115, 115, 115)));
        Assert.Equal(0, r.Temperature);
        Assert.Equal(0, r.Tint);
    }

    [Fact]
    public void Colourful_scene_without_a_cast_is_not_tinted()
    {
        // Saturated foliage-like colours: grey world would call this a green cast.
        var r = AutoTone.Suggest(ToneStats.Measure(TestImages.Scene(6)));
        Assert.InRange(r.Temperature, -10, 10);
        Assert.InRange(r.Tint, -10, 10);
    }

    [Theory]
    [InlineData(0.35, 1, 1, 1)]
    [InlineData(1.0, 1, 1, 1)]
    [InlineData(1.6, 1, 1, 1)]
    [InlineData(1.0, 1.2, 1.0, 0.8)]
    [InlineData(0.6, 0.9, 1.1, 1.2)]
    public void Suggestion_adds_no_real_clipping(double k, double r, double g, double b)
    {
        var img = TestImages.Scaled(TestImages.Scaled(TestImages.Scene(4), k), r, g, b);
        var before = ToneStats.Measure(img);
        var after = Render(img, AutoTone.Suggest(before));
        Assert.True(after.ClippedHighlights - before.ClippedHighlights <= 0.02, $"highlights {before.ClippedHighlights:P1} -> {after.ClippedHighlights:P1}");
        Assert.True(after.ClippedShadows - before.ClippedShadows <= 0.02, $"shadows {before.ClippedShadows:P1} -> {after.ClippedShadows:P1}");
    }

    [Fact]
    public void ApplyTo_keeps_look_and_geometry()
    {
        var s = new EditSettings { LutPath = "x.cube", LutStrength = 60, Rotation = 90, Vibrance = 12 };
        new AutoToneResult(0.5, 10, -20, 15, 5, -5, -8, 3).ApplyTo(s);
        Assert.Equal("x.cube", s.LutPath);
        Assert.Equal(60, s.LutStrength);
        Assert.Equal(90, s.Rotation);
        Assert.Equal(12, s.Vibrance);
        Assert.Equal(0.5, s.Exposure);
        Assert.Equal(-8, s.Temperature);
    }
}
