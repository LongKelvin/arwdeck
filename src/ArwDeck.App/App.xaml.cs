using System.Windows;
using System.Windows.Input;
using FluentDialogs;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck;

/// <summary>Composition root: builds the service container and shows the main window.</summary>
public partial class App : Application
{
    ServiceProvider? _services;

    /// <summary>Set while the GPU model starts; left behind only if the driver crashed the app (see ClipModelOptions).</summary>
    public static string GpuCrashMarker { get; } = AppPaths.Combine("gpu-init.marker");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var services = _services = new ServiceCollection()
            .AddFluentDialogs(o =>
            {
                o.DefaultPreset = MessageBoxTheme.Dark;   // ThemeService switches it to match the app
                o.UseSystemAccentColor = false;           // ThemeService sets the accent (Windows or preset)
            })
            .AddMediaServices()
            .AddAiServices(sp => new ClipModelOptions
            {
                PreferGpu = sp.GetRequiredService<ISettingsStore>().Current.Ai.UseGpu,
                GpuCrashMarker = GpuCrashMarker,
            })
            .AddUiServices()
            .BuildServiceProvider();

        // Safelight tokens + Fluent controls + FluentDialogs, follows Windows live
        Theming.ThemeService.Initialize(services.GetRequiredService<ISettingsStore>(), services.GetRequiredService<IFluentDialogThemeService>());
        _ = services.GetRequiredService<ILutLibrary>().GetAsync(); // parse the looks in the background while the gallery loads

        // Title-bar settings button, in every window
        var windows = services.GetRequiredService<IWindowService>();
        CommandManager.RegisterClassCommandBinding(typeof(Window),
            new CommandBinding(AppCommands.OpenSettings, (_, _) => windows.ShowSettings()));

        services.GetRequiredService<MainWindow>().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }
}
