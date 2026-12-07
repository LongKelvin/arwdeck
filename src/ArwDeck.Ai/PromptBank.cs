using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArwDeck.Ai;

/// <summary>
/// The prompt file: label sets per category, each label with the prompts that describe it and (once generated) their
/// ensembled text embedding. It is source-controlled; tools\promptgen fills in the embeddings for <see cref="Model"/>.
/// </summary>
public sealed class PromptFile
{
    public string Model { get; set; } = "";
    public Dictionary<string, List<PromptLabel>> Categories { get; set; } = new();

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static PromptFile Load(string path) => JsonSerializer.Deserialize<PromptFile>(File.ReadAllBytes(path), Json)!;
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json) + Environment.NewLine);
}

public sealed class PromptLabel
{
    public string Label { get; set; } = "";
    public List<string> Prompts { get; set; } = new();
    /// <summary>Float32 little-endian, base64 (compact and exact).</summary>
    public string? Embedding { get; set; }

    public float[]? Vector()
    {
        if (Embedding == null) return null;
        var bytes = Convert.FromBase64String(Embedding);
        var v = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, v, 0, bytes.Length);
        return v;
    }

    public void SetVector(float[] v)
    {
        var bytes = new byte[v.Length * 4];
        Buffer.BlockCopy(v, 0, bytes, 0, bytes.Length);
        Embedding = Convert.ToBase64String(bytes);
    }
}

/// <summary>Prompt embeddings shipped with the app (Prompts\clip-prompts.json next to the exe).</summary>
public sealed class PromptBank : IPromptBank
{
    public const string FileName = "clip-prompts.json";
    readonly Dictionary<string, IReadOnlyList<PromptSet>> _sets;

    public string ModelId { get; }

    public PromptBank(PromptFile file)
    {
        ModelId = file.Model;
        _sets = file.Categories.ToDictionary(
            c => c.Key,
            c => (IReadOnlyList<PromptSet>)c.Value.Where(l => l.Embedding != null).Select(l => new PromptSet(l.Label, l.Vector()!)).ToList(),
            StringComparer.OrdinalIgnoreCase);
    }

    public static PromptBank LoadDefault()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Prompts", FileName);
        return new PromptBank(File.Exists(path) ? PromptFile.Load(path) : new PromptFile());
    }

    public IReadOnlyList<PromptSet> Get(string category) => _sets.TryGetValue(category, out var s) ? s : [];
}
