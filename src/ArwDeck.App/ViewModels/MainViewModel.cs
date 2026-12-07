using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace ArwDeck.ViewModels;

public enum KindFilter { All, Photos, Videos }

/// <summary>One shooting day in the sidebar.</summary>
public sealed class DayViewModel(DateTime date, int count, Action<OptionViewModel> picked) : OptionViewModel(picked)
{
    public DateTime Date { get; } = date;
    public int Count { get; } = count;
    public string Day => Date.Day.ToString();
    public string Weekday => Date.ToString("dddd");
    public string Month => Date.ToString("MMMM yyyy");
    public string Long => Date.ToString("D");
}

/// <summary>The gallery window: card / folder, day + kind filters, selection, and every action on the selection.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    static readonly string BackupRoot = AppPaths.Combine("metadata-backups");

    readonly IDialogService _dialogs;
    readonly IToastService _toasts;
    readonly IWindowService _windows;
    readonly IShellService _shell;
    readonly IDriveMonitor _drives;
    readonly ILutLibrary _luts;
    readonly ISettingsStore _settings;
    readonly ExportCoordinator _export;
    readonly FileCopier _copier;
    readonly ThumbnailService _thumbs;

    List<MediaItemViewModel> _all = new();
    int _photoCount, _videoCount;
    CancellationTokenSource? _loadCts, _populateCts;
    bool _populating;
    int _populated, _populateTotal;

    public MainViewModel(IDialogService dialogs, IToastService toasts, IWindowService windows, IShellService shell, IDriveMonitor drives,
                         ILutLibrary luts, ISettingsStore settings, ExportCoordinator export, FileCopier copier,
                         ThumbnailService thumbs)
    {
        _dialogs = dialogs; _toasts = toasts; _windows = windows; _shell = shell; _drives = drives;
        _luts = luts; _settings = settings; _export = export; _copier = copier; _thumbs = thumbs;
        _tileSize = settings.Current.TileSize;
        Selection.Changed += OnSelectionChanged;
        drives.DrivesChanged += OnDrivesChanged;
        luts.Changed += () => System.Windows.Application.Current.Dispatcher.BeginInvoke(BuildQuickLooksAsync);
        _ = BuildQuickLooksAsync();
    }

    // ------------------------------------------------------------ state

    public SelectionModel<MediaItemViewModel> Selection { get; } = new();

    [ObservableProperty] ObservableCollection<MediaItemViewModel> _items = new();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCard)), NotifyPropertyChangedFor(nameof(ShowEmptyState))] SonyCard? _card;
    [ObservableProperty] string? _root;
    [ObservableProperty] bool _fixedFolder;    // opened from the command line or "Open folder…": no drive polling
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowEmptyState))] bool _isLoading;   // scanning: the grid shows skeleton tiles
    [ObservableProperty] string _loadingText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsIdle))] bool _isBusy;
    [ObservableProperty] KindFilter _kind;
    [ObservableProperty] IReadOnlyList<DayViewModel> _days = [];
    [ObservableProperty] bool _isAllDays = true;
    [ObservableProperty] int _allCount;
    [ObservableProperty] double _tileSize;

    [ObservableProperty] string _cardText = "No card";
    [ObservableProperty] string _cardUsageText = "–";
    [ObservableProperty] double _cardUsage;
    [ObservableProperty] string _selectionTitle = "No card";
    [ObservableProperty] string _selectionSubtitle = "";
    [ObservableProperty] string _statusText = "";
    [ObservableProperty] string? _bannerText;

    [ObservableProperty] IReadOnlyList<MenuEntryViewModel> _cardMenu = [];
    [ObservableProperty] IReadOnlyList<MenuEntryViewModel> _quickLooks = [];

    public bool HasCard => Card != null;
    /// <summary>The "connect your camera" panel: only when there is nothing open and nothing on its way.</summary>
    public bool ShowEmptyState => Card == null && !IsLoading;
    public bool IsIdle => !IsBusy;

    /// <summary>Placeholder tiles for the loading grid (the view sizes them like real tiles).</summary>
    public IReadOnlyList<int> Skeletons { get; } = Enumerable.Range(0, 48).ToArray();
    DateTime? SelectedDay => Days.FirstOrDefault(d => d.IsSelected)?.Date;

    List<MediaItemViewModel> Selected => Selection.Items.ToList();
    List<MediaItemViewModel> SelectedPhotos => Selection.Items.Where(v => v.Item.Kind == MediaKind.Photo).ToList();
    bool AnyPhotoSelected => Selection.Items.Any(v => v.Item.Kind == MediaKind.Photo);
    int PhotoSelectionCount => Selection.Items.Count(v => v.Item.Kind == MediaKind.Photo);

    public string EditHeader => PhotoSelectionCount is var n and > 1 ? $"Edit {n} photos…" : "Edit…";
    public string BatchHeader => PhotoSelectionCount is var n and > 1 ? $"Batch look / LUT on {n} photos…" : "Batch look / LUT…";
    public string QuickHeader => PhotoSelectionCount is var n and > 1 ? $"Quick export {n} photos with look" : "Quick export with look";
    public string DeleteHeader => Selection.Count > 0 ? $"Delete {Selection.Count} item(s)…" : "Delete…";

    partial void OnTileSizeChanged(double value) => _settings.Current.TileSize = Math.Round(value);
    partial void OnKindChanged(KindFilter value) => ApplyFilter();
    partial void OnIsAllDaysChanged(bool value)
    {
        if (!value) return;
        foreach (var d in Days) d.Set(false);
        ApplyFilter();
    }
    partial void OnIsBusyChanged(bool value) { UpdatePolling(); RefreshCommands(); }
    partial void OnFixedFolderChanged(bool value) => UpdatePolling();

    void UpdatePolling() => _drives.Paused = IsBusy || FixedFolder;

    // ------------------------------------------------------------ startup / cards

    /// <summary>Optional: ArwDeck.exe "X:\" opens a specific card/folder (e.g. a card reader shown as a fixed disk).</summary>
    public void Start(string? folderArg)
    {
        if (folderArg != null && Directory.Exists(folderArg)) { FixedFolder = true; _ = LoadCardAsync(Path.GetFullPath(folderArg)); }
        else _drives.Refresh(force: true);
        _drives.Start();
    }

    public void Save() => _settings.Save();

    void OnDrivesChanged()
    {
        if (FixedFolder) return;
        var keep = _drives.Drives.FirstOrDefault(d => d.RootDirectory.FullName == Root);
        _ = LoadCardAsync((keep ?? _drives.Drives.FirstOrDefault())?.RootDirectory.FullName);
    }

    /// <summary>Rebuilds the card picker (free space is read fresh each time it opens).</summary>
    public void BuildCardMenu()
    {
        var entries = new List<MenuEntryViewModel>();
        foreach (var d in _drives.Drives)
        {
            string label;
            try { label = $"{d.Name.TrimEnd('\\')}  {d.VolumeLabel}  ·  {ByteSize.Format(d.AvailableFreeSpace)} free"; }
            catch { label = d.Name; }
            entries.Add(new(label, SelectDriveCommand, IsCheckable: true, IsChecked: d.RootDirectory.FullName == Root) { Parameter = d.RootDirectory.FullName });
        }
        if (entries.Count == 0) entries.Add(new("No camera or card reader found", IsEnabled: false));
        entries.Add(MenuEntryViewModel.Separator);
        entries.Add(new("Open a folder…", OpenFolderCommand));
        entries.Add(new("Refresh", RefreshCommand, InputGesture: "F5"));
        CardMenu = entries;
    }

    [RelayCommand]
    Task SelectDrive(string root)
    {
        FixedFolder = false;
        return LoadCardAsync(root);
    }

    [RelayCommand]
    Task OpenFolder()
    {
        if (_dialogs.PickFolder("Open a card copy or any folder") is not { } folder) return Task.CompletedTask;
        FixedFolder = true;
        return LoadCardAsync(folder);
    }

    [RelayCommand]
    async Task Refresh()
    {
        if (FixedFolder) await LoadCardAsync(Root);
        else _drives.Refresh(force: true);
    }

    [RelayCommand] void About() => _windows.ShowSettings(about: true);

    /// <summary>
    /// Opens a card or folder without ever blocking the UI thread: touching the drive (volume probe, free space, directory
    /// listing) and building the view models all run on the thread pool, while the grid shows skeleton tiles and a live
    /// "N found" count. The result is then added to the grid in chunks, so the first screenful appears at once.
    /// A newer call cancels the one in flight.
    /// </summary>
    async Task LoadCardAsync(string? root)
    {
        _loadCts?.Cancel();
        _populateCts?.Cancel();
        _populating = false;
        var cts = _loadCts = new CancellationTokenSource();
        var ct = cts.Token;

        _thumbs.Reset();
        Root = root;
        Card = null;
        _all = new();
        _photoCount = _videoCount = 0;
        Days = [];
        AllCount = 0;
        IsAllDays = true;
        Items = new();
        IsLoading = root != null;
        RefreshCommands();
        if (root == null)
        {
            CardText = "No card"; CardUsageText = "–"; CardUsage = 0;
            SelectionTitle = "No card"; SelectionSubtitle = "";
            StatusText = "Waiting for the camera (Mass Storage) or a card reader…";
            return;
        }

        CardText = root; CardUsageText = "–"; CardUsage = 0;
        SelectionTitle = "Reading card…"; SelectionSubtitle = "";
        StatusText = "";
        LoadingText = "Reading card…";
        var fixedFolder = FixedFolder;
        try
        {
            // SonyCard probes the drive in its constructor, DriveInfo asks the volume: both can stall on a sleeping USB reader.
            var (card, info) = await Task.Run(() => (new SonyCard(root), ReadCardInfo(root, fixedFolder)), ct);
            if (ct.IsCancellationRequested) return;
            Card = card;
            (CardText, CardUsageText, CardUsage) = info;
            RefreshCommands();
            var what = card.IsCameraCard ? "card" : "folder";
            SelectionTitle = LoadingText = $"Reading {what}…";

            var progress = new Progress<int>(n =>
            {
                if (ct.IsCancellationRequested) return;
                SelectionSubtitle = $"{n:N0} found";
                LoadingText = $"Reading {what}… {n:N0} found";
            });
            var (all, days) = await Task.Run(() =>
            {
                var items = card.Scan(progress, ct);
                var vms = items.Select(i => new MediaItemViewModel(i, _thumbs)).ToList();
                var days = vms.GroupBy(v => v.Item.Taken.Date).OrderByDescending(g => g.Key).Select(g => (g.Key, g.Count())).ToList();
                return (vms, days);
            }, ct);
            if (ct.IsCancellationRequested) return;

            _all = all;
            CountKinds();
            Days = days.Select(d => new DayViewModel(d.Item1, d.Item2, _ => { IsAllDays = false; ApplyFilter(); })).ToList();
            ApplyFilter(progressive: true);
            IsLoading = false;
        }
        catch (OperationCanceledException) { }       // superseded by a newer load, which owns the state now
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            IsLoading = false;
            SelectionTitle = "Couldn't read " + (Card?.IsCameraCard == false ? "folder" : "card"); SelectionSubtitle = "";
            StatusText = "Scan failed: " + ex.Message;
        }
    }

    void CountKinds()
    {
        AllCount = _all.Count;
        _photoCount = _all.Count(v => v.Item.Kind == MediaKind.Photo);
        _videoCount = _all.Count - _photoCount;
    }

    /// <summary>Free space and usage of the drive holding <paramref name="root"/> (thread-pool safe).</summary>
    static (string text, string usageText, double usage) ReadCardInfo(string root, bool fixedFolder)
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(root)!);
            var mode = d.DriveType == DriveType.Removable ? "Mass Storage" : "Folder";
            var text = fixedFolder && root.Length > 3 ? root : $"{d.Name.TrimEnd('\\')}  ·  {mode}  ·  {ByteSize.Format(d.AvailableFreeSpace)} free";
            long used = d.TotalSize - d.AvailableFreeSpace;
            return (text, $"{ByteSize.Format(used)} / {ByteSize.Format(d.TotalSize)}", (double)used / Math.Max(1, d.TotalSize));
        }
        catch { return (root, "–", 0); }
    }

    // ------------------------------------------------------------ filter / status

    const int FirstChunk = 120;   // roughly a screenful and a half: appears in the same frame the scan result lands
    const int NextChunk = 150;

    /// <param name="progressive">Add the matches in chunks (first load of a big card) instead of all at once.</param>
    void ApplyFilter(bool progressive = false)
    {
        _populateCts?.Cancel();
        _populating = false;
        IEnumerable<MediaItemViewModel> q = _all;
        if (Kind == KindFilter.Photos) q = q.Where(v => v.Item.Kind == MediaKind.Photo);
        else if (Kind == KindFilter.Videos) q = q.Where(v => v.Item.Kind != MediaKind.Photo);
        if (SelectedDay is { } day) q = q.Where(v => v.Item.Taken.Date == day);
        var list = q.ToList();

        if (progressive && list.Count > FirstChunk)
        {
            var target = new ObservableCollection<MediaItemViewModel>(list.Take(FirstChunk));
            Items = target;
            _ = AppendAsync(list, target, (_populateCts = new()).Token);
        }
        else Items = new ObservableCollection<MediaItemViewModel>(list); // one reset instead of hundreds of Add notifications
        UpdateStatus();
        RefreshCommands();
    }

    /// <summary>Adds the rest of <paramref name="list"/> a chunk at a time, yielding to input and rendering in between.</summary>
    async Task AppendAsync(List<MediaItemViewModel> list, ObservableCollection<MediaItemViewModel> target, CancellationToken ct)
    {
        _populating = true;
        _populateTotal = list.Count;
        try
        {
            for (int i = FirstChunk; i < list.Count; i += NextChunk)
            {
                _populated = i;
                UpdateStatus();
                await Task.Delay(16, ct);
                for (int j = i; j < Math.Min(i + NextChunk, list.Count); j++) target.Add(list[j]);
            }
        }
        catch (OperationCanceledException) { return; } // filter changed or another card opened: that call reset the flag
        _populating = false;
        UpdateStatus();
    }

    void OnSelectionChanged()
    {
        UpdateStatus();
        RefreshCommands();
        OnPropertyChanged(nameof(EditHeader)); OnPropertyChanged(nameof(BatchHeader));
        OnPropertyChanged(nameof(QuickHeader)); OnPropertyChanged(nameof(DeleteHeader));
    }

    void UpdateStatus()
    {
        if (Card == null) return;
        var sel = Selection.Items;
        if (sel.Count > 0)
        {
            long bytes = 0; int raw = 0, vids = 0;
            foreach (var s in sel) { bytes += s.Item.TotalBytes; if (s.Item.HasRaw) raw++; if (s.Item.Kind != MediaKind.Photo) vids++; }
            SelectionTitle = $"{sel.Count} selected";
            SelectionSubtitle = ByteSize.Format(bytes) + (raw > 0 ? $" · {raw} with RAW" : "") + (vids > 0 ? $" · {vids} video(s)" : "");
        }
        else
        {
            SelectionTitle = SelectedDay is { } d ? d.ToString("MMMM d, yyyy") : "All days";
            SelectionSubtitle = $"{(_populating ? _populateTotal : Items.Count):N0} items";
        }
        StatusText = _populating
            ? $"Showing {_populated:N0} of {_populateTotal:N0}…"
            : $"{_photoCount} photos · {_videoCount} videos    ·    Right-click for actions · E edit · B batch look · Del delete";
    }

    void RefreshCommands()
    {
        foreach (var c in new IRelayCommand[] { DeleteSelectedCommand, DeleteAllCommand, CopyCommand, EjectCommand, EditCommand, BatchCommand,
                                                QuickExportCommand, OpenSelectedCommand, RevealCommand, CopyPathCommand, SelectDayCommand })
            c.NotifyCanExecuteChanged();
    }

    bool CanActOnSelection() => HasCard && !IsBusy && Selection.Count > 0;
    bool CanActOnPhotos() => HasCard && !IsBusy && AnyPhotoSelected;
    bool HasSelection() => Selection.Count > 0;

    // ------------------------------------------------------------ selection

    [RelayCommand] void SelectAll() => Selection.SelectAll();
    [RelayCommand] void SelectNone() => Selection.Clear();
    [RelayCommand] void SelectPhotos() => Selection.Select(Items.Where(v => v.Item.Kind == MediaKind.Photo));
    [RelayCommand] void SelectVideos() => Selection.Select(Items.Where(v => v.Item.Kind != MediaKind.Photo));

    [RelayCommand(CanExecute = nameof(HasSelection))]
    void SelectDay()
    {
        var days = Selection.Items.Select(s => s.Item.Taken.Date).ToHashSet();
        Selection.Select(Items.Where(v => days.Contains(v.Item.Taken.Date)));
    }

    [RelayCommand] void DismissBanner() => BannerText = null;

    // ------------------------------------------------------------ open / reveal

    [RelayCommand]
    async Task Open(MediaItemViewModel? item)
    {
        if (item == null) return;
        if (_windows.ShowPreview(Items.ToList(), Items.IndexOf(item)) is { } toDelete)
        {
            Selection.Select([toDelete]);
            await DeleteSelected();
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    Task OpenSelected() => Open(Selection.Items.FirstOrDefault());

    [RelayCommand(CanExecute = nameof(HasSelection))]
    void Reveal() { if (Selection.Items.FirstOrDefault() is { } vm) _shell.Reveal(vm.Item.PrimaryFile); }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    void CopyPath() => _shell.CopyText(string.Join(Environment.NewLine, Selected.SelectMany(s =>
        s.Item.Files.Where(f => !f.Contains(@"\THMBNL\") && !f.EndsWith("M01.XML", StringComparison.OrdinalIgnoreCase)))));

    // ------------------------------------------------------------ edit / batch / quick export

    [RelayCommand(CanExecute = nameof(CanActOnPhotos))]
    void Edit() => _windows.ShowEditor(SelectedPhotos, Selection.Items.FirstOrDefault(), batch: false);

    [RelayCommand(CanExecute = nameof(CanActOnPhotos))]
    void Batch() => _windows.ShowEditor(SelectedPhotos, Selection.Items.FirstOrDefault(), batch: true);

    async Task BuildQuickLooksAsync()
    {
        var luts = await _luts.GetAsync();
        // One submenu per brand (luts arrive sorted by brand, then name)
        QuickLooks = luts.GroupBy(l => l.Category)
            .Select(g => new MenuEntryViewModel(g.Key) { Children = g.Select(l => new MenuEntryViewModel(l.Name, QuickExportCommand) { Parameter = l }).ToList() })
            .ToList();
    }

    /// <summary>One look on every selected photo, straight to export (no editor).</summary>
    [RelayCommand(CanExecute = nameof(CanQuickExport))]
    async Task QuickExport(CubeLut? lut)
    {
        var photos = SelectedPhotos;
        if (lut == null || photos.Count == 0) return;
        var o = await _dialogs.AskExportOptionsAsync($"Export {photos.Count} photo(s) with {lut.Name}",
            "Source: camera JPG (the looks were designed on it). For RAW, use Batch look and choose the RAW source.");
        if (o == null) return;
        var jobs = photos.Select(p => new ExportJob(p.Item, new EditSettings { LutPath = lut.Path }, lut)).ToList();
        await _export.RunAsync(jobs, o);
    }
    bool CanQuickExport(CubeLut? _) => CanActOnPhotos();

    // ------------------------------------------------------------ delete

    [RelayCommand(CanExecute = nameof(CanActOnSelection))]
    async Task DeleteSelected()
    {
        var sel = Selected;
        if (Card is not { } card || sel.Count == 0) return;
        var avchd = sel.Count(s => !s.Item.CanDelete);
        var targets = sel.Where(s => s.Item.CanDelete).ToList();
        if (targets.Count == 0)
        {
            await _dialogs.InfoAsync("AVCHD clips can only be deleted in the camera (their playlist database is binary).", "Delete");
            return;
        }
        var files = targets.Sum(t => t.Item.Files.Count);
        var msg = $"{targets.Count} item(s), {files} file(s), {ByteSize.Format(targets.Sum(t => t.Item.TotalBytes))}.\n" +
                  (card.IsCameraCard ? "This can't be undone. Memory cards have no Recycle Bin."
                                     : "The files go to the Recycle Bin (deleted permanently if this drive has none).") +
                  (avchd > 0 ? $"\n\n{avchd} AVCHD clip(s) will be skipped. Delete those in the camera." : "");
        if (!await _dialogs.ConfirmDangerAsync($"Permanently delete {targets.Count} item(s)?", msg, "Delete")) return;
        await RunDeleteAsync(targets);
    }

    [RelayCommand(CanExecute = nameof(CanDeleteAll))]
    async Task DeleteAll()
    {
        if (Card is not { } card) return;
        var targets = _all.Where(v => v.Item.CanDelete).ToList();
        var msg = $"{targets.Count} photos and videos, {ByteSize.Format(targets.Sum(t => t.Item.TotalBytes))}, " +
                  (card.IsCameraCard
                      ? $"on {card.Root}.\nThe camera's photo and movie databases are reset too, so playback will be clean.\n\nThis can't be undone."
                      : $"in {card.Root}.\nOnly the photos and videos shown here are removed (to the Recycle Bin where available).");
        if (!await _dialogs.ConfirmDangerAsync(card.IsCameraCard ? "Delete everything on the card?" : "Delete every photo and video in this folder?", msg, "Delete all")) return;
        if (!await _dialogs.TypeToConfirmAsync("Last check", $"Type DELETE to remove all {targets.Count} items.", "DELETE")) return;
        await RunDeleteAsync(targets);
    }
    bool CanDeleteAll() => HasCard && !IsBusy && _all.Count > 0;

    async Task RunDeleteAsync(List<MediaItemViewModel> targets)
    {
        var card = Card!;
        IsBusy = true;
        var dlg = await _dialogs.ShowProgressAsync("Deleting", $"0 of {targets.Count}", cancellable: false);
        var progress = new Progress<(int done, int total)>(p => dlg.Report(p.done * 100.0 / p.total, $"{p.done} of {p.total}"));
        DeleteResult r;
        try { r = await Task.Run(() => card.Delete(targets.Select(t => t.Item).ToList(), BackupRoot, progress)); }
        catch (Exception ex)
        {
            await dlg.CloseAsync();
            IsBusy = false;
            await _dialogs.ErrorAsync("Delete failed.", ex);
            return;
        }
        await dlg.CloseAsync();
        IsBusy = false;

        var gone = targets.Where(t => t.Item.Files.All(f => !File.Exists(f))).ToHashSet();
        _all.RemoveAll(gone.Contains);
        foreach (var v in gone) Items.Remove(v);
        CountKinds();
        UpdateStatus(); RefreshCommands();

        _toasts.ShowSuccess($"Deleted {r.ItemsDeleted} item(s), {r.FilesDeleted} file(s)." +
                            (r.MediaProUpdated ? " Movie index updated." : "") +
                            (r.PhotoDatabaseReset ? " Photo database reset." : ""), "Deleted");
        if (r.StillsDeleted && !r.PhotoDatabaseReset)
            BannerText = "Photos were deleted while others remain. On the camera, run MENU → Setup (toolbox) → Recover Image DB once. " +
                         "It takes a few seconds, deletes nothing, and stops playback from showing the removed photos.";
        if (r.Errors.Count > 0)
            await _dialogs.WarningAsync($"{r.Errors.Count} file(s) couldn't be deleted:\n" + string.Join("\n", r.Errors.Take(8)), "Delete");
    }

    // ------------------------------------------------------------ copy / eject

    [RelayCommand(CanExecute = nameof(CanActOnSelection))]
    async Task Copy()
    {
        var sel = Selected;
        if (sel.Count == 0) return;
        if (_dialogs.PickFolder($"Copy {sel.Count} item(s) to…") is not { } dest) return;
        var files = FileCopier.CopyableFiles(sel.Select(s => s.Item));

        IsBusy = true;
        var dlg = await _dialogs.ShowProgressAsync("Copying to PC", $"0 of {files.Count}", cancellable: true);
        var progress = new Progress<CopyProgress>(p =>
        {
            if (p.CurrentName != null) dlg.SetDetail(p.CurrentName);
            else dlg.Report(p.Done * 100.0 / p.Total, $"{p.Done} of {p.Total}");
        });
        var r = await _copier.CopyAsync(files, dest, progress, dlg.CancellationToken);
        await dlg.CloseAsync();
        IsBusy = false;

        var summary = $"Copied {r.Copied} file(s)" + (r.Skipped > 0 ? $", {r.Skipped} already there" : "") + (r.Cancelled ? " (stopped)" : "");
        if (r.Errors.Count > 0) await _dialogs.WarningAsync(summary + $".\n{r.Errors.Count} error(s):\n" + string.Join("\n", r.Errors.Take(6)), "Copy");
        else _toasts.Show(new ToastOptions
        {
            Type = ToastType.Success, Title = "Copied", Message = $"{summary}\n{dest}",
            ActionText = "Open folder", OnAction = () => _shell.OpenFolder(dest),
        });
    }

    [RelayCommand(CanExecute = nameof(CanEject))]
    async Task Eject()
    {
        if (Card is not { } card) return;
        var root = card.Root;
        await LoadCardAsync(null);
        try
        {
            _shell.Eject(root);
            _toasts.ShowInfo($"Ejecting {root}. When it disappears you can unplug the camera.", "Eject");
        }
        catch (Exception ex) { _toasts.ShowError("Eject failed: " + ex.Message + ". Use 'Safely Remove Hardware' in the taskbar.", "Eject"); }
    }
    bool CanEject() => HasCard && !IsBusy && !FixedFolder;
}
