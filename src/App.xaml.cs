using System.Windows;
using FluentDialogs;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace A6400MediaManager;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static IMessageBoxService Dialogs => Services.GetRequiredService<IMessageBoxService>();
    public static IToastService Toasts => Services.GetRequiredService<IToastService>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Services = new ServiceCollection()
            .AddFluentDialogs(o =>
            {
                o.DefaultPreset = MessageBoxTheme.Dark;   // ThemeService switches it to match the app
                o.UseSystemAccentColor = false;           // ThemeService sets the accent (Windows or preset)
            })
            .BuildServiceProvider();

        Theming.ThemeService.Initialize(); // Safelight tokens + Fluent controls + FluentDialogs, follows Windows live
        ThumbnailService.Start(Dispatcher);
        _ = LutLibrary.GetAsync(); // parse the looks in the background while the gallery loads
        new MainWindow().Show();
    }
}
