namespace ArwDeck.Core;

/// <summary>
/// Turns a photo into a unit-length embedding (CLIP). Optional: when the model files are missing or fail to load,
/// <see cref="IsAvailable"/> is false and analysis carries on without it (hashing, sharpness and exposure still work).
/// Thread-safe.
/// </summary>
public interface IImageEmbedder
{
    /// <summary>Loads the model on first call (about a second), then answers from memory.</summary>
    bool IsAvailable { get; }
    /// <summary>Identifies model + variant; part of every cache key so a model change invalidates stored embeddings.</summary>
    string ModelId { get; }
    /// <summary>Where inference runs, for the UI ("GPU (DirectML)" / "CPU").</summary>
    string Device { get; }
    /// <summary>Unit-length embedding of an upright photo (any size; only its centre square is seen).</summary>
    float[] Embed(PixelImage img, CancellationToken ct = default);
}

/// <summary>Label sets with text embeddings computed ahead of time by the same model as <see cref="IImageEmbedder"/>.</summary>
public interface IPromptBank
{
    string ModelId { get; }
    /// <summary>Labels of a category ("topic", "scene", "quality"); empty when unknown.</summary>
    IReadOnlyList<PromptSet> Get(string category);
}

/// <summary>
/// Per-photo data kept between sessions, keyed by <see cref="PhotoIdentity"/>: analysis results (a cache, safe to clear) and the
/// edit recipe (the user's work). Nothing is ever written to the card. Thread-safe.
/// </summary>
public interface IAnalysisStore
{
    PhotoFeatures? GetFeatures(string id);
    void PutFeatures(string id, PhotoFeatures features);
    /// <summary>Saved edit recipe, or null when the photo has none.</summary>
    EditSettings? GetEdit(string id);
    /// <summary>Saves the recipe; null or a default recipe removes it.</summary>
    void PutEdit(string id, EditSettings? settings);
    /// <summary>Size of the analysis cache (edits are not counted: they are not a cache).</summary>
    (long Bytes, int Photos) MeasureFeatures();
    /// <summary>Drops the analysis cache; saved edits stay.</summary>
    void ClearFeatures();
}

public static class PromptCategories
{
    /// <summary>Filter topics (season, subject).</summary>
    public const string Topic = "topic";
    /// <summary>Scene types for picking a look in auto edit.</summary>
    public const string Scene = "scene";
    /// <summary>Two labels: <see cref="QualityGood"/> and <see cref="QualityBad"/>, for the keep-best-shot tie-break.</summary>
    public const string Quality = "quality";
    public const string QualityGood = "good";
    public const string QualityBad = "bad";
}
