using System.Windows;
using SonyMediaManager.Theming;

namespace SonyMediaManager;

public partial class SettingsWindow : ChromeWindow
{
    public SettingsWindow(SettingsViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Closed += (_, _) => vm.Save();
    }

    public void ShowAbout() => AboutSection.BringIntoView();

    void Done_Click(object sender, RoutedEventArgs e) => Close();
}
