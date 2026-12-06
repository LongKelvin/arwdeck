using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SonyMediaManager.Core;
using SonyMediaManager.Theming;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace SonyMediaManager;

public partial class MainWindow : ChromeWindow
{
    static readonly string BackupRoot = AppPaths.Combine("metadata-backups");

    ObservableCollection<MediaItemViewModel> _view = new();
    List<MediaItemViewModel> _all = new();
    SonyCard? _card;
    string? _root;                 // card / folder being shown
    bool _fixedFolder;             // opened from the command line or "Open folder…": no drive polling
    List<DriveInfo> _drives = new();
    string _knownDrives = "";
    DateTime? _day;                // shooting-day filter
    bool _busy;
    readonly DispatcherTimer _driveTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    public sealed record DayEntry(DateTime Date, int Count)
    {
        public string Day => Date.Day.ToString();
        public string Weekday => Date.ToString("dddd");
        public string Month => Date.ToString("MMMM yyyy");
        public string Long => Date.ToString("D");
    }

    // Tile size (zoom slider). Bound from the item template.
    public static readonly DependencyProperty TileWidthProperty = DependencyProperty.Register(nameof(TileWidth), typeof(double), typeof(MainWindow), new(184.0));
    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(MainWindow), new(124.0));
    public double TileWidth { get => (double)GetValue(TileWidthProperty); set => SetValue(TileWidthProperty, value); }
    public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }

    public MainWindow()
    {
        InitializeComponent();
        TitleSlots.Children.Clear();
        Bar.LeftContent = CardChip;
        Bar.CenterContent = FilterHost;
        Gallery.ItemsSource = _view;
        ZoomSlider.Value = App.Get<ISettingsStore>().Current.TileSize;
        _driveTimer.Tick += (_, _) => { if (!_busy && !_fixedFolder) RefreshDrives(); };
        Loaded += (_, _) =>
        {
            // Optional: SonyMediaManager.exe "X:\" opens a specific card/folder (e.g. a card reader shown as a fixed disk).
            var arg = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault();
            if (arg != null && Directory.Exists(arg)) { _fixedFolder = true; LoadCard(Path.GetFullPath(arg)); }
            else RefreshDrives();
            _driveTimer.Start();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F5) Refresh_Click(this, e); };
        _ = App.Get<ILutLibrary>().GetAsync().ContinueWith(_ => Dispatcher.BeginInvoke(BuildQuickLookMenu));
        App.Get<ILutLibrary>().Changed += () => Dispatcher.BeginInvoke(BuildQuickLookMenu);
        Closing += (_, _) => App.Get<ISettingsStore>().Save();
        UpdateButtons();
    }

    void Zoom_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        App.Get<ISettingsStore>().Current.TileSize = Math.Round(e.NewValue);
        LayoutTiles();
    }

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

    // ------------------------------------------------------------ cards / drives

    void RefreshDrives(bool force = false)
    {
        _drives = SonyCard.FindCards();
        var sig = string.Join("|", _drives.Select(d => d.Name + d.VolumeLabel));
        if (!force && sig == _knownDrives) return;
        _knownDrives = sig;
        var keep = _drives.FirstOrDefault(d => d.RootDirectory.FullName == _root);
        LoadCard((keep ?? _drives.FirstOrDefault())?.RootDirectory.FullName);
    }

    void CardChip_Click(object sender, RoutedEventArgs e)
    {
        CardMenu.Items.Clear();
        foreach (var d in _drives)
        {
            string label;
            try { label = $"{d.Name.TrimEnd('\\')}  {d.VolumeLabel}  ·  {ByteSize.Format(d.AvailableFreeSpace)} free"; }
            catch { label = d.Name; }
            var mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = d.RootDirectory.FullName == _root };
            var root = d.RootDirectory.FullName;
            mi.Click += (_, _) => { _fixedFolder = false; LoadCard(root); };
            CardMenu.Items.Add(mi);
        }
        if (_drives.Count == 0) CardMenu.Items.Add(new MenuItem { Header = "No camera or card reader found", IsEnabled = false });
        CardMenu.Items.Add(new Separator());
        var open = new MenuItem { Header = "Open a folder…" };
        open.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Open a card copy or any folder" };
            if (dlg.ShowDialog(this) != true) return;
            _fixedFolder = true;
            LoadCard(dlg.FolderName);
        };
        CardMenu.Items.Add(open);
        var refresh = new MenuItem { Header = "Refresh", InputGestureText = "F5" };
        refresh.Click += Refresh_Click;
        CardMenu.Items.Add(refresh);
        CardMenu.PlacementTarget = CardChip;
        CardMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        CardMenu.IsOpen = true;
    }

    void About_Click(object sender, RoutedEventArgs e) => App.Get<IWindowService>().ShowSettings(about: true);

    void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_fixedFolder) LoadCard(_root);
        else { _knownDrives = ""; RefreshDrives(force: true); }
    }

    void UpdateCardInfo()
    {
        if (_root == null)
        {
            CardText.Text = "No card"; CardDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "MutedBrush");
            CardUsageText.Text = "–"; CardUsageBar.Width = 0;
            return;
        }
        CardDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "OkBrush");
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(_root)!);
            var mode = d.DriveType == DriveType.Removable ? "Mass Storage" : "Folder";
            CardText.Text = _fixedFolder && _root.Length > 3 ? _root : $"{d.Name.TrimEnd('\\')}  ·  {mode}  ·  {ByteSize.Format(d.AvailableFreeSpace)} free";
            long used = d.TotalSize - d.AvailableFreeSpace;
            CardUsageText.Text = $"{ByteSize.Format(used)} / {ByteSize.Format(d.TotalSize)}";
            CardUsageBar.Width = 182.0 * used / Math.Max(1, d.TotalSize);
        }
        catch { CardText.Text = _root; }
    }

    async void LoadCard(string? root)
    {
        ThumbnailService.Reset();
        MediaItemViewModel.ReleaseAll();
        _root = root;
        _card = root == null ? null : new SonyCard(root);
        _all = new();
        _day = null;
        SetView(Enumerable.Empty<MediaItemViewModel>());
        DayList.ItemsSource = null;
        DayAll.IsChecked = true;
        UpdateCardInfo();
        EmptyState.Visibility = _card == null ? Visibility.Visible : Visibility.Collapsed;
        Gallery.Visibility = _card == null ? Visibility.Collapsed : Visibility.Visible;
        if (_card == null) { SelTitle.Text = "No card"; SelSub.Text = ""; StatusText.Text = "Waiting for the camera (Mass Storage) or a card reader…"; UpdateButtons(); return; }

        SelTitle.Text = "Reading card…";
        var card = _card;
        List<MediaItem> items;
        try { items = await Task.Run(card.Scan); }
        catch (Exception ex) { StatusText.Text = "Scan failed: " + ex.Message; return; }
        if (card != _card) return;

        _all = items.Select(i => new MediaItemViewModel(i)).ToList();
        RebuildDays();
        ApplyFilter();
    }

    void RebuildDays()
    {
        AllCount.Text = _all.Count.ToString();
        var days = new ListCollectionView(_all.GroupBy(v => v.Item.Taken.Date).OrderByDescending(g => g.Key)
            .Select(g => new DayEntry(g.Key, g.Count())).ToList());
        days.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DayEntry.Month)));
        DayList.ItemsSource = days;
    }

    void Day_Changed(object sender, RoutedEventArgs e)
    {
        _day = (sender as FrameworkElement)?.Tag as DateTime?;
        if (IsLoaded) ApplyFilter();
    }

    void Filter_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) ApplyFilter(); }

    void ApplyFilter()
    {
        IEnumerable<MediaItemViewModel> q = _all;
        if (FilterPhotos.IsChecked == true) q = q.Where(v => v.Item.Kind == MediaKind.Photo);
        else if (FilterVideos.IsChecked == true) q = q.Where(v => v.Item.Kind != MediaKind.Photo);
        if (_day is { } day) q = q.Where(v => v.Item.Taken.Date == day);
        SetView(q);
        UpdateStatus();
        UpdateButtons();
    }

    /// <summary>Swaps the whole collection at once (one reset instead of hundreds of Add notifications).</summary>
    void SetView(IEnumerable<MediaItemViewModel> items)
    {
        _view = new ObservableCollection<MediaItemViewModel>(items);
        Gallery.ItemsSource = _view;
    }

    // ------------------------------------------------------------ selection / status

    List<MediaItemViewModel> Selected => Gallery.SelectedItems.Cast<MediaItemViewModel>().ToList();
    List<MediaItemViewModel> SelectedPhotos => Selected.Where(v => v.Item.Kind == MediaKind.Photo).ToList();

    bool _bulkSelect;
    void Gallery_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_bulkSelect) { UpdateStatus(); UpdateButtons(); } }
    void SelectAll_Click(object sender, RoutedEventArgs e) => Gallery.SelectAll();
    void SelectNone_Click(object sender, RoutedEventArgs e) => Gallery.UnselectAll();
    void SelectWhere(Func<MediaItemViewModel, bool> pred)
    {
        // Each SelectedItems.Add raises SelectionChanged; refresh the status once at the end, not per item.
        _bulkSelect = true;
        try
        {
            Gallery.UnselectAll();
            foreach (var v in _view.Where(pred)) Gallery.SelectedItems.Add(v);
        }
        finally { _bulkSelect = false; }
        UpdateStatus(); UpdateButtons();
    }
    void SelectPhotos_Click(object sender, RoutedEventArgs e) => SelectWhere(v => v.Item.Kind == MediaKind.Photo);
    void SelectVideos_Click(object sender, RoutedEventArgs e) => SelectWhere(v => v.Item.Kind != MediaKind.Photo);
    void SelectDay_Click(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is not MediaItemViewModel) return;
        var days = Selected.Select(s => s.Item.Taken.Date).ToHashSet();
        SelectWhere(v => days.Contains(v.Item.Taken.Date));
    }

    void More_Click(object sender, RoutedEventArgs e)
    {
        MiDeleteAll.IsEnabled = _card != null && !_busy && _all.Count > 0;
        MoreBtn.ContextMenu.PlacementTarget = MoreBtn;
        MoreBtn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MoreBtn.ContextMenu.IsOpen = true;
    }

    void UpdateStatus()
    {
        if (_card == null) return;
        int photos = _all.Count(v => v.Item.Kind == MediaKind.Photo), videos = _all.Count - photos;
        var sel = Gallery.SelectedItems;
        long bytes = 0; int raw = 0, vids = 0;
        foreach (MediaItemViewModel s in sel) { bytes += s.Item.TotalBytes; if (s.Item.HasRaw) raw++; if (s.Item.Kind != MediaKind.Photo) vids++; }
        if (sel.Count > 0)
        {
            SelTitle.Text = $"{sel.Count} selected";
            SelSub.Text = $"{ByteSize.Format(bytes)}" + (raw > 0 ? $" · {raw} with RAW" : "") + (vids > 0 ? $" · {vids} video(s)" : "");
        }
        else
        {
            SelTitle.Text = _day is { } d ? d.ToString("MMMM d, yyyy") : "All days";
            SelSub.Text = $"{_view.Count} items";
        }
        StatusText.Text = $"{photos} photos · {videos} videos    ·    Right-click for actions · E edit · B batch look · Del delete";
    }

    void UpdateButtons()
    {
        bool hasCard = _card != null && !_busy;
        int sel = Gallery.SelectedItems.Count;
        bool anyPhoto = false;
        foreach (MediaItemViewModel s in Gallery.SelectedItems) if (s.Item.Kind == MediaKind.Photo) { anyPhoto = true; break; }
        DeleteBtn.IsEnabled = hasCard && sel > 0;
        CopyBtn.IsEnabled = hasCard && sel > 0;
        EjectBtn.IsEnabled = hasCard && !_fixedFolder;
        EditBtn.IsEnabled = hasCard && anyPhoto;
        BatchBtn.IsEnabled = hasCard && anyPhoto;
    }

    void ShowBanner(string text) { BannerText.Text = text; Banner.Visibility = Visibility.Visible; }
    void CloseBanner_Click(object sender, RoutedEventArgs e) => Banner.Visibility = Visibility.Collapsed;
    // ------------------------------------------------------------ mouse / keys / context menu

    void Gallery_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is MediaItemViewModel vm) OpenPreview(vm);
    }

    /// <summary>Right-click on an unselected tile selects just that tile (Explorer behaviour).</summary>
    void Gallery_PreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        var container = ItemsControl.ContainerFromElement(Gallery, (DependencyObject)e.OriginalSource) as ListBoxItem;
        if (container == null) return;
        if (!container.IsSelected)
        {
            Gallery.UnselectAll();
            container.IsSelected = true;
        }
        container.Focus();
    }

    void Gallery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && DeleteBtn.IsEnabled) DeleteSelected_Click(sender, e);
        else if (e.Key == Key.Enter && Gallery.SelectedItem is MediaItemViewModel vm) OpenPreview(vm);
        else if (e.Key == Key.E && EditBtn.IsEnabled) Edit_Click(sender, e);
        else if (e.Key == Key.B && BatchBtn.IsEnabled) Batch_Click(sender, e);
    }

    void GalleryMenu_Opened(object sender, RoutedEventArgs e)
    {
        bool any = Gallery.SelectedItems.Count > 0, photos = SelectedPhotos.Count > 0, one = Gallery.SelectedItems.Count == 1;
        MiOpen.IsEnabled = any;
        MiEdit.IsEnabled = MiBatch.IsEnabled = MiQuick.IsEnabled = photos && !_busy;
        MiCopy.IsEnabled = MiReveal.IsEnabled = MiCopyPath.IsEnabled = any;
        MiDelete.IsEnabled = any && !_busy;
        MiSelectDay.IsEnabled = any;
        int n = SelectedPhotos.Count;
        MiEdit.Header = n > 1 ? $"Edit {n} photos…" : "Edit…";
        MiBatch.Header = n > 1 ? $"Batch look / LUT on {n} photos…" : "Batch look / LUT…";
        MiQuick.Header = n > 1 ? $"Quick export {n} photos with look" : "Quick export with look";
        MiDelete.Header = any ? $"Delete {Gallery.SelectedItems.Count} item(s)…" : "Delete…";
    }

    async void BuildQuickLookMenu()
    {
        var luts = await App.Get<ILutLibrary>().GetAsync();
        MiQuick.Items.Clear();
        foreach (var lut in luts)
        {
            var mi = new MenuItem { Header = lut.Name };
            mi.Click += async (_, _) => await QuickExportAsync(lut);
            MiQuick.Items.Add(mi);
        }
    }

    /// <summary>One look on every selected photo, straight to export (no editor).</summary>
    async Task QuickExportAsync(CubeLut lut)
    {
        var photos = SelectedPhotos;
        if (photos.Count == 0) return;
        var o = await App.Get<IDialogService>().AskExportOptionsAsync($"Export {photos.Count} photo(s) with {lut.Name}",
            "Source: camera JPG (the looks were designed on it). For RAW, use Batch look and choose the RAW source.");
        if (o == null) return;
        var jobs = photos.Select(p => new ExportJob(p.Item, new EditSettings { LutPath = lut.Path }, lut)).ToList();
        await BatchRunner.RunAsync(this, jobs, o);
    }

    void MiOpen_Click(object sender, RoutedEventArgs e) { if (Gallery.SelectedItem is MediaItemViewModel vm) OpenPreview(vm); }

    void MiReveal_Click(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is MediaItemViewModel vm) Process.Start("explorer.exe", $"/select,\"{vm.Item.PrimaryFile}\"");
    }

    void MiCopyPath_Click(object sender, RoutedEventArgs e) =>
        Clipboard.SetText(string.Join(Environment.NewLine, Selected.SelectMany(s => s.Item.Files.Where(f => !f.Contains(@"\THMBNL\") && !f.EndsWith("M01.XML", StringComparison.OrdinalIgnoreCase)))));

    void OpenPreview(MediaItemViewModel vm)
    {
        if (App.Get<IWindowService>().ShowPreview(_view.ToList(), _view.IndexOf(vm)) is { } toDelete)
        {
            Gallery.UnselectAll();
            Gallery.SelectedItems.Add(toDelete);
            DeleteSelected_Click(this, new RoutedEventArgs());
        }
    }

    // ------------------------------------------------------------ edit / batch (independent windows)

    void Edit_Click(object sender, RoutedEventArgs e)
    {
        var photos = SelectedPhotos;
        if (photos.Count == 0) { App.Toasts.ShowInfo("Select one or more photos first.", "Edit"); return; }
        new EditorWindow(photos, Gallery.SelectedItem as MediaItemViewModel).Show();
    }

    void Batch_Click(object sender, RoutedEventArgs e)
    {
        var photos = SelectedPhotos;
        if (photos.Count == 0) { App.Toasts.ShowInfo("Select the photos to apply a look to first.", "Batch look"); return; }
        new EditorWindow(photos, Gallery.SelectedItem as MediaItemViewModel, batch: true).Show();
    }
    // ------------------------------------------------------------ delete

    static Task<MessageBoxResult> AskDanger(Window owner, string title, string message, string action) =>
        App.Dialogs.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = owner,
            Title = title,
            Message = message,
            Icon = MessageBoxIcon.Warning,
            CustomButtons =
            [
                new() { Text = action, Result = MessageBoxResult.Yes, Style = ButtonStyle.Danger },
                new() { Text = "Cancel", Result = MessageBoxResult.Cancel, IsCancel = true, IsDefault = true },
            ],
        });

    async void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        var sel = Selected;
        if (_card == null || sel.Count == 0) return;
        var avchd = sel.Count(s => !s.Item.CanDelete);
        var targets = sel.Where(s => s.Item.CanDelete).ToList();
        if (targets.Count == 0)
        {
            await App.Dialogs.InfoAsync("AVCHD clips can only be deleted in the camera (their playlist database is binary).", "Delete");
            return;
        }
        var files = targets.Sum(t => t.Item.Files.Count);
        var msg = $"{targets.Count} item(s), {files} file(s), {ByteSize.Format(targets.Sum(t => t.Item.TotalBytes))}.\n" +
                  (_card.IsCameraCard ? "This can't be undone. Memory cards have no Recycle Bin."
                                      : "The files go to the Recycle Bin (deleted permanently if this drive has none).") +
                  (avchd > 0 ? $"\n\n{avchd} AVCHD clip(s) will be skipped. Delete those in the camera." : "");
        if (await AskDanger(this, $"Permanently delete {targets.Count} item(s)?", msg, "Delete") != MessageBoxResult.Yes) return;
        await RunDelete(targets);
    }

    async void DeleteAll_Click(object sender, RoutedEventArgs e)
    {
        if (_card == null) return;
        var targets = _all.Where(v => v.Item.CanDelete).ToList();
        var msg = $"{targets.Count} photos and videos, {ByteSize.Format(targets.Sum(t => t.Item.TotalBytes))}, " +
                  (_card.IsCameraCard
                      ? $"on {_card.Root}.\nThe camera's photo and movie databases are reset too, so playback will be clean.\n\nThis can't be undone."
                      : $"in {_card.Root}.\nOnly the photos and videos shown here are removed (to the Recycle Bin where available).");
        if (await AskDanger(this, _card.IsCameraCard ? "Delete everything on the card?" : "Delete every photo and video in this folder?", msg, "Delete all") != MessageBoxResult.Yes) return;
        var check = await App.Dialogs.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = this,
            Title = "Last check",
            Message = $"Type DELETE to remove all {targets.Count} items.",
            Icon = MessageBoxIcon.Error,
            Buttons = MessageBoxButtons.OKCancel,
            InputPlaceholder = "DELETE",
            InputIsRequired = true,
            InputValidator = t => t?.Trim() == "DELETE" ? null : "Type DELETE in capital letters.",
        });
        if (check != MessageBoxResult.OK) return;
        await RunDelete(targets);
    }

    async Task RunDelete(List<MediaItemViewModel> targets)
    {
        var card = _card!;
        SetBusy(true);
        var dlg = await App.Dialogs.ShowProgressAsync(new ProgressOptions
        {
            Owner = this, Title = "Deleting", Message = $"0 of {targets.Count}", IsCancellable = false,
        });
        var progress = new Progress<(int done, int total)>(p => dlg.Report(p.done * 100.0 / p.total, $"{p.done} of {p.total}"));
        DeleteResult r;
        try { r = await Task.Run(() => card.Delete(targets.Select(t => t.Item).ToList(), BackupRoot, progress)); }
        catch (Exception ex)
        {
            await dlg.CloseAsync();
            SetBusy(false);
            await App.Dialogs.ErrorAsync("Delete failed.", ex);
            return;
        }
        await dlg.CloseAsync();
        SetBusy(false);

        var gone = targets.Where(t => t.Item.Files.All(f => !File.Exists(f))).ToHashSet();
        _all.RemoveAll(gone.Contains);
        foreach (var v in gone) _view.Remove(v);
        UpdateStatus(); UpdateButtons();

        App.Toasts.ShowSuccess($"Deleted {r.ItemsDeleted} item(s), {r.FilesDeleted} file(s)." +
                               (r.MediaProUpdated ? " Movie index updated." : "") +
                               (r.PhotoDatabaseReset ? " Photo database reset." : ""), "Deleted");
        if (r.StillsDeleted && !r.PhotoDatabaseReset)
            ShowBanner("Photos were deleted while others remain. On the camera, run MENU → Setup (toolbox) → Recover Image DB once. " +
                       "It takes a few seconds, deletes nothing, and stops playback from showing the removed photos.");
        if (r.Errors.Count > 0)
            await App.Dialogs.WarningAsync($"{r.Errors.Count} file(s) couldn't be deleted:\n" + string.Join("\n", r.Errors.Take(8)), "Delete");
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        Gallery.IsEnabled = !busy;
        CardChip.IsEnabled = !busy;
        UpdateButtons();
    }

    // ------------------------------------------------------------ copy / eject

    async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var sel = Selected;
        if (sel.Count == 0) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = $"Copy {sel.Count} item(s) to…" };
        if (dlg.ShowDialog(this) != true) return;
        var dest = dlg.FolderName;
        var files = sel.SelectMany(s => s.Item.Files)
            .Where(f => !f.EndsWith("M01.XML", StringComparison.OrdinalIgnoreCase) && !f.Contains(@"\THMBNL\") && !f.Contains(@"\SUB\"))
            .ToList();

        SetBusy(true);
        var pd = await App.Dialogs.ShowProgressAsync(new ProgressOptions
        {
            Owner = this, Title = "Copying to PC", Message = $"0 of {files.Count}", IsCancellable = true,
        });
        var ct = pd.CancellationToken;
        int copied = 0, skipped = 0;
        var errors = new List<string>();
        await Task.Run(() =>
        {
            int n = 0;
            foreach (var f in files)
            {
                if (ct.IsCancellationRequested) break;
                pd.SetDetail(Path.GetFileName(f));
                try
                {
                    var target = Path.Combine(dest, Path.GetFileName(f));
                    if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(f).Length) skipped++;
                    else
                    {
                        target = ExportNaming.UniquePath(target);
                        File.Copy(f, target);
                        File.SetLastWriteTime(target, File.GetLastWriteTime(f));
                        copied++;
                    }
                }
                catch (Exception ex) { errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
                n++;
                pd.Report(n * 100.0 / files.Count, $"{n} of {files.Count}");
            }
        });
        await pd.CloseAsync();
        SetBusy(false);
        var summary = $"Copied {copied} file(s)" + (skipped > 0 ? $", {skipped} already there" : "") + (ct.IsCancellationRequested ? " (stopped)" : "");
        if (errors.Count > 0) await App.Dialogs.WarningAsync(summary + $".\n{errors.Count} error(s):\n" + string.Join("\n", errors.Take(6)), "Copy");
        else App.Toasts.Show(new ToastOptions
        {
            Type = ToastType.Success, Title = "Copied", Message = $"{summary}\n{dest}",
            ActionText = "Open folder", OnAction = () => Process.Start("explorer.exe", $"\"{dest}\""),
        });
    }

    void Eject_Click(object sender, RoutedEventArgs e)
    {
        if (_card == null) return;
        var root = _card.Root;
        LoadCard(null);
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application")!;
            dynamic shell = Activator.CreateInstance(shellType)!;
            shell.Namespace(17).ParseName(root).InvokeVerb("Eject");
            App.Toasts.ShowInfo($"Ejecting {root}. When it disappears you can unplug the camera.", "Eject");
        }
        catch (Exception ex) { App.Toasts.ShowError("Eject failed: " + ex.Message + ". Use 'Safely Remove Hardware' in the taskbar.", "Eject"); }
    }
}