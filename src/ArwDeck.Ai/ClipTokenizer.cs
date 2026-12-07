using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArwDeck.Ai;

/// <summary>
/// CLIP's byte-level BPE tokenizer (as in openai/CLIP simple_tokenizer.py), read from a Hugging Face tokenizer.json.
/// Lower-cases, splits into words, applies merges with a "&lt;/w&gt;" end-of-word marker, and frames the ids with
/// start / end tokens, padded with the end token to <see cref="ContextLength"/>.
/// </summary>
public sealed partial class ClipTokenizer
{
    public const int ContextLength = 77;
    const string EndOfWord = "</w>";

    readonly Dictionary<string, int> _vocab;
    readonly Dictionary<(string, string), int> _ranks;
    readonly Dictionary<string, string[]> _cache = new();
    static readonly string[] ByteToChar = BuildByteMap();

    public int StartToken { get; }
    public int EndToken { get; }

    ClipTokenizer(Dictionary<string, int> vocab, Dictionary<(string, string), int> ranks)
    {
        _vocab = vocab; _ranks = ranks;
        StartToken = vocab["<|startoftext|>"];
        EndToken = vocab["<|endoftext|>"];
    }

    public static ClipTokenizer Load(string tokenizerJson)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(tokenizerJson));
        var model = doc.RootElement.GetProperty("model");
        var vocab = model.GetProperty("vocab").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());
        var ranks = new Dictionary<(string, string), int>();
        int rank = 0;
        foreach (var m in model.GetProperty("merges").EnumerateArray())
        {
            // Older files store "a b", newer ones ["a", "b"].
            var (a, b) = m.ValueKind == JsonValueKind.Array
                ? (m[0].GetString()!, m[1].GetString()!)
                : m.GetString()!.Split(' ', 2) is [var x, var y] ? (x, y) : throw new FormatException($"Bad merge: {m}");
            ranks.TryAdd((a, b), rank++);
        }
        return new ClipTokenizer(vocab, ranks);
    }

    [GeneratedRegex(@"<\|startoftext\|>|<\|endoftext\|>|'s|'t|'re|'ve|'m|'ll|'d|[\p{L}]+|[\p{N}]|[^\s\p{L}\p{N}]+", RegexOptions.IgnoreCase)]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Token ids without start / end tokens.</summary>
    public IReadOnlyList<int> Tokenize(string text)
    {
        var ids = new List<int>();
        text = Spaces().Replace(text, " ").Trim().ToLowerInvariant();
        foreach (Match w in WordPattern().Matches(text))
        {
            var mapped = string.Concat(Encoding.UTF8.GetBytes(w.Value).Select(b => ByteToChar[b]));
            foreach (var piece in Bpe(mapped)) ids.Add(_vocab[piece]);
        }
        return ids;
    }

    /// <summary>Model input: start, tokens (truncated), end, then end-token padding to 77.</summary>
    public long[] Encode(string text)
    {
        var ids = Tokenize(text);
        var row = new long[ContextLength];
        Array.Fill(row, EndToken);
        row[0] = StartToken;
        int n = Math.Min(ids.Count, ContextLength - 2);
        for (int i = 0; i < n; i++) row[i + 1] = ids[i];
        row[n + 1] = EndToken;
        return row;
    }

    string[] Bpe(string word)
    {
        lock (_cache) if (_cache.TryGetValue(word, out var hit)) return hit;

        var parts = word.Select(c => c.ToString()).ToList();
        parts[^1] += EndOfWord;
        while (parts.Count > 1)
        {
            int best = -1, bestRank = int.MaxValue;
            for (int i = 0; i < parts.Count - 1; i++)
                if (_ranks.TryGetValue((parts[i], parts[i + 1]), out var r) && r < bestRank) { bestRank = r; best = i; }
            if (best < 0) break;

            // Merge every occurrence of the best pair, left to right.
            var (a, b) = (parts[best], parts[best + 1]);
            var next = new List<string>(parts.Count);
            for (int i = 0; i < parts.Count; i++)
            {
                if (i < parts.Count - 1 && parts[i] == a && parts[i + 1] == b) { next.Add(a + b); i++; }
                else next.Add(parts[i]);
            }
            parts = next;
        }

        var result = parts.ToArray();
        lock (_cache) _cache[word] = result;
        return result;
    }

    /// <summary>GPT-2 / CLIP byte-to-unicode map: printable bytes map to themselves, the rest to code points from 256 up.</summary>
    static string[] BuildByteMap()
    {
        var map = new string[256];
        var direct = Enumerable.Range('!', '~' - '!' + 1).Concat(Enumerable.Range('¡', '¬' - '¡' + 1)).Concat(Enumerable.Range('®', 'ÿ' - '®' + 1)).ToHashSet();
        int n = 0;
        for (int b = 0; b < 256; b++) map[b] = ((char)(direct.Contains(b) ? b : 256 + n++)).ToString();
        return map;
    }
}
