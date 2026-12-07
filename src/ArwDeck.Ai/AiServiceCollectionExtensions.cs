using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>CLIP image embedder (loads lazily, GPU when possible) and the shipped prompt embeddings.</summary>
    /// <param name="options">Builds the model options (e.g. from user settings); defaults when null.</param>
    public static IServiceCollection AddAiServices(this IServiceCollection services, Func<IServiceProvider, ClipModelOptions>? options = null) => services
        .AddSingleton(sp => options?.Invoke(sp) ?? new ClipModelOptions())
        .AddSingleton<IImageEmbedder, ClipImageEmbedder>()
        .AddSingleton<IPromptBank>(_ => PromptBank.LoadDefault());
}
