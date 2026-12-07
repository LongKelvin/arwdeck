using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

/// <summary>Preview of photos and clips. Clips open in the system video player (no built-in player on Linux / macOS).</summary>
public partial class PreviewWindow : Window
{
    readonly PreviewViewModel _vm;

    public PreviewWindow() : this(null!) { }   // XAML designer only

    public PreviewWindow(PreviewViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        vm.CloseRequested += Close;
        Opened += async (_, _) => await vm.ShowCurrentAsync();
        Closed += (_, _) => vm.Dispose();
        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, Window_KeyUp, RoutingStrategies.Tunnel);
        // Letter shortcuts (E, I, R, L, H, V, C) also arrive as text input: keep it from type-ahead in the look list / combo boxes.
        AddHandler(TextInputEvent, (_, e) => { if (e.Source is not TextBox) e.Handled = true; }, RoutingStrategies.Tunnel);
    }

    void PlayOverlay_PointerPressed(object? sender, PointerPressedEventArgs e) => _vm.PlayExternalCommand.Execute(null);

    void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm.IsEdit && _vm.Editor != null && EditorShortcuts.Handle(e, _vm.Editor)) return;
        bool typing = e.Source is TextBox or ComboBox;
        if (!typing && e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.E: if (_vm.ToggleEditCommand.CanExecute(null)) _vm.ToggleEditCommand.Execute(null); e.Handled = true; break;
                case Key.I: _vm.ToggleInfoCommand.Execute(null); e.Handled = true; break;
                case Key.OemBackslash or Key.Oem5 when _vm.IsEdit && _vm.Editor != null: _vm.Editor.IsComparing = true; e.Handled = true; break;
            }
        }
        if (e.Key == Key.Escape)
        {
            if (_vm.IsPanelOpen) _vm.ClosePanelCommand.Execute(null); else Close();
            e.Handled = true;
        }
    }

    void Window_KeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5 && _vm.Editor != null) _vm.Editor.IsComparing = false;
    }
}
