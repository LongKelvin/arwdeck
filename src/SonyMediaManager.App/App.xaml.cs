using System.Windows;
using FluentDialogs;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace SonyMediaManager;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static IMessageBoxService Dialogs => Services.GetRequiredService<IMessageBoxService>();
    public static IToastService Toasts => Services.GetRequiredService<IToastService>();

    /// <summary>Service lookup for code not yet constructed by DI (windows/controls still being migrated).</summary>
    public static T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Services = new ServiceCollection()
            .AddFluentDialogs(o =>
            {
                o.DefaultPreset = MessageBoxTheme.Dark;   // ThemeService switches it to match the app
                o.UseSystemAccentColor = false;           // ThemeService sets the accent (Windows or preset)
            })
            .AddMediaServices()
            .AddUiServices()
            .BuildServiceProvider();

        Theming.ThemeService.Initialize(Get<ISettingsStore>()); // Safelight tokens + Fluent controls + FluentDialogs, follows Windows live
        ThumbnailService.Start(Dispatcher, Get<ThumbnailCache>());
        _ = Get<ILutLibrary>().GetAsync(); // parse the looks in the background while the gallery loads
        Get<MainWindow>().Show();
    }
}
