using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ArwDeck.Ai;

/// <summary>
/// CLIP text encoder. The app ships prompt embeddings computed ahead of time (see <see cref="PromptBank"/>), so this only runs in
/// the prompt generator, and later for topics the user types in. Runs on the CPU: a few short prompts are not worth a GPU upload.
/// </summary>
public sealed class ClipTextEmbedder : IDisposable
{
    readonly OnnxModel _model;
    readonly ClipTokenizer _tokenizer;
    readonly string _output;
    readonly bool _wantsMask;

    public ClipTextEmbedder(ClipModelOptions options)
    {
        _tokenizer = ClipTokenizer.Load(options.TokenizerPath);
        _model = OnnxSessions.Open(options.TextPath, preferGpu: false);
        _output = OnnxSessions.PickOutput(_model.Session, "text_embeds");
        _wantsMask = _model.Session.InputMetadata.ContainsKey("attention_mask");
    }

    public ClipTokenizer Tokenizer => _tokenizer;

    /// <summary>Unit-length embeddings, one per text.</summary>
    public float[][] Embed(IReadOnlyList<string> texts)
    {
        int n = texts.Count, len = ClipTokenizer.ContextLength;
        var ids = new long[n * len];
        var mask = new long[n * len];
        for (int i = 0; i < n; i++)
        {
            var row = _tokenizer.Encode(texts[i]);
            row.CopyTo(ids, i * len);
            int real = Array.IndexOf(row, (long)_tokenizer.EndToken) + 1; // start .. first end token
            for (int j = 0; j < real; j++) mask[i * len + j] = 1;
        }

        var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, [n, len])) };
        if (_wantsMask) inputs.Add(NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, [n, len])));

        using var results = _model.Run(inputs);
        var flat = OnnxSessions.ReadFloats(results.First(r => r.Name == _output));
        int dim = flat.Length / n;
        return Enumerable.Range(0, n).Select(i => VectorMath.Normalize(flat.AsSpan(i * dim, dim).ToArray())).ToArray();
    }

    public void Dispose() => _model.Dispose();
}
