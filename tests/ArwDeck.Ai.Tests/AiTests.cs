using ArwDeck.Ai;
using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Ai.Tests;

/// <summary>The repo's models\clip-vit-b32 (tools\fetch-models.ps1). Tests that need a file skip when it is missing (CI).</summary>
static class Models
{
    public static readonly string Dir = Find();

    static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ArwDeck.sln"))) return Path.Combine(d.FullName, "models", ClipModelOptions.Family);
        return "";
    }

    public static ClipModelOptions Options(bool gpu = false) => new() { Directory = Dir, PreferGpu = gpu };

    public static void Require(string file)
    {
        if (!File.Exists(Path.Combine(Dir, file))) Assert.Skip($"{file} not downloaded (tools/fetch-models.ps1 -Dev)");
    }

    public static PixelImage Solid(byte r, byte g, byte b, int w = 320, int h = 240)
    {
        var px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
        return new PixelImage { Pixels = px, Width = w, Height = h };
    }
}

public class ClipTokenizerTests
{
    [Fact]
    public void Matches_the_reference_tokenizer()
    {
        Models.Require("tokenizer.json");
        var t = ClipTokenizer.Load(Path.Combine(Models.Dir, "tokenizer.json"));

        // openai/CLIP: "a photo of a cat" -> <start> a photo of a cat <end>
        Assert.Equal([49406, 320, 1125, 539, 320, 2368, 49407], t.Encode("a photo of a cat").Take(7));
        Assert.Equal(ClipTokenizer.ContextLength, t.Encode("x").Length);
        Assert.Equal(t.Encode("A  Photo of a CAT"), t.Encode("a photo of a cat")); // case and spacing do not matter
    }

    [Fact]
    public void Long_text_is_truncated_and_still_ends_with_the_end_token()
    {
        Models.Require("tokenizer.json");
        var t = ClipTokenizer.Load(Path.Combine(Models.Dir, "tokenizer.json"));
        var row = t.Encode(string.Join(" ", Enumerable.Repeat("mountain", 200)));
        Assert.Equal(t.EndToken, row[^1]);
    }
}

public class ImageEmbedderTests
{
    [Fact]
    public void Embeddings_are_unit_length_512d()
    {
        Models.Require("vision_model_fp16.onnx");
        using var e = new ClipImageEmbedder(Models.Options());
        var v = e.Embed(Models.Solid(200, 30, 30));
        Assert.Equal(512, v.Length);
        Assert.Equal(1f, VectorMath.Norm(v), 3);
        Assert.Equal("CPU", e.Device);
        Assert.Equal("clip-vit-b32/fp16", e.ModelId);
    }

    [Fact]
    public void Gpu_and_cpu_agree()
    {
        Models.Require("vision_model_fp16.onnx");
        using var cpu = new ClipImageEmbedder(Models.Options());
        using var gpu = new ClipImageEmbedder(Models.Options(gpu: true));
        if (!gpu.Device.StartsWith("GPU")) Assert.Skip("no DirectML device");
        var img = Models.Solid(40, 120, 200);
        Assert.True(VectorMath.Cosine(cpu.Embed(img), gpu.Embed(img)) > 0.999f);
    }

    [Fact]
    public void Missing_model_is_unavailable_not_an_exception()
    {
        using var e = new ClipImageEmbedder(Models.Options() with { Directory = Path.Combine(Path.GetTempPath(), "no-such-models") });
        Assert.False(e.IsAvailable);
        Assert.Equal("Unavailable", e.Device);
        Assert.Contains("not found", e.LoadError);
    }

    [Fact]
    public void Colours_match_their_names()
    {
        Models.Require("vision_model_fp16.onnx");
        Models.Require("text_model.onnx");
        using var image = new ClipImageEmbedder(Models.Options());
        using var text = new ClipTextEmbedder(Models.Options());
        string[] names = ["red", "green", "blue", "yellow"];
        var labels = text.Embed(names.Select(n => $"a plain {n} image").ToList()).Select((v, i) => new PromptSet(names[i], v)).ToList();

        Assert.Equal("red", ZeroShot.Classify(image.Embed(Models.Solid(220, 20, 20)), labels)[0].Label);
        Assert.Equal("green", ZeroShot.Classify(image.Embed(Models.Solid(20, 200, 40)), labels)[0].Label);
        Assert.Equal("blue", ZeroShot.Classify(image.Embed(Models.Solid(20, 40, 220)), labels)[0].Label);
    }
}

public class GpuSafetyTests
{
    [Theory]
    [InlineData("vision_model_quantized.onnx")]
    [InlineData("vision_model_int8.onnx")]
    [InlineData("vision_model_uint8.onnx")]
    [InlineData("vision_model_q4.onnx")]
    [InlineData("vision_model_bnb4.onnx")]
    public void Quantized_models_never_go_to_the_gpu(string file) => Assert.False(OnnxSessions.GpuAllowed(file, null));

    [Fact]
    public void A_left_over_crash_marker_keeps_the_gpu_off()
    {
        var marker = Path.Combine(Path.GetTempPath(), $"arwdeck-gpu-{Guid.NewGuid():N}.marker");
        Assert.True(OnnxSessions.GpuAllowed("vision_model_fp16.onnx", marker));
        File.WriteAllText(marker, "");
        try { Assert.False(OnnxSessions.GpuAllowed("vision_model_fp16.onnx", marker)); }
        finally { File.Delete(marker); }
    }

    [Fact]
    public void A_clean_gpu_start_leaves_no_marker()
    {
        Models.Require("vision_model_fp16.onnx");
        var marker = Path.Combine(Path.GetTempPath(), $"arwdeck-gpu-{Guid.NewGuid():N}.marker");
        using var e = new ClipImageEmbedder(Models.Options(gpu: true) with { GpuCrashMarker = marker });
        Assert.True(e.IsAvailable);
        Assert.False(File.Exists(marker));
    }
}

public class PromptBankTests
{
    static PromptBank Shipped() => new(PromptFile.Load(Path.Combine(AppContext.BaseDirectory, "Prompts", PromptBank.FileName)));

    [Fact]
    public void Shipped_prompts_have_embeddings_for_every_label()
    {
        var file = PromptFile.Load(Path.Combine(AppContext.BaseDirectory, "Prompts", PromptBank.FileName));
        Assert.Equal(ClipModelOptions.Family, file.Model);
        Assert.All(file.Categories.SelectMany(c => c.Value), l =>
        {
            var v = l.Vector();
            Assert.NotNull(v);
            Assert.Equal(512, v!.Length);
            Assert.Equal(1f, VectorMath.Norm(v), 3);
        });
    }

    [Fact]
    public void Categories_the_app_relies_on_are_there()
    {
        var bank = Shipped();
        Assert.NotEmpty(bank.Get(PromptCategories.Topic));
        Assert.NotEmpty(bank.Get(PromptCategories.Scene));
        Assert.Equal([PromptCategories.QualityGood, PromptCategories.QualityBad], bank.Get(PromptCategories.Quality).Select(l => l.Label));
        Assert.Empty(bank.Get("no-such-category"));
    }
}
