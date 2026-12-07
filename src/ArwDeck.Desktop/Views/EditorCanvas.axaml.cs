using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

/// <summary>
/// The editing surface: tool rail, the zoomable viewport with the crop box, the crop bar and the zoom pill. DataContext is an
/// <see cref="EditorViewModel"/>. Hosted by the editor window and by the preview window's Edit panel.
/// </summary>
public partial class EditorCanvas : UserControl
{
    public static readonly StyledProperty<bool> ShowNavigationProperty = AvaloniaProperty.Register<EditorCanvas, bool>(nameof(ShowNavigation), true);

    /// <summary>Previous / next buttons over the picture (the editor's filmstrip). The preview has its own.</summary>
    public bool ShowNavigation { get => GetValue(ShowNavigationProperty); set => SetValue(ShowNavigationProperty, value); }

    public EditorCanvas()
    {
        InitializeComponent();
        CompareButton.AddHandler(PointerPressedEvent, (_, _) => SetComparing(true), RoutingStrategies.Tunnel);
        CompareButton.AddHandler(PointerReleasedEvent, (_, _) => SetComparing(false), RoutingStrategies.Tunnel);
        CompareButton.PointerExited += (_, _) => SetComparing(false);
    }

    void SetComparing(bool on) { if (DataContext is EditorViewModel vm) vm.IsComparing = on; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowNavigationProperty) NavButtons.IsVisible = ShowNavigation;
    }
}

/// <summary>Keyboard shortcuts of the editing surface, shared by every window that hosts an <see cref="EditorCanvas"/>.</summary>
public static class EditorShortcuts
{
    /// <summary>Handles rotate / flip / crop / zoom / undo keys. Returns true when the key was used.</summary>
    public static bool Handle(KeyEventArgs e, EditorViewModel vm)
    {
        if (e.Source is TextBox or ComboBox) return false;
        var mods = e.KeyModifiers;
        bool ctrl = mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Meta);

        if (ctrl && e.Key == Key.Z) { (mods.HasFlag(KeyModifiers.Shift) ? vm.RedoCommand : vm.UndoCommand).Execute(null); return Used(e); }
        if (ctrl && e.Key == Key.Y) { vm.RedoCommand.Execute(null); return Used(e); }
        if (e.Source is Slider) return false;

        switch (e.Key)
        {
            case Key.R when !ctrl: vm.RotateRightCommand.Execute(null); return Used(e);
            case Key.L when !ctrl: vm.RotateLeftCommand.Execute(null); return Used(e);
            case Key.H when !ctrl: vm.FlipHorizontalCommand.Execute(null); return Used(e);
            case Key.V when !ctrl: vm.FlipVerticalCommand.Execute(null); return Used(e);
            case Key.C when !ctrl: vm.ToggleCropCommand.Execute(null); return Used(e);
            case Key.Enter when vm.IsCropping: vm.ApplyCropCommand.Execute(null); return Used(e);
            case Key.Escape when vm.IsCropping: vm.CancelCropCommand.Execute(null); return Used(e);
            case Key.OemPlus or Key.Add: vm.ZoomInCommand.Execute(null); return Used(e);
            case Key.OemMinus or Key.Subtract: vm.ZoomOutCommand.Execute(null); return Used(e);
            case Key.D0 or Key.NumPad0 when !ctrl: vm.ZoomFitCommand.Execute(null); return Used(e);
            case Key.D0 when ctrl: vm.ResetCommand.Execute(null); return Used(e);
            default: return false;
        }
    }

    static bool Used(KeyEventArgs e) { e.Handled = true; return true; }
}
