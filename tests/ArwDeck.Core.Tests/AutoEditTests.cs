using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

public class AutoEditTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("arwdeck-luts-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>An identity 2×2×2 .cube file loaded as a look of the given kind.</summary>
    CubeLut Lut(string name, LutKind kind)
    {
        var path = Path.Combine(_dir, kind.ToString(), name + ".cube");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, ["LUT_3D_SIZE 2", "0 0 0", "1 0 0", "0 1 0", "1 1 0", "0 0 1", "1 0 1", "0 1 1", "1 1 1"]);
        var lut = CubeLut.Load(path);
        lut.Kind = kind;
        return lut;
    }

    static readonly float[] NightVec = VectorMath.Normalize([0, 0, 1]);
    static readonly IReadOnlyList<PromptSet> Scenes =
    [
        new("Portrait", VectorMath.Normalize([1, 0, 0])),
        new("Landscape", VectorMath.Normalize([0, 1, 0])),
        new("Night", NightVec),
    ];

    [Fact]
    public void Scene_picks_its_look_preferring_the_app_defaults()
    {
        var luts = new[] { Lut("sony-night-scene", LutKind.Brand), Lut("sony-night-scene", LutKind.Default), Lut("velvia", LutKind.Brand) };
        var look = SceneLooks.LookFor("Night", luts);
        Assert.NotNull(look);
        Assert.Equal(LutKind.Default, look!.Kind);
        Assert.Null(SceneLooks.LookFor("Unknown", luts));
        Assert.Null(SceneLooks.LookFor(null, luts));
    }

    [Fact]
    public void Every_scene_label_in_the_prompt_file_has_a_profile()
    {
        // Must match src/ArwDeck.Ai/Prompts/clip-prompts.json, category "scene".
        foreach (var scene in new[] { "Portrait", "Golden hour", "Night", "Landscape", "Food", "Street", "Indoors" })
            Assert.NotNull(SceneLooks.Find(scene));
    }

    [Fact]
    public void Night_is_brightened_less_than_an_unknown_scene()
    {
        var dark = ToneStats.Measure(TestImages.Scaled(TestImages.Scene(7), 0.3));
        var luts = new[] { Lut("sony-night-scene", LutKind.Default) };

        var night = AutoEdit.Suggest(dark, NightVec, Scenes, luts);
        var unknown = AutoEdit.Suggest(dark, null, Scenes, luts);

        Assert.Equal("Night", night.Scene);
        Assert.Equal("sony-night-scene", Path.GetFileNameWithoutExtension(night.Look!.Path));
        Assert.True(night.Tone.Exposure < unknown.Tone.Exposure, $"night {night.Tone.Exposure} vs {unknown.Tone.Exposure}");
        Assert.Null(unknown.Scene);
        Assert.Null(unknown.Look);
    }

    [Fact]
    public void Unsure_scene_gets_tone_only()
    {
        float[] between = VectorMath.Normalize([1, 1, 1]); // equally close to every scene
        var r = AutoEdit.Suggest(ToneStats.Measure(TestImages.Scene(7)), between, Scenes, [Lut("sony-portrait", LutKind.Default)]);
        Assert.Null(r.Scene);
        Assert.Null(r.Look);
    }

    [Fact]
    public void Applying_keeps_an_existing_look_when_none_was_found()
    {
        var s = new EditSettings { LutPath = "mine.cube", LutStrength = 40 };
        new AutoEditResult(new AutoToneResult(0.3, 0, 0, 0, 0, 0, 0, 0), null, 0, null).ApplyTo(s);
        Assert.Equal("mine.cube", s.LutPath);
        Assert.Equal(40, s.LutStrength);
        Assert.Equal(0.3, s.Exposure);
    }
}

public class TopicTagTests
{
    static readonly IReadOnlyList<PromptSet> Topics =
    [
        new("Winter", VectorMath.Normalize([1, 0, 0, 0])),
        new("Mountains", VectorMath.Normalize([0, 1, 0, 0])),
        new("Food", VectorMath.Normalize([0, 0, 1, 0])),
    ];

    [Fact]
    public void Several_topics_can_apply()
    {
        var tags = ZeroShot.Tags(VectorMath.Normalize([1, 1, 0, 0]), Topics);
        Assert.Equal(2, tags.Count);
        Assert.Contains("Winter", tags);
        Assert.Contains("Mountains", tags);
    }

    [Fact]
    public void Max_limits_the_count()
    {
        Assert.Single(ZeroShot.Tags(VectorMath.Normalize([1, 1, 0, 0]), Topics, max: 1));
    }
}

public class ToneStatsRoundTripTests
{
    [Fact]
    public void Rebuilding_from_parts_gives_the_same_stats()
    {
        var a = ToneStats.Measure(TestImages.Scaled(TestImages.Scene(8), 1.3, 1, 0.9));
        var b = ToneStats.FromParts(a.Histogram, a.MaxChannelHistogram, a.MidR, a.MidG, a.MidB, a.MidCount);
        Assert.Equal(a.Count, b.Count);
        Assert.Equal(a.P50, b.P50);
        Assert.Equal(a.P99, b.P99);
        Assert.Equal(a.Mean, b.Mean, 10);
        Assert.Equal(a.ClippedHighlights, b.ClippedHighlights, 10);
        Assert.Equal(a.ClippedShadows, b.ClippedShadows, 10);
        Assert.Equal(a.MidFraction, b.MidFraction, 10);
    }
}
