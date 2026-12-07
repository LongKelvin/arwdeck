namespace ArwDeck.Ai;

/// <summary>Where the CLIP files are and how to run them. Defaults: models\clip-vit-b32 next to the exe.</summary>
public sealed record ClipModelOptions
{
    /// <summary>Family name; with the variant it forms the <see cref="ModelId"/> stored next to cached embeddings.</summary>
    public const string Family = "clip-vit-b32";

    public string Directory { get; init; } = Path.Combine(AppContext.BaseDirectory, "models", Family);
    /// <summary>
    /// fp16: identical embeddings to fp32 (cosine 1.0000 on real photos) at half the size, 6 ms per photo on DirectML, 36 ms on the
    /// CPU. The int8 exports are not usable: their embeddings drift to cosine 0.85 of fp32 and they crash DirectML natively.
    /// </summary>
    public string VisionFile { get; init; } = "vision_model_fp16.onnx";
    /// <summary>Only the prompt generator (and, later, user-typed topics) needs this; fp32 because int8 drifts to cosine 0.89.</summary>
    public string TextFile { get; init; } = "text_model.onnx";
    public string TokenizerFile { get; init; } = "tokenizer.json";
    /// <summary>Try the GPU (DirectML) first; any failure falls back to the CPU.</summary>
    public bool PreferGpu { get; init; } = true;
    /// <summary>
    /// File that exists only while a GPU session is being created. If it is still there at the next start, the driver took the
    /// process down (a native crash .NET cannot catch), so the GPU is skipped from then on. Null: no protection.
    /// </summary>
    public string? GpuCrashMarker { get; init; }

    /// <summary>Image and text embeddings only match when both come from the same weights; the vision file name tells the variant.</summary>
    public string ModelId
    {
        get
        {
            var variant = Path.GetFileNameWithoutExtension(VisionFile).Replace("vision_model", "").TrimStart('_');
            return $"{Family}/{(variant.Length > 0 ? variant : "fp32")}";
        }
    }

    public string VisionPath => Path.Combine(Directory, VisionFile);
    public string TextPath => Path.Combine(Directory, TextFile);
    public string TokenizerPath => Path.Combine(Directory, TokenizerFile);
}
