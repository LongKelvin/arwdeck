using System.Windows.Controls;

namespace SonyMediaManager.Views;

public partial class AdjustView : UserControl
{
    public AdjustView()
    {
        InitializeComponent();
        // Keep the chosen look in view when another photo (with another look) is shown.
        LookList.SelectionChanged += (_, _) => { if (LookList.SelectedItem != null) LookList.ScrollIntoView(LookList.SelectedItem); };
    }
}
