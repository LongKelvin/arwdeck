using System.Windows.Controls;
using System.Windows.Input;

namespace ArwDeck.Views;

/// <summary>Editor view: independent top-level window (own taskbar button), several can be open. The editing surface is <see cref="EditorCanvas"/>.</summary>
public partial class EditorWindow : Theming.ChromeWindow
{
    readonly EditorViewModel _vm;

    public EditorWindow(EditorViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        Closed += (_, _) => vm.Dispose();
    }

    void Strip_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Strip.SelectedItem != null) Strip.ScrollIntoView(Strip.SelectedItem);
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (EditorShortcuts.Handle(e, _vm)) return;
        if (e.OriginalSource is TextBox or ComboBox or Slider) return;
        switch (e.Key)
        {
            case Key.Right: _vm.NextCommand.Execute(null); e.Handled = true; break;
            case Key.Left: _vm.PreviousCommand.Execute(null); e.Handled = true; break;
            case Key.OemBackslash or Key.Oem5: if (!e.IsRepeat) _vm.IsComparing = true; break;
            case Key.Escape: Close(); break;
        }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5) _vm.IsComparing = false;
        base.OnPreviewKeyUp(e);
    }
}
