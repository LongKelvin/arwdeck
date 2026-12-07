using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow() : this(null!) { }   // XAML designer only

    public SettingsWindow(SettingsViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Closed += (_, _) => vm.Save();
    }

    public void ShowAbout() => AboutSection.BringIntoView();

    void Done_Click(object? sender, RoutedEventArgs e) => Close();
}
