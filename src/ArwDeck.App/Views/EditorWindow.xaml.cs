using System.Windows.Controls;
using System.Windows.Input;

namespace ArwDeck.Views;

/// <summary>Editor view: independent top-level window (own taskbar button), several can be open. Keyboard and compare-hold only.</summary>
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

    void Compare_Down(object sender, MouseButtonEventArgs e) => _vm.IsComparing = true;
    void Compare_Up(object sender, MouseEventArgs e) => _vm.IsComparing = false;

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox or ComboBox) return;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);

        // Undo / redo of rotate, flip and crop work even while a slider has the focus (sliders have no history of their own).
        if (ctrl && e.Key == Key.Z) { (mods.HasFlag(ModifierKeys.Shift) ? _vm.RedoCommand : _vm.UndoCommand).Execute(null); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Y) { _vm.RedoCommand.Execute(null); e.Handled = true; return; }

        if (e.OriginalSource is Slider) return;
        switch (e.Key)
        {
            case Key.Right: _vm.NextCommand.Execute(null); e.Handled = true; break;
            case Key.Left: _vm.PreviousCommand.Execute(null); e.Handled = true; break;
            case Key.R when !ctrl: _vm.RotateRightCommand.Execute(null); break;
            case Key.L when !ctrl: _vm.RotateLeftCommand.Execute(null); break;
            case Key.H when !ctrl: _vm.FlipHorizontalCommand.Execute(null); e.Handled = true; break;
            case Key.V when !ctrl: _vm.FlipVerticalCommand.Execute(null); e.Handled = true; break;
            case Key.C when !ctrl: _vm.ToggleCropCommand.Execute(null); e.Handled = true; break;
            case Key.Enter when _vm.IsCropping: _vm.ApplyCropCommand.Execute(null); e.Handled = true; break;
            case Key.OemPlus or Key.Add: _vm.ZoomInCommand.Execute(null); e.Handled = true; break;
            case Key.OemMinus or Key.Subtract: _vm.ZoomOutCommand.Execute(null); e.Handled = true; break;
            case Key.D0 or Key.NumPad0 when !ctrl: _vm.ZoomFitCommand.Execute(null); e.Handled = true; break;
            case Key.OemBackslash or Key.Oem5: if (!e.IsRepeat) _vm.IsComparing = true; break;
            case Key.D0 when ctrl: _vm.ResetCommand.Execute(null); break;
            case Key.Escape when _vm.IsCropping: _vm.CancelCropCommand.Execute(null); e.Handled = true; break; // closes the crop box, not the window
            case Key.Escape: Close(); break;
        }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5) _vm.IsComparing = false;
        base.OnPreviewKeyUp(e);
    }
}
