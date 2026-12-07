using System.Windows.Threading;

namespace ArwDeck.Views;

public partial class LookGroupPickerView : System.Windows.Controls.UserControl
{
    public LookGroupPickerView()
    {
        InitializeComponent();
        // Ready to type a new group name, the suggested one selected so typing replaces it. The dialog focuses its default
        // button when it opens, so take the focus back once that is done.
        Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { NameBox.Focus(); NameBox.SelectAll(); });
    }
}
