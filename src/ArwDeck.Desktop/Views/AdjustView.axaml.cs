using Avalonia.Controls;
using Avalonia.Input;

namespace ArwDeck.Views;

public partial class AdjustView : UserControl
{
    public AdjustView()
    {
        InitializeComponent();
        // Keep the chosen look in view when another photo (with another look) is shown.
        LookList.SelectionChanged += (_, _) => { if (LookList.SelectedItem != null) LookList.ScrollIntoView(LookList.SelectedItem); };
    }

    void SliderLabel_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SliderViewModel s) s.ResetCommand.Execute(null);
    }
}
