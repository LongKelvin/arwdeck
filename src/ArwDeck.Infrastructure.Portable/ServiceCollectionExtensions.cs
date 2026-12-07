using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Infrastructure;

public static class ServiceCollectionExtensions
{
    /// <summary>Core use cases + their cross-platform Infrastructure implementations.</summary>
    public static IServiceCollection AddMediaServices(this IServiceCollection services) => services
        .AddSingleton<ISettingsStore, JsonSettingsStore>()
        .AddSingleton<ILutLibrary, LutLibrary>()
        .AddSingleton<IImageLoader, SkiaImageLoader>()
        .AddSingleton<IImageEncoder, MagickImageEncoder>()
        .AddSingleton<ThumbnailCache>()
        .AddSingleton<IAnalysisStore, SqliteAnalysisStore>()
        .AddSingleton<PhotoAnalyzer>()
        .AddSingleton<IPhotoMetadataReader, MagickMetadataReader>()
        .AddSingleton<ExportService>()
        .AddSingleton<FileCopier>();
}
