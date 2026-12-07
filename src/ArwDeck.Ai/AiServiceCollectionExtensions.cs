using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>CLIP image embedder (loads lazily, GPU when possible) and the shipped prompt embeddings.</summary>
    public static IServiceCollection AddAiServices(this IServiceCollection services, ClipModelOptions? options = null) => services
        .AddSingleton(options ?? new ClipModelOptions())
        .AddSingleton<IImageEmbedder, ClipImageEmbedder>()
        .AddSingleton<IPromptBank>(_ => PromptBank.LoadDefault());
}
