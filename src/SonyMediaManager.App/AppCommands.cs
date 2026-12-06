using System.Windows.Input;

namespace SonyMediaManager;

/// <summary>App-wide routed commands raised by shared controls (e.g. the title bar) and handled once in <see cref="App"/>.</summary>
public static class AppCommands
{
    public static readonly RoutedUICommand OpenSettings = new("Settings", nameof(OpenSettings), typeof(AppCommands));
}
