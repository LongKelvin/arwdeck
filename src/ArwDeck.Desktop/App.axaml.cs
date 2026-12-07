using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ArwDeck.Theming;
using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck;

/// <summary>Composition root: builds the service container and shows the main window.</summary>
public partial class App : Application
{
    ServiceProvider? _services;

    /// <summary>Set while the GPU model starts; left behind only if the driver crashed the app (see ClipModelOptions).</summary>
    public static string GpuCrashMarker { get; } = AppPaths.Combine("gpu-init.marker");

    /// <summary>
    /// The CLIP model: next to the app when bundled (developer builds), else in the data folder, where
    /// installer/desktop/download-ai-model.sh puts it (an app bundle or a package should stay read-only).
    /// </summary>
    static string ModelDirectory()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "models", ClipModelOptions.Family);
        return File.Exists(Path.Combine(bundled, "vision_model_fp16.onnx")) ? bundled : AppPaths.Combine("models", ClipModelOptions.Family);
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var services = _services = new ServiceCollection()
            .AddMediaServices()
            .AddAiServices(sp => new ClipModelOptions
            {
                PreferGpu = sp.GetRequiredService<ISettingsStore>().Current.Ai.UseGpu,
                GpuCrashMarker = GpuCrashMarker,
                Directory = ModelDirectory(),
            })
            .AddUiServices()
            .BuildServiceProvider();

        ThemeService.Initialize(services.GetRequiredService<ISettingsStore>());
        _ = services.GetRequiredService<ILutLibrary>().GetAsync(); // parse the looks in the background while the gallery loads

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = services.GetRequiredService<MainWindow>();
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.Exit += (_, _) => _services?.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
