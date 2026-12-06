using Microsoft.Extensions.DependencyInjection;

namespace SonyMediaManager.Services;

public static class UiServiceCollectionExtensions
{
    /// <summary>App (presentation) services and view models.</summary>
    public static IServiceCollection AddUiServices(this IServiceCollection services) => services
        .AddSingleton<IDialogService, DialogService>()
        .AddSingleton<IShellService, ShellService>()
        .AddSingleton<IWindowService, WindowService>()
        .AddSingleton<IDriveMonitor, DriveMonitor>()
        .AddSingleton<ExportCoordinator>()
        .AddSingleton<ThumbnailService>()
        .AddTransient<MainViewModel>()
        .AddTransient<MainWindow>()
        .AddTransient<AdjustViewModel>()
        .AddTransient<EditorViewModel>()
        .AddTransient<Func<EditorViewModel>>(sp => () => sp.GetRequiredService<EditorViewModel>())
        .AddTransient<SettingsViewModel>();
}
