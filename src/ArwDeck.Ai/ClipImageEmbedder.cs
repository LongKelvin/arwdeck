namespace ArwDeck.Ai;

/// <summary>CLIP vision encoder. The model loads on first use; if that fails the embedder reports itself unavailable.</summary>
public sealed class ClipImageEmbedder : IImageEmbedder, IDisposable
{
    readonly ClipModelOptions _options;
    readonly Lazy<OnnxModel?> _model;
    string _input = "pixel_values", _output = "image_embeds";

    public ClipImageEmbedder(ClipModelOptions options)
    {
        _options = options;
        _model = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Why the model is unavailable (missing file, load error), for logs and the settings page.</summary>
    public string? LoadError { get; private set; }

    public bool IsAvailable => _model.Value != null;
    public string ModelId => _options.ModelId;
    public string Device => _model.Value?.Device ?? "Unavailable";

    OnnxModel? Load()
    {
        if (!File.Exists(_options.VisionPath)) { LoadError = $"Model file not found: {_options.VisionPath}"; return null; }
        try
        {
            return Bind(OnnxSessions.Open(_options.VisionPath, _options.PreferGpu, _options.GpuCrashMarker,
                warmUp: m => Run(Bind(m), new float[3 * ClipPreprocess.Size * ClipPreprocess.Size])));
        }
        catch (Exception ex) { LoadError = ex.Message; return null; }
    }

    OnnxModel Bind(OnnxModel m)
    {
        _input = m.Session.InputMetadata.Keys.First();
        _output = OnnxSessions.PickOutput(m.Session, "image_embeds");
        return m;
    }

    float[] Run(OnnxModel m, float[] input)
    {
        int s = ClipPreprocess.Size;
        using var results = m.Run([OnnxSessions.FloatInput(m, _input, input, [1, 3, s, s])]);
        return VectorMath.Normalize(OnnxSessions.ReadFloats(results.First(r => r.Name == _output)));
    }

    public float[] Embed(PixelImage img, CancellationToken ct = default)
    {
        var m = _model.Value ?? throw new InvalidOperationException(LoadError ?? "CLIP model unavailable.");
        var input = ClipPreprocess.ToTensor(img);
        ct.ThrowIfCancellationRequested();
        return Run(m, input);
    }

    public void Dispose()
    {
        if (_model.IsValueCreated) _model.Value?.Dispose();
    }
}
