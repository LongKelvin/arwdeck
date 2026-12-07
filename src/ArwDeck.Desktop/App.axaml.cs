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

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var services = _services = new ServiceCollection()
            .AddMediaServices()
            .AddAiServices(sp => new ClipModelOptions
            {
                PreferGpu = sp.GetRequiredService<ISettingsStore>().Current.Ai.UseGpu,
                GpuCrashMarker = GpuCrashMarker,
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
