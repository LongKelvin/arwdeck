namespace ArwDeck.Infrastructure;

/// <summary>
/// Measures photos for culling, topics and auto edit, through the <see cref="IAnalysisStore"/> cache: a photo is decoded at most
/// once (a ~1024 px version of the preview inside the ARW, else of the camera JPG), and an embedding is only computed when asked
/// for and the model is there. Photos run a few at a time: decoding over USB is the slow part, the GPU queue is serialised.
/// </summary>
public sealed class PhotoAnalyzer(IAnalysisStore store, IImageEmbedder embedder)
{
    const int Parallelism = 3;

    public IImageEmbedder Embedder => embedder;

    /// <summary>Upright analysis image, or null when the photo can't be decoded.</summary>
    public static PixelImage? LoadAnalysisImage(MediaItem item) =>
        WpfBitmaps.LoadSharpThumbnail(item, PhotoFeatures.AnalysisSide) is { } bmp ? PixelImageWpf.From(bmp) : null;

    /// <summary>Cached features only (no decoding); null when the photo hasn't been analysed.</summary>
    public PhotoFeatures? Cached(MediaItem item) => store.GetFeatures(PhotoIdentity.Of(item));

    /// <summary>
    /// Features of one photo: from the cache when they are complete enough, otherwise measured (and cached).
    /// Null for videos and undecodable files.
    /// </summary>
    public PhotoFeatures? Analyze(MediaItem item, bool withEmbedding, CancellationToken ct = default)
    {
        if (item.Kind != MediaKind.Photo) return null;
        var id = PhotoIdentity.Of(item);
        var cached = store.GetFeatures(id);
        bool wantEmbedding = withEmbedding && embedder.IsAvailable;
        if (cached != null && (!wantEmbedding || cached.HasEmbedding(embedder.ModelId))) return cached;

        ct.ThrowIfCancellationRequested();
        if (LoadAnalysisImage(item) is not { } img) return cached;
        var embedding = wantEmbedding ? embedder.Embed(img, ct) : null;
        var features = cached != null
            ? cached with { Embedding = embedding, EmbeddingModel = embedder.ModelId }   // only the embedding was missing
            : PhotoFeatures.Measure(img, embedding, embedder.ModelId);
        store.PutFeatures(id, features);
        return features;
    }

    /// <summary>
    /// Analyses many photos in the background. Reports how many are done; cancelling keeps what was finished (it is cached).
    /// Photos that fail to decode are left out of the result.
    /// </summary>
    public async Task<IReadOnlyDictionary<MediaItem, PhotoFeatures>> AnalyzeAsync(
        IReadOnlyList<MediaItem> items, bool withEmbedding, IProgress<int>? progress, CancellationToken ct)
    {
        var result = new System.Collections.Concurrent.ConcurrentDictionary<MediaItem, PhotoFeatures>();
        int done = 0;
        await Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = ct }, (item, token) =>
        {
            try
            {
                if (Analyze(item, withEmbedding, token) is { } f) result[item] = f;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { /* unreadable file: skipped, like a corrupt thumbnail */ }
            progress?.Report(Interlocked.Increment(ref done));
            return ValueTask.CompletedTask;
        });
        return result;
    }
}
