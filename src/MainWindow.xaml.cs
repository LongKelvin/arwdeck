using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using A6400MediaManager.Core;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace A6400MediaManager;

public partial class MainWindow : Window
{
    static readonly string BackupRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A6400MediaManager", "metadata-backups");

    ObservableCollection<ItemViewModel> _view = new();
    List<ItemViewModel> _all = new();
    SonyCard? _card;
    string _knownDrives = "";
    bool _busy;
    readonly DispatcherTimer _driveTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    // Tile size (zoom slider). Bound from the item template.
    public static readonly DependencyProperty TileWidthProperty = DependencyProperty.Register(nameof(TileWidth), typeof(double), typeof(MainWindow), new(184.0));
    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(MainWindow), new(124.0));
    public double TileWidth { get => (double)GetValue(TileWidthProperty); set => SetValue(TileWidthProperty, value); }
    public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }

    public MainWindow()
    {
        InitializeComponent();
        Gallery.ItemsSource = _view;
        _driveTimer.Tick += (_, _) => { if (!_busy) RefreshDrives(); };
        Loaded += (_, _) =>
        {
            // Optional: A6400MediaManager.exe "X:\" opens a specific card/folder (e.g. a card reader shown as a fixed disk).
            var arg = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault();
            if (arg != null && Directory.Exists(arg) && SonyCard.LooksLikeSonyCard(arg))
            {
                DriveBox.ItemsSource = new[] { new DriveEntry(Path.GetFullPath(arg), Path.GetFullPath(arg)) };
                DriveBox.SelectedIndex = 0;
                return; // fixed folder: no drive polling
            }
            RefreshDrives(); _driveTimer.Start();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F5) Refresh_Click(this, e); };
        _ = LutLibrary.GetAsync().ContinueWith(_ => Dispatcher.BeginInvoke(BuildQuickLookMenu));
        LutLibrary.Changed += () => Dispatcher.BeginInvoke(BuildQuickLookMenu);
        UpdateButtons();
    }

    void Zoom_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        TileWidth = Math.Round(e.NewValue);
        TileHeight = Math.Round(e.NewValue * 2 / 3);
    }

    // ------------------------------------------------------------ drives

    void RefreshDrives(bool force = false)
    {
        var cards = SonyCard.FindCards();
        var sig = string.Join("|", cards.Select(d => d.Name + d.VolumeLabel));
        if (!force && sig == _knownDrives) return;
        _knownDrives = sig;

        var previous = (DriveBox.SelectedItem as DriveEntry)?.Root;
        DriveBox.ItemsSource = cards.Select(d => new DriveEntry(d)).ToList();
        var again = DriveBox.Items.Cast<DriveEntry>().FirstOrDefault(e => e.Root == previous);
        DriveBox.SelectedItem = again ?? DriveBox.Items.Cast<DriveEntry>().FirstOrDefault();
        if (DriveBox.SelectedItem == null) LoadCard(null); // otherwise SelectionChanged loads it
    }

    sealed record DriveEntry(string Root, string Label)
    {
        public DriveEntry(DriveInfo d) : this(d.RootDirectory.FullName,
            $"{d.Name.TrimEnd('\\')}  {d.VolumeLabel}  ({ItemViewModel.FormatSize(d.AvailableFreeSpace)} free)") { }
        public override string ToString() => Label;
    }

    void DriveBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        LoadCard((DriveBox.SelectedItem as DriveEntry)?.Root);

    void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_driveTimer.IsEnabled) RefreshDrives(force: true);
        else LoadCard((DriveBox.SelectedItem as DriveEntry)?.Root);
    }

    async void LoadCard(string? root)
    {
        ThumbnailService.Reset();
        _card = root == null ? null : new SonyCard(root);
        _all = new();
        SetView(Enumerable.Empty<ItemViewModel>());
        EmptyState.Visibility = _card == null ? Visibility.Visible : Visibility.Collapsed;
        Gallery.Visibility = _card == null ? Visibility.Collapsed : Visibility.Visible;
        if (_card == null) { StatusText.Text = "Waiting for camera (Mass Storage mode) or card reader…"; UpdateButtons(); return; }

        StatusText.Text = $"Scanning {root}…";
        var card = _card;
        var sw = Stopwatch.StartNew();
        List<MediaItem> items;
        try { items = await Task.Run(card.Scan); }
        catch (Exception ex) { StatusText.Text = "Scan failed: " + ex.Message; return; }
        if (card != _card) return;
        Debug.WriteLine($"scan {items.Count} items in {sw.ElapsedMilliseconds} ms");

        _all = items.Select(i => new ItemViewModel(i)).ToList();
        ApplyFilter();
    }

    void Filter_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) ApplyFilter(); }

    void ApplyFilter()
    {
        IEnumerable<ItemViewModel> q = _all;
        if (FilterPhotos.IsChecked == true) q = q.Where(v => v.Item.Kind == MediaKind.Photo);
        else if (FilterVideos.IsChecked == true) q = q.Where(v => v.Item.Kind != MediaKind.Photo);
        SetView(q);
        UpdateStatus();
        UpdateButtons();
    }

    /// <summary>Swaps the whole collection at once (one reset instead of hundreds of Add notifications).</summary>
    void SetView(IEnumerable<ItemViewModel> items)
    {
        _view = new ObservableCollection<ItemViewModel>(items);
        Gallery.ItemsSource = _view;
    }

    // ------------------------------------------------------------ selection / status

    List<ItemViewModel> Selected => Gallery.SelectedItems.Cast<ItemViewModel>().ToList();
    List<ItemViewModel> SelectedPhotos => Selected.Where(v => v.Item.Kind == MediaKind.Photo).ToList();

    void Gallery_SelectionChanged(object sender, SelectionChangedEventArgs e) { UpdateStatus(); UpdateButtons(); }
    void SelectAll_Click(object sender, RoutedEventArgs e) => Gallery.SelectAll();
    void SelectWhere(Func<ItemViewModel, bool> pred)
    {
        Gallery.UnselectAll();
        foreach (var v in _view.Where(pred)) Gallery.SelectedItems.Add(v);
    }
    void SelectPhotos_Click(object sender, RoutedEventArgs e) => SelectWhere(v => v.Item.Kind == MediaKind.Photo);
    void SelectVideos_Click(object sender, RoutedEventArgs e) => SelectWhere(v => v.Item.Kind != MediaKind.Photo);
    void SelectDay_Click(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is not ItemViewModel vm) return;
        var days = Selected.Select(s => s.Item.Taken.Date).ToHashSet();
        SelectWhere(v => days.Contains(v.Item.Taken.Date));
    }

    void UpdateStatus()
    {
        if (_card == null) return;
        int photos = _all.Count(v => v.Item.Kind == MediaKind.Photo), videos = _all.Count - photos;
        var sel = Gallery.SelectedItems;
        long bytes = 0; foreach (ItemViewModel s in sel) bytes += s.Item.TotalBytes;
        StatusText.Text = $"{_card.Root}   ·   {photos} photos, {videos} videos   ·   " +
                          (sel.Count > 0 ? $"{sel.Count} selected ({ItemViewModel.FormatSize(bytes)})"
                                         : "Right-click for actions · double-click to open · E edit · B batch look · Del delete");
    }

    void UpdateButtons()
    {
        bool hasCard = _card != null && !_busy;
        int sel = Gallery.SelectedItems.Count;
        bool anyPhoto = false;
        foreach (ItemViewModel s in Gallery.SelectedItems) if (s.Item.Kind == MediaKind.Photo) { anyPhoto = true; break; }
        DeleteBtn.IsEnabled = hasCard && sel > 0;
        CopyBtn.IsEnabled = hasCard && sel > 0;
        DeleteAllBtn.IsEnabled = hasCard && _all.Count > 0;
        EjectBtn.IsEnabled = hasCard;
        EditBtn.IsEnabled = hasCard && anyPhoto;
        BatchBtn.IsEnabled = hasCard && anyPhoto;
    }

    void ShowBanner(string text) { BannerText.Text = text; Banner.Visibility = Visibility.Visible; }
    void CloseBanner_Click(object sender, RoutedEventArgs e) => Banner.Visibility = Visibility.Collapsed;

    // ------------------------------------------------------------ mouse / keys / context menu

    void Gallery_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ItemViewModel vm) OpenPreview(vm);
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
        else if (e.Key == Key.Enter && Gallery.SelectedItem is ItemViewModel vm) OpenPreview(vm);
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
        var luts = await LutLibrary.GetAsync();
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
        var o = await ExportOptionsPanel.AskAsync(this, $"Export {photos.Count} photo(s) with {lut.Name}",
            "Source: camera JPG (the looks were designed on it). For RAW, use Batch look and choose the RAW source.");
        if (o == null) return;
        var jobs = photos.Select(p => new ExportJob(p.Item, new EditSettings { LutPath = lut.Path }, lut)).ToList();
        await BatchRunner.RunAsync(this, jobs, o);
    }

    void MiOpen_Click(object sender, RoutedEventArgs e) { if (Gallery.SelectedItem is ItemViewModel vm) OpenPreview(vm); }

    void MiReveal_Click(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is ItemViewModel vm) Process.Start("explorer.exe", $"/select,\"{vm.Item.PrimaryFile}\"");
    }

    void MiCopyPath_Click(object sender, RoutedEventArgs e) =>
        Clipboard.SetText(string.Join(Environment.NewLine, Selected.SelectMany(s => s.Item.Files.Where(f => !f.Contains(@"\THMBNL\") && !f.EndsWith("M01.XML", StringComparison.OrdinalIgnoreCase)))));

    void OpenPreview(ItemViewModel vm)
    {
        var win = new PreviewWindow(_view.ToList(), _view.IndexOf(vm)) { Owner = this };
        win.ShowDialog();
        if (win.DeleteRequested is { } toDelete)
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
        new EditorWindow(photos, Gallery.SelectedItem as ItemViewModel).Show();
    }

    void Batch_Click(object sender, RoutedEventArgs e)
    {
        var photos = SelectedPhotos;
        if (photos.Count == 0) { App.Toasts.ShowInfo("Select the photos to apply a look to first.", "Batch look"); return; }
        new EditorWindow(photos, Gallery.SelectedItem as ItemViewModel, batch: true).Show();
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
        var msg = $"{targets.Count} item(s), {files} file(s), {ItemViewModel.FormatSize(targets.Sum(t => t.Item.TotalBytes))}.\n" +
                  "This can't be undone. Memory cards have no Recycle Bin." +
                  (avchd > 0 ? $"\n\n{avchd} AVCHD clip(s) will be skipped. Delete those in the camera." : "");
        if (await AskDanger(this, $"Permanently delete {targets.Count} item(s)?", msg, "Delete") != MessageBoxResult.Yes) return;
        await RunDelete(targets);
    }

    async void DeleteAll_Click(object sender, RoutedEventArgs e)
    {
        if (_card == null) return;
        var targets = _all.Where(v => v.Item.CanDelete).ToList();
        var msg = $"{targets.Count} photos and videos, {ItemViewModel.FormatSize(targets.Sum(t => t.Item.TotalBytes))}, on {_card.Root}.\n" +
                  "The camera's photo and movie databases are reset too, so playback will be clean.\n\nThis can't be undone.";
        if (await AskDanger(this, "Delete everything on the card?", msg, "Delete all") != MessageBoxResult.Yes) return;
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

    async Task RunDelete(List<ItemViewModel> targets)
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
        DriveBox.IsEnabled = !busy;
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
                        target = Exporter.UniquePath(target);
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