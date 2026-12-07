namespace ArwDeck.Core;

/// <summary>A label (topic or scene) and its text embedding: the unit-length mean of its prompts' embeddings.</summary>
public sealed record PromptSet(string Label, float[] Embedding)
{
    public static PromptSet FromPrompts(string label, IEnumerable<float[]> promptEmbeddings) =>
        new(label, VectorMath.MeanDirection(promptEmbeddings));
}

/// <param name="Similarity">Cosine similarity between image and label (CLIP: roughly 0.15..0.35).</param>
/// <param name="Probability">Softmax over the labels that were compared (sums to 1 across them).</param>
public readonly record struct LabelScore(string Label, float Similarity, float Probability);

/// <summary>Zero-shot classification: compares an image embedding with label embeddings from the same CLIP model.</summary>
public static class ZeroShot
{
    /// <summary>CLIP's learned temperature (exp of logit_scale, capped at 100 in training).</summary>
    public const float ClipLogitScale = 100f;

    /// <summary>Every label with its score, best first.</summary>
    public static IReadOnlyList<LabelScore> Classify(ReadOnlySpan<float> image, IReadOnlyList<PromptSet> labels, float logitScale = ClipLogitScale)
    {
        if (labels.Count == 0) return [];
        var sims = new float[labels.Count];
        for (int i = 0; i < sims.Length; i++) sims[i] = VectorMath.Cosine(image, labels[i].Embedding);

        float max = sims.Max();
        var exps = sims.Select(s => MathF.Exp(logitScale * (s - max))).ToArray();
        float total = exps.Sum();
        return Enumerable.Range(0, sims.Length)
            .Select(i => new LabelScore(labels[i].Label, sims[i], exps[i] / total))
            .OrderByDescending(s => s.Similarity)
            .ToList();
    }

    /// <summary>
    /// Topics for a photo (several can apply: "Winter" and "Mountains"): the labels whose softmax share is at least
    /// <paramref name="minProbability"/>, best first, at most <paramref name="max"/>. A photo that fits nothing well gets none.
    /// </summary>
    public static IReadOnlyList<string> Tags(ReadOnlySpan<float> image, IReadOnlyList<PromptSet> topics, float minProbability = 0.2f, int max = 3) =>
        Classify(image, topics).Where(s => s.Probability >= minProbability).Take(max).Select(s => s.Label).ToList();

    /// <summary>
    /// Image-vs-prompt score for one attribute measured against its opposite (e.g. "a sharp, well-composed photo" vs
    /// "a blurry, badly exposed photo"): the probability of the positive side, 0..1. Comparing against a contrast prompt
    /// cancels most of what the picture's content does to the raw similarity.
    /// </summary>
    public static float Contrastive(ReadOnlySpan<float> image, float[] positive, float[] negative, float logitScale = ClipLogitScale)
    {
        float d = logitScale * (VectorMath.Cosine(image, positive) - VectorMath.Cosine(image, negative));
        return 1f / (1f + MathF.Exp(-d));
    }
}
