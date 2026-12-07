using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ArwDeck.Theming;

namespace ArwDeck.Views;

/// <summary>
/// Gallery view. App logic lives in <see cref="MainViewModel"/>; this class does what is view-specific: tile size, data-driven
/// menus, and Explorer-style selection on the virtualized grid (click, Ctrl/Cmd-click, Shift-click, right-click, arrows).
/// </summary>
public partial class MainWindow : Window
{
    const double TileChrome = 18;   // tile margin 5+5 + padding 4+4
    const double TileText = 46;     // name + size lines under the picture

    readonly MainViewModel _vm;
    readonly HashSet<MediaItemViewModel> _selected = new();
    int _anchor = -1, _focus = -1;
    INotifyCollectionChanged? _items;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;

        vm.PropertyChanged += Vm_PropertyChanged;
        vm.Selection.SelectRequested += ApplyRequestedSelection;
        Opened += (_, _) => { vm.Start(Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()); ScheduleSnapshot(); };
        Closing += (_, _) => vm.Save();

        Gallery.AddHandler(PointerPressedEvent, Gallery_PointerPressed, RoutingStrategies.Tunnel);
        Gallery.DoubleTapped += Gallery_DoubleTapped;
        GalleryScroll.KeyDown += Gallery_KeyDown;
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Q, KeyModifiers.Control), Command = new CommunityToolkit.Mvvm.Input.RelayCommand(Close) });
        if (CardChip.Flyout is MenuFlyout cardFlyout) cardFlyout.Opening += (_, _) => { _vm.BuildCardMenu(); cardFlyout.ItemsSource = BuildMenu(_vm.CardMenu); };

        LayoutTiles();
        HookItems();
        RebuildMenus();
    }

    // ------------------------------------------------------------ view model sync

    void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.TileSize): LayoutTiles(); break;
            case nameof(MainViewModel.Items): HookItems(); break;
            case nameof(MainViewModel.RecentMenu) or nameof(MainViewModel.QuickLooks): RebuildMenus(); break;
        }
    }

    /// <summary>The slider sets the tile width; the layout stretches tiles so whole columns fill the row.</summary>
    void LayoutTiles()
    {
        if (Gallery.Layout is not UniformGridLayout layout) return;
        double w = Math.Max(120, _vm.TileSize);
        layout.MinItemWidth = w + TileChrome;
        layout.MinItemHeight = Math.Round(w * 2 / 3) + TileText + TileChrome;
    }

    /// <summary>A new item list (card opened, filter changed): the selection starts empty, like a ListBox whose source changed.</summary>
    void HookItems()
    {
        if (_items != null) _items.CollectionChanged -= Items_CollectionChanged;
        _items = _vm.Items;
        _items.CollectionChanged += Items_CollectionChanged;
        ClearSelection();
        _anchor = _focus = -1;
        Report();
    }

    void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Reset)
        {
            var present = _vm.Items.ToHashSet();
            var gone = _selected.Where(s => !present.Contains(s)).ToList();
            foreach (var g in gone) { g.IsSelected = false; _selected.Remove(g); }
            if (gone.Count > 0) Report();
        }
    }

    // ------------------------------------------------------------ menus

    void RebuildMenus()
    {
        RecentMenuItem.ItemsSource = BuildMenu(_vm.RecentMenu);
        QuickLooksMenuItem.ItemsSource = BuildMenu(_vm.QuickLooks);
        QuickLooksContextItem.ItemsSource = BuildMenu(_vm.QuickLooks);
    }

    /// <summary>MenuItems for data-driven entries (recent folders, quick looks, card picker), submenus included.</summary>
    static List<Control> BuildMenu(IEnumerable<MenuEntryViewModel> entries) => entries.Select(e => e.IsSeparator
        ? (Control)new Separator()
        : new MenuItem
        {
            Header = e.Header,
            Command = e.Command,
            CommandParameter = e.Parameter,
            IsEnabled = e.IsEnabled,
            ToggleType = e.IsCheckable ? MenuItemToggleType.CheckBox : MenuItemToggleType.None,
            IsChecked = e.IsChecked,
            InputGesture = e.InputGesture is { } g ? KeyGesture.Parse(g) : null,
            ItemsSource = e.Children is { } kids ? BuildMenu(kids) : null,
        }).ToList();

    void Quit_Click(object? sender, RoutedEventArgs e) => Close();
    void Theme_Click(object? sender, RoutedEventArgs e) => ThemeService.ToggleLightDark();

    // ------------------------------------------------------------ selection

    static MediaItemViewModel? ItemFrom(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<MediaItemViewModel>().FirstOrDefault();

    bool IsMultiKey(KeyModifiers m) => m.HasFlag(KeyModifiers.Control) || m.HasFlag(KeyModifiers.Meta);

    void Gallery_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var item = ItemFrom(e.Source);
        GalleryScroll.Focus();
        if (item == null) return;
        int index = _vm.Items.IndexOf(item);
        var props = e.GetCurrentPoint(this).Properties;
        var mods = e.KeyModifiers;

        if (props.IsRightButtonPressed)
        {
            // Right-click on an unselected tile selects just that tile (Explorer behaviour); the context menu then opens.
            if (!item.IsSelected) SelectOnly(item, index);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        if (mods.HasFlag(KeyModifiers.Shift) && _anchor >= 0) SelectRange(_anchor, index, add: IsMultiKey(mods));
        else if (IsMultiKey(mods))
        {
            Toggle(item);
            _anchor = index;
        }
        else if (e.ClickCount < 2 || !item.IsSelected) SelectOnly(item, index);
        _focus = index;
        Report();
    }

    void Gallery_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ItemFrom(e.Source) is { } item) _vm.OpenCommand.Execute(item);
    }

    void SelectOnly(MediaItemViewModel item, int index)
    {
        ClearSelection();
        item.IsSelected = true;
        _selected.Add(item);
        _anchor = _focus = index;
        Report();
    }

    void Toggle(MediaItemViewModel item)
    {
        item.IsSelected = !item.IsSelected;
        if (item.IsSelected) _selected.Add(item); else _selected.Remove(item);
    }

    void SelectRange(int from, int to, bool add)
    {
        if (!add) ClearSelection();
        for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
        {
            var it = _vm.Items[i];
            it.IsSelected = true;
            _selected.Add(it);
        }
    }

    void ClearSelection()
    {
        foreach (var s in _selected) s.IsSelected = false;
        _selected.Clear();
    }

    /// <summary>Pushes the selection to the view model, in gallery order.</summary>
    void Report() => _vm.Selection.Update(_vm.Items.Where(i => i.IsSelected));

    /// <summary>The view model asks for a selection (Select all, Select photos, …). Null = everything.</summary>
    void ApplyRequestedSelection(IReadOnlyCollection<object>? items)
    {
        ClearSelection();
        var wanted = items?.OfType<MediaItemViewModel>() ?? _vm.Items;
        foreach (var it in wanted) { it.IsSelected = true; _selected.Add(it); }
        Report();
    }

    // ------------------------------------------------------------ keyboard

    int Columns()
    {
        if (Gallery.Layout is not UniformGridLayout layout || Gallery.Bounds.Width <= 0) return 1;
        return Math.Max(1, (int)(Gallery.Bounds.Width / layout.MinItemWidth));
    }

    void Gallery_KeyDown(object? sender, KeyEventArgs e)
    {
        var items = _vm.Items;
        if (items.Count == 0) return;
        bool multi = IsMultiKey(e.KeyModifiers), shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        int step = e.Key switch
        {
            Key.Left => -1, Key.Right => 1, Key.Up => -Columns(), Key.Down => Columns(),
            Key.Home => int.MinValue, Key.End => int.MaxValue, _ => 0,
        };
        if (step != 0)
        {
            int from = Math.Max(0, _focus);
            int to = step switch { int.MinValue => 0, int.MaxValue => items.Count - 1, _ => Math.Clamp(from + step, 0, items.Count - 1) };
            if (shift && _anchor >= 0) { SelectRange(_anchor, to, add: false); _focus = to; Report(); }
            else SelectOnly(items[to], to);
            Gallery.GetOrCreateElement(to).BringIntoView();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None && !multi) return;
        System.Windows.Input.ICommand? cmd = (e.Key, multi) switch
        {
            (Key.Delete, false) or (Key.Back, true) => _vm.DeleteSelectedCommand,   // Cmd+Backspace: the macOS delete
            (Key.Enter, false) => _vm.OpenSelectedCommand,
            (Key.E, false) => _vm.EditCommand,
            (Key.B, false) => _vm.BatchCommand,
            _ => null,
        };
        if (cmd?.CanExecute(null) == true) { cmd.Execute(null); e.Handled = true; }
    }
}

public partial class MainWindow
{
    /// <summary>
    /// Diagnostics: ARWDECK_SNAPSHOT=path.png renders the window to that file a few seconds after start (what Avalonia draws,
    /// independent of any screen capture tool).
    /// </summary>
    internal void ScheduleSnapshot()
    {
        if (Environment.GetEnvironmentVariable("ARWDECK_SNAPSHOT") is not { Length: > 0 } path) return;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            var scale = RenderScaling;
            var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)(Bounds.Width * scale), (int)(Bounds.Height * scale)), new Vector(96 * scale, 96 * scale));
            rtb.Render(this);
#pragma warning disable CS0618 // the encoder-options overload is new in Avalonia 12; PNG defaults are what we want
            using var file = File.Create(path);
            rtb.Save(file);
#pragma warning restore CS0618
        }, TimeSpan.FromSeconds(5));
    }
}
