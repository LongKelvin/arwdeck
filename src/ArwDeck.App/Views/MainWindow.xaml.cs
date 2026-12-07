using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArwDeck.Theming;

namespace ArwDeck.Views;

/// <summary>
/// Gallery view. Everything app-related is in <see cref="MainViewModel"/>; what is left here is layout
/// (tile size from the window width), opening menus, and Explorer-style right-click selection.
/// </summary>
public partial class MainWindow : ChromeWindow
{
    readonly MainViewModel _vm;

    // Tile size: the slider sets a target, the window width decides the exact size. Bound from the item template.
    public static readonly DependencyProperty TileWidthProperty = DependencyProperty.Register(nameof(TileWidth), typeof(double), typeof(MainWindow), new(184.0));
    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(MainWindow), new(124.0));
    public double TileWidth { get => (double)GetValue(TileWidthProperty); set => SetValue(TileWidthProperty, value); }
    public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        TitleSlots.Children.Clear();
        Bar.LeftContent = LeftSlot;
        InputBindings.Add(new KeyBinding(new CommunityToolkit.Mvvm.Input.RelayCommand(Close), Key.Q, ModifierKeys.Control));
        Bar.CenterContent = FilterHost;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.Items)) RefreshGallery(); };
        Loaded += (_, _) => vm.Start(Environment.GetCommandLineArgs().Skip(1).FirstOrDefault());
        Closing += (_, _) => vm.Save();
    }

    /// <summary>
    /// A new item list (topic, day or kind filter): start at the top and lay the panel out again now. Otherwise the
    /// virtualizing panel keeps the old scroll offset, which can be past the end of a shorter list, and draws nothing
    /// until the user scrolls or resizes the window.
    /// </summary>
    void RefreshGallery()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (Gallery.Items.Count > 0) Gallery.ScrollIntoView(Gallery.Items[0]);
            if (FindScrollViewer(Gallery) is { } sv) sv.ScrollToTop();
            // The panel is the one that must re-measure: invalidating the ListBox alone does not reach it.
            if (FindPanel(Gallery) is { } panel) { panel.InvalidateMeasure(); panel.InvalidateArrange(); }
            Gallery.InvalidateMeasure();
            Gallery.UpdateLayout();
            // Without keyboard focus in the gallery the old tiles stay on screen until the user clicks into it. A filter chip
            // or the day list had the focus: hand it to the gallery, which is where Del / Enter / arrows act next anyway.
            if (Gallery.IsVisible && Gallery.IsEnabled && Gallery.Items.Count > 0 && !Gallery.IsKeyboardFocusWithin) Gallery.Focus();
        }, System.Windows.Threading.DispatcherPriority.Render);
    }

    static Panel? FindPanel(DependencyObject root)
    {
        for (int i = 0, n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i < n; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is Panel { IsItemsHost: true } p) return p;
            if (FindPanel(child) is { } found) return found;
        }
        return null;
    }

    static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0, n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i < n; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            if (FindScrollViewer(child) is { } found) return found;
        }
        return null;
    }

    void Zoom_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => LayoutTiles();
    void Gallery_SizeChanged(object sender, SizeChangedEventArgs e) { if (e.WidthChanged) LayoutTiles(); }

    /// <summary>
    /// The slider sets a target size; tiles are then sized so whole columns fill the width exactly
    /// (no ragged gap on the right, no stretched gutters), like a contact sheet.
    /// </summary>
    void LayoutTiles()
    {
        if (Gallery == null || ZoomSlider == null) return; // slider fires while the XAML is still loading
        const double chrome = 18;          // container margin 5+5 + padding 4+4
        const double scrollbarAndPad = 46; // gallery padding 16+16 + vertical scrollbar
        double target = ZoomSlider.Value;
        double avail = Gallery.ActualWidth - scrollbarAndPad;
        if (avail <= 0) { TileWidth = target; TileHeight = Math.Round(target * 2 / 3); return; }
        int cols = Math.Max(1, (int)Math.Round(avail / (target + chrome)));
        double w = Math.Floor(avail / cols - chrome);
        TileWidth = w;
        TileHeight = Math.Round(w * 2 / 3);
    }

    void CardChip_Click(object sender, RoutedEventArgs e)
    {
        _vm.BuildCardMenu();
        Open(CardMenu, CardChip);
    }

    void More_Click(object sender, RoutedEventArgs e) => Open(MoreBtn.ContextMenu, MoreBtn);

    // Menu bar items that are window concerns, not app logic
    void Quit_Click(object sender, RoutedEventArgs e) => Close();
    void Theme_Click(object sender, RoutedEventArgs e) => ThemeService.ToggleLightDark();

    static void Open(ContextMenu menu, UIElement target)
    {
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Right-click on an unselected tile selects just that tile (Explorer behaviour).</summary>
    void Gallery_PreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Gallery, (DependencyObject)e.OriginalSource) is not ListBoxItem container) return;
        if (!container.IsSelected)
        {
            Gallery.UnselectAll();
            container.IsSelected = true;
        }
        container.Focus();
    }

    /// <summary>Single-letter shortcuts (KeyBinding can't take a letter without a modifier).</summary>
    void Gallery_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        var cmd = e.Key switch { Key.E => _vm.EditCommand, Key.B => _vm.BatchCommand, _ => null };
        if (cmd?.CanExecute(null) == true) { cmd.Execute(null); e.Handled = true; }
    }
}
