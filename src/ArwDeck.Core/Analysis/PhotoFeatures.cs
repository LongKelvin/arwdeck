namespace ArwDeck.Core;

/// <summary>
/// Everything analysis knows about one photo, measured once on a ~1024 px preview and cached. The embedding is optional
/// (no model, or not asked for yet) and belongs to <see cref="EmbeddingModel"/>.
/// </summary>
public sealed record PhotoFeatures(ulong DHash, ulong PHash, Sharpness Sharpness, ToneStats Tone, float[]? Embedding, string? EmbeddingModel)
{
    /// <summary>Long side of the image analysis looks at: enough for sharpness, small enough to decode fast over USB.</summary>
    public const int AnalysisSide = SharpnessMeter.AnalysisSide;

    /// <summary>Measures an upright photo. Pass the embedding (and its model) when there is one.</summary>
    public static PhotoFeatures Measure(PixelImage img, float[]? embedding = null, string? model = null)
    {
        var gray = GrayImage.From(img, AnalysisSide);
        return new PhotoFeatures(PerceptualHash.DHash(gray), PerceptualHash.PHash(gray), SharpnessMeter.Measure(gray), ToneStats.Measure(img),
                                 embedding, embedding == null ? null : model);
    }

    public bool HasEmbedding(string model) => Embedding != null && EmbeddingModel == model;
}

/// <summary>Identifies a shot across sessions, drive letters and card readers (the same card can mount as E: or F:).</summary>
public static class PhotoIdentity
{
    public static string Of(MediaItem item) => $"{item.DisplayName}|{item.Taken.Ticks}|{item.TotalBytes}";
}
