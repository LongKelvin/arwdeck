using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ArwDeck.Views;

/// <summary>
/// The editing surface: tool rail (rotate, flip, crop, undo / redo), the zoomable viewport with the crop box, the crop bar and the
/// zoom pill. DataContext is an <see cref="EditorViewModel"/>. Hosted by the editor window and by the preview window's Edit panel,
/// so both always offer the same tools.
/// </summary>
public partial class EditorCanvas : UserControl
{
    public static readonly DependencyProperty ShowNavigationProperty = DependencyProperty.Register(
        nameof(ShowNavigation), typeof(bool), typeof(EditorCanvas), new(true));

    /// <summary>Previous / next buttons over the picture (the editor's filmstrip photos). The preview has its own.</summary>
    public bool ShowNavigation { get => (bool)GetValue(ShowNavigationProperty); set => SetValue(ShowNavigationProperty, value); }

    public EditorCanvas() => InitializeComponent();

    void Compare_Down(object sender, MouseButtonEventArgs e) { if (DataContext is EditorViewModel vm) vm.IsComparing = true; }
    void Compare_Up(object sender, MouseEventArgs e) { if (DataContext is EditorViewModel vm) vm.IsComparing = false; }
}

/// <summary>Keyboard shortcuts of the editing surface, shared by every window that hosts an <see cref="EditorCanvas"/>.</summary>
public static class EditorShortcuts
{
    /// <summary>Handles rotate / flip / crop / zoom / undo keys. Returns true when the key was used.</summary>
    public static bool Handle(KeyEventArgs e, EditorViewModel vm)
    {
        if (e.OriginalSource is TextBox or ComboBox) return false;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);

        // Undo / redo of rotate, flip and crop work even while a slider has the focus (sliders have no history of their own).
        if (ctrl && e.Key == Key.Z) { (mods.HasFlag(ModifierKeys.Shift) ? vm.RedoCommand : vm.UndoCommand).Execute(null); return Used(e); }
        if (ctrl && e.Key == Key.Y) { vm.RedoCommand.Execute(null); return Used(e); }
        if (e.OriginalSource is Slider) return false;

        switch (e.Key)
        {
            case Key.R when !ctrl: vm.RotateRightCommand.Execute(null); return Used(e);
            case Key.L when !ctrl: vm.RotateLeftCommand.Execute(null); return Used(e);
            case Key.H when !ctrl: vm.FlipHorizontalCommand.Execute(null); return Used(e);
            case Key.V when !ctrl: vm.FlipVerticalCommand.Execute(null); return Used(e);
            case Key.C when !ctrl: vm.ToggleCropCommand.Execute(null); return Used(e);
            case Key.Enter when vm.IsCropping: vm.ApplyCropCommand.Execute(null); return Used(e);
            case Key.Escape when vm.IsCropping: vm.CancelCropCommand.Execute(null); return Used(e); // closes the crop box first
            case Key.OemPlus or Key.Add: vm.ZoomInCommand.Execute(null); return Used(e);
            case Key.OemMinus or Key.Subtract: vm.ZoomOutCommand.Execute(null); return Used(e);
            case Key.D0 or Key.NumPad0 when !ctrl: vm.ZoomFitCommand.Execute(null); return Used(e);
            case Key.D0 when ctrl: vm.ResetCommand.Execute(null); return Used(e);
            default: return false;
        }
    }

    static bool Used(KeyEventArgs e) { e.Handled = true; return true; }
}
