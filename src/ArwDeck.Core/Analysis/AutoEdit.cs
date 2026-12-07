namespace ArwDeck.Core;

/// <summary>How auto edit treats one scene type: which look it prefers and how hard AutoTone may push.</summary>
/// <param name="LookFiles">File names (without .cube) of preferred looks, first match wins; app default looks before the brands.</param>
public sealed record SceneProfile(string Scene, string[] LookFiles, AutoToneOptions Tone);

/// <summary>
/// Scene labels (the "scene" prompt category) mapped to looks and tone behaviour. Night shots keep their darkness, sunsets
/// their warmth; everything else gets the default treatment.
/// </summary>
public static class SceneLooks
{
    static readonly AutoToneOptions Default = new();

    public static IReadOnlyList<SceneProfile> Profiles { get; } =
    [
        new("Portrait", ["sony-portrait", "canon-portrait"], Default),
        new("Golden hour", ["sony-sunset"], Default with { WhiteBalanceStrength = 0 }),
        new("Night", ["sony-night-scene"], Default with { MaxEv = 0.7, Strength = 0.4, WhiteBalanceStrength = 0.25 }),
        new("Landscape", ["sony-landscape", "canon-landscape"], Default),
        new("Food", ["sony-vivid"], Default with { WhiteBalanceStrength = 0.7 }),
        new("Street", ["sony-clear"], Default),
        new("Indoors", ["sony-light"], Default with { WhiteBalanceStrength = 0.7 }),
    ];

    public static SceneProfile? Find(string? scene) =>
        scene == null ? null : Profiles.FirstOrDefault(p => string.Equals(p.Scene, scene, StringComparison.OrdinalIgnoreCase));

    public static AutoToneOptions ToneFor(string? scene) => Find(scene)?.Tone ?? Default;

    /// <summary>The scene's preferred look among <paramref name="luts"/> (the app's default looks first), or null.</summary>
    public static CubeLut? LookFor(string? scene, IReadOnlyList<CubeLut> luts)
    {
        if (Find(scene) is not { } p) return null;
        foreach (var file in p.LookFiles)
        {
            var matches = luts.Where(l => string.Equals(System.IO.Path.GetFileNameWithoutExtension(l.Path), file, StringComparison.OrdinalIgnoreCase));
            if (matches.OrderBy(l => l.Kind == LutKind.Default ? 0 : l.Kind == LutKind.Brand ? 1 : 2).FirstOrDefault() is { } hit) return hit;
        }
        return null;
    }
}

/// <summary>An auto edit: tone sliders, plus the detected scene and its look when the scene was recognised with confidence.</summary>
public sealed record AutoEditResult(AutoToneResult Tone, string? Scene, float SceneProbability, CubeLut? Look)
{
    /// <summary>Tone sliders always; the look only when one was found (an existing look is kept otherwise).</summary>
    public void ApplyTo(EditSettings s)
    {
        Tone.ApplyTo(s);
        if (Look != null) { s.LutPath = Look.Path; s.LutStrength = 100; }
    }

    public string Describe() =>
        Scene == null ? "Auto: exposure and tone"
            : Look == null ? $"Auto: {Scene} ({SceneProbability:P0})"
            : $"Auto: {Scene} ({SceneProbability:P0}) · look {Look.Name}";
}

public static class AutoEdit
{
    /// <summary>Scenes below this softmax share are treated as unknown: tone only, no look.</summary>
    public const float MinSceneProbability = 0.35f;

    /// <param name="embedding">CLIP embedding of the photo; null = tone only.</param>
    /// <param name="scenes">The "scene" prompt set.</param>
    public static AutoEditResult Suggest(ToneStats tone, float[]? embedding, IReadOnlyList<PromptSet> scenes, IReadOnlyList<CubeLut> luts,
                                         float minSceneProbability = MinSceneProbability)
    {
        string? scene = null; float p = 0;
        if (embedding != null && scenes.Count > 0 && ZeroShot.Classify(embedding, scenes) is [var top, ..] && top.Probability >= minSceneProbability)
            (scene, p) = (top.Label, top.Probability);
        return new AutoEditResult(AutoTone.Suggest(tone, SceneLooks.ToneFor(scene)), scene, p, SceneLooks.LookFor(scene, luts));
    }
}
