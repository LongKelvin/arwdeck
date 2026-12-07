using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Services;

public static class UiServiceCollectionExtensions
{
    /// <summary>App (presentation) services and view models.</summary>
    public static IServiceCollection AddUiServices(this IServiceCollection services) => services
        .AddSingleton<IDialogService, DialogService>()
        .AddSingleton<IToastService, ToastService>()
        .AddSingleton<IShellService, ShellService>()
        .AddSingleton<IWindowService, WindowService>()
        .AddSingleton<IUpdateService, UpdateService>()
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
