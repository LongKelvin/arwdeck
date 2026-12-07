using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

/// <summary>Review of near-duplicate groups. Click a shot to toggle its delete mark.</summary>
public partial class CullWindow : Window
{
    public CullWindow() : this(null!) { }   // XAML designer only

    public CullWindow(CullViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.CloseRequested += Close;
    }

    void Shot_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CullShotViewModel s) s.ToggleCommand.Execute(null);
    }

    void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
