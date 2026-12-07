using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Navigation;
using ArwDeck.Theming;

namespace ArwDeck.Views;

/// <summary>Logo, version and credits. The version is of this build; the edition line says which UI it is (WPF here).</summary>
public partial class AboutWindow : ChromeWindow
{
    readonly IShellService _shell;

    public AboutWindow(IShellService shell)
    {
        _shell = shell;
        InitializeComponent();
        VersionText.Text = AppInfo.VersionString;
        EditionText.Text = $"WPF edition · {RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSDescription}";
    }

    void GitHub_Click(object sender, RoutedEventArgs e) => _shell.OpenUrl(AppInfo.AuthorUrl);

    void Link_Navigate(object sender, RequestNavigateEventArgs e)
    {
        _shell.OpenUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
