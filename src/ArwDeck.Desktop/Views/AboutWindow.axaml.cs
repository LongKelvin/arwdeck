using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

/// <summary>Logo, version and credits. The edition line says which UI this is (Avalonia here) and where it runs.</summary>
public partial class AboutWindow : Window
{
    readonly IShellService? _shell;

    public AboutWindow() { InitializeComponent(); }   // XAML designer only

    public AboutWindow(IShellService shell) : this()
    {
        _shell = shell;
        VersionText.Text = AppInfo.VersionString;
        EditionText.Text = $"Avalonia edition · {RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSDescription}";
    }

    void GitHub_Click(object? sender, RoutedEventArgs e) => _shell?.OpenUrl(AppInfo.AuthorUrl);
    void Link_Click(object? sender, RoutedEventArgs e) { if (sender is Button { Tag: string url }) _shell?.OpenUrl(url); }
    void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
