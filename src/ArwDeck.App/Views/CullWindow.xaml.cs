using System.Windows;

namespace ArwDeck.Views;

/// <summary>Modal review of near-duplicate groups; see <see cref="CullViewModel"/>.</summary>
public partial class CullWindow : Theming.ChromeWindow
{
    public CullWindow(CullViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.CloseRequested += Close;
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
