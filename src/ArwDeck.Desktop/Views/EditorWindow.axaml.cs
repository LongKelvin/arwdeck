using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArwDeck.Views;

/// <summary>Editor: an independent top-level window, several can be open. The editing surface is <see cref="EditorCanvas"/>.</summary>
public partial class EditorWindow : Window
{
    readonly EditorViewModel _vm;

    public EditorWindow() : this(null!) { }   // XAML designer only

    public EditorWindow(EditorViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        Closed += (_, _) => vm.Dispose();
        Strip.SelectionChanged += (_, _) => { if (Strip.SelectedItem != null) Strip.ScrollIntoView(Strip.SelectedItem); };
        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, Window_KeyUp, RoutingStrategies.Tunnel);
        // Letter shortcuts (E, I, R, L, H, V, C) also arrive as text input: keep it from type-ahead in the look list / combo boxes.
        AddHandler(TextInputEvent, (_, e) => { if (e.Source is not TextBox) e.Handled = true; }, RoutingStrategies.Tunnel);
    }

    void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (EditorShortcuts.Handle(e, _vm)) return;
        if (e.Source is TextBox or ComboBox or Slider) return;
        switch (e.Key)
        {
            case Key.Right: _vm.NextCommand.Execute(null); e.Handled = true; break;
            case Key.Left: _vm.PreviousCommand.Execute(null); e.Handled = true; break;
            case Key.OemBackslash or Key.Oem5: _vm.IsComparing = true; break;
            case Key.Escape: Close(); break;
        }
    }

    void Window_KeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5) _vm.IsComparing = false;
    }
}
