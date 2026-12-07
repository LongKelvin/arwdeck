using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

public class ZeroShotTests
{
    [Fact]
    public void Closest_label_wins_and_probabilities_sum_to_one()
    {
        PromptSet[] labels =
        [
            new("winter", VectorMath.Normalize([0, 1, 0])),
            new("spring", VectorMath.Normalize([1, 0.2f, 0])),
            new("night", VectorMath.Normalize([0, 0, 1])),
        ];
        var scores = ZeroShot.Classify([0.9f, 0.3f, 0.05f], labels);

        Assert.Equal("spring", scores[0].Label);
        Assert.Equal(1f, scores.Sum(s => s.Probability), 4);
    }

    [Fact]
    public void Contrastive_favours_the_nearer_prompt()
    {
        float[] pos = [1, 0], neg = [0, 1];
        Assert.True(ZeroShot.Contrastive([0.8f, 0.2f], pos, neg) > 0.5f);
        Assert.True(ZeroShot.Contrastive([0.2f, 0.8f], pos, neg) < 0.5f);
    }

    [Fact]
    public void Prompt_ensemble_is_unit_length()
    {
        var p = PromptSet.FromPrompts("x", [[3, 0], [0, 5]]);
        Assert.Equal(1f, VectorMath.Norm(p.Embedding), 5);
        Assert.Equal(p.Embedding[0], p.Embedding[1], 5);
    }
}
