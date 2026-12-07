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

/// <summary>One topic chip in the sidebar (e.g. "Winter 42").</summary>
public sealed class TopicViewModel(string label, int count, Action<OptionViewModel> picked) : OptionViewModel(picked)
{
    public string Label { get; } = label;
    public int Count { get; } = count;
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
    readonly PhotoAnalyzer _analyzer;
    readonly IPromptBank _prompts;
    readonly IUpdateService _updates;

    List<MediaItemViewModel> _all = new();
    int _photoCount, _videoCount;
    CancellationTokenSource? _loadCts, _populateCts;
    bool _populating;
    int _populated, _populateTotal;

    public MainViewModel(IDialogService dialogs, IToastService toasts, IWindowService windows, IShellService shell, IDriveMonitor drives,
                         ILutLibrary luts, ISettingsStore settings, ExportCoordinator export, FileCopier copier,
                         ThumbnailService thumbs, PhotoAnalyzer analyzer, IPromptBank prompts, IUpdateService updates)
    {
        _dialogs = dialogs; _toasts = toasts; _windows = windows; _shell = shell; _drives = drives;
        _luts = luts; _settings = settings; _export = export; _copier = copier; _thumbs = thumbs;
        _analyzer = analyzer; _prompts = prompts; _updates = updates;
        _tileSize = settings.Current.TileSize;
        Selection.Changed += OnSelectionChanged;
        drives.DrivesChanged += OnDrivesChanged;
        luts.Changed += () => System.Windows.Application.Current.Dispatcher.BeginInvoke(BuildQuickLooksAsync);
        _ = BuildQuickLooksAsync();
        BuildRecentMenu();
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

    // Topics (on-device AI): chips in the sidebar once photos have been analysed
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTopics))] IReadOnlyList<TopicViewModel> _topics = [];
    public bool HasTopics => Topics.Count > 0;
    [ObservableProperty] bool _isAllTopics = true;
    [ObservableProperty] string _topicsNote = "Tag photos by season and subject (on this PC, nothing is uploaded).";
    partial void OnIsAllTopicsChanged(bool value)
    {
        if (!value) return;
        foreach (var t in Topics) t.Set(false);
        ApplyFilter();
    }
    string? SelectedTopic => Topics.FirstOrDefault(t => t.IsSelected)?.Label;

    // The chips are driven by these commands, not by two-way IsChecked bindings: WPF unchecks the other radio buttons of a
    // group without always writing that back, so a stale IsSelected = true made a second click on a chip a no-op (the
    // gallery did not switch back) and SelectedTopic could return the wrong topic.
    [RelayCommand]
    void PickTopic(TopicViewModel? topic)
    {
        if (topic == null) return;
        foreach (var t in Topics) t.Set(t == topic);
        IsAllTopics = false;
        ApplyFilter();
    }

    [RelayCommand]
    void ShowAllTopics()
    {
        if (IsAllTopics) ApplyFilter();   // already on All: just re-filter
        else IsAllTopics = true;          // clears the chips and filters (OnIsAllTopicsChanged)
    }

    [ObservableProperty] IReadOnlyList<MenuEntryViewModel> _cardMenu = [];
    [ObservableProperty] IReadOnlyList<MenuEntryViewModel> _quickLooks = [];
    /// <summary>File → Open recent and the card picker's Recent folders.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecent))] IReadOnlyList<MenuEntryViewModel> _recentMenu = [];
    public bool HasRecent => _settings.Current.RecentFolders.Count > 0;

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
    public string AutoHeader => PhotoSelectionCount is var n and > 1 ? $"Auto edit {n} photos…" : "Auto edit…";
    public string DuplicatesHeader => PhotoSelectionCount >= 2 ? $"Find duplicates in {PhotoSelectionCount} photos…" : "Find duplicates…";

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
        entries.Add(new("Open a folder…", OpenFolderCommand, InputGesture: "Ctrl+O"));
        if (HasRecent) entries.Add(new("Recent folders") { Children = RecentMenu });
        entries.Add(MenuEntryViewModel.Separator);
        entries.Add(new("Detect card or camera", DetectCardCommand));
        entries.Add(new("Refresh", RefreshCommand, InputGesture: "F5"));
        CardMenu = entries;
    }

    /// <summary>Rebuilds the recent-folder entries (most recent first, then "Clear recent folders").</summary>
    void BuildRecentMenu()
    {
        var recent = _settings.Current.RecentFolders;
        var entries = recent.Select((f, i) => new MenuEntryViewModel((i < 9 ? $"_{i + 1}  " : "") + f.Replace("_", "__"), OpenRecentCommand) { Parameter = f }).ToList();
        if (entries.Count == 0) entries.Add(new("No recent folders", IsEnabled: false));
        else
        {
            entries.Add(MenuEntryViewModel.Separator);
            entries.Add(new("Clear recent folders", ClearRecentCommand));
        }
        RecentMenu = entries;
    }

    void RememberFolder(string folder)
    {
        _settings.Current.AddRecentFolder(folder);
        _settings.Save();
        BuildRecentMenu();
    }

    [RelayCommand]
    async Task OpenRecent(string? folder)
    {
        if (folder == null) return;
        if (!Directory.Exists(folder))
        {
            _settings.Current.RecentFolders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
            _settings.Save();
            BuildRecentMenu();
            await _dialogs.InfoAsync($"{folder}\n\nThis folder isn't there any more (a card that was removed, or a folder that was moved). " +
                                     "It has been taken off the recent list.", "Open recent");
            return;
        }
        FixedFolder = true;
        await LoadCardAsync(folder);
    }

    [RelayCommand]
    void ClearRecent()
    {
        _settings.Current.RecentFolders.Clear();
        _settings.Save();
        BuildRecentMenu();
    }

    /// <summary>Goes back to watching for cards: looks for a camera (Mass Storage) or card reader now and opens the first one.</summary>
    [RelayCommand]
    async Task DetectCard()
    {
        FixedFolder = false;
        _drives.Refresh(force: true);
        if (_drives.Drives.Count == 0)
            await _dialogs.InfoAsync("No camera or card reader found.\n\n" +
                                     "Camera: MENU → Setup → USB Connection → Mass Storage, then connect the USB cable.\n" +
                                     "Card reader: insert the SD card.\n\n" +
                                     "Arw Deck keeps watching and opens the card as soon as it appears.", "Detect card or camera");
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

    [RelayCommand] void About() => _windows.ShowAbout();
    [RelayCommand] void Preferences() => _windows.ShowSettings();

    // ------------------------------------------------------------ help

    public const string OnlineGuideUrl = "https://github.com/LongKelvin/arwdeck/blob/main/docs/Arw-Deck-User-Guide.pdf";

    /// <summary>Opens the PDF user guide installed next to the app (the online copy when it is missing).</summary>
    [RelayCommand]
    void UserGuide()
    {
        try { _shell.OpenUrl(AppInfo.UserGuidePath ?? OnlineGuideUrl); }
        catch (Exception ex) { _toasts.ShowError("Couldn't open the user guide: " + ex.Message, "User guide"); }
    }

    [RelayCommand] void ReleaseNotes() => _shell.OpenUrl(UpdateService.ReleasesUrl);
    [RelayCommand] void ReportIssue() => _shell.OpenUrl($"https://github.com/{UpdateService.Repo}/issues");

    /// <summary>Asks GitHub for the latest release (only when the user picks it) and offers the download page.</summary>
    [RelayCommand]
    async Task CheckForUpdates()
    {
        var current = AppInfo.VersionString.Replace("Version ", "");
        ReleaseInfo latest;
        try { latest = await _updates.GetLatestAsync(); }
        catch (Exception)
        {
            if (await _dialogs.ConfirmAsync("Couldn't reach GitHub to check for updates (no internet connection?).\n\nOpen the releases page in your browser?",
                                            "Check for updates"))
                _shell.OpenUrl(UpdateService.ReleasesUrl);
            return;
        }
        if (latest.IsNewer)
        {
            if (await _dialogs.ConfirmAsync($"{latest.Name} is available. You have {current}.\n\nOpen the download page?", "Update available"))
                _shell.OpenUrl(latest.Url);
        }
        else await _dialogs.InfoAsync($"You have the latest version ({current}).", "Check for updates");
    }

    // ------------------------------------------------------------ view

    const double MinTile = 120, MaxTile = 320, TileStep = 24, DefaultTile = 184;
    [RelayCommand] void ZoomIn() => TileSize = Math.Min(MaxTile, TileSize + TileStep);
    [RelayCommand] void ZoomOut() => TileSize = Math.Max(MinTile, TileSize - TileStep);
    [RelayCommand] void ZoomReset() => TileSize = DefaultTile;
    [RelayCommand] void ShowKind(KindFilter kind) => Kind = kind;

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
        Topics = [];
        IsAllTopics = true;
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
            if (fixedFolder) RememberFolder(root);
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
            _ = LoadCachedTopicsAsync(all, ct);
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
        if (SelectedTopic is { } topic) q = q.Where(v => v.Topics.Contains(topic));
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
        OnPropertyChanged(nameof(AutoHeader)); OnPropertyChanged(nameof(DuplicatesHeader));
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
            SelectionTitle = (SelectedDay is { } d ? d.ToString("MMMM d, yyyy") : "All days") + (SelectedTopic is { } t ? $" · {t}" : "");
            SelectionSubtitle = $"{(_populating ? _populateTotal : Items.Count):N0} items";
        }
        StatusText = _populating
            ? $"Showing {_populated:N0} of {_populateTotal:N0}…"
            : $"{_photoCount} photos · {_videoCount} videos    ·    Right-click for actions · E edit · B batch look · Del delete";
    }

    void RefreshCommands()
    {
        foreach (var c in new IRelayCommand[] { DeleteSelectedCommand, DeleteAllCommand, CopyCommand, EjectCommand, EditCommand, BatchCommand,
                                                QuickExportCommand, OpenSelectedCommand, RevealCommand, CopyPathCommand, SelectDayCommand,
                                                AutoEditPhotosCommand, FindDuplicatesCommand, FindTopicsCommand, EditWithCommand })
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

    /// <summary>Edit menu: opens the editor on the selected photos with a tool started on the first one (crop, rotate, flip).</summary>
    [RelayCommand(CanExecute = nameof(CanEditWith))]
    void EditWith(EditorTool tool) => _windows.ShowEditor(SelectedPhotos, SelectedPhotos.FirstOrDefault(), batch: false, tool: tool);
    bool CanEditWith(EditorTool _) => CanActOnPhotos();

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

    // ------------------------------------------------------------ on-device AI: auto edit, duplicates, topics

    /// <summary>Opens the editor with every selected photo auto edited (each its own settings, ready to review).</summary>
    [RelayCommand(CanExecute = nameof(CanActOnPhotos))]
    void AutoEditPhotos() => _windows.ShowEditor(SelectedPhotos, Selection.Items.FirstOrDefault(), batch: false, auto: true);

    bool CanAnalyse() => HasCard && !IsBusy && _photoCount > 0;

    /// <summary>Loads the model off the UI thread (about a second the first time). False, after telling the user, when it is missing.</summary>
    async Task<bool> EnsureModelAsync(string feature)
    {
        var embedder = _analyzer.Embedder;
        if (await Task.Run(() => embedder.IsAvailable)) return true;
        await _dialogs.InfoAsync($"{feature} needs the on-device AI model, which isn't installed. Run Arw Deck setup again and keep " +
                                 "\"Download the on-device AI model\" ticked (168 MB). Developers: tools\\fetch-models.ps1.", feature);
        return false;
    }

    /// <summary>Analyses photos behind a cancellable progress dialog; null when cancelled (finished photos stay cached).</summary>
    async Task<IReadOnlyDictionary<MediaItem, PhotoFeatures>?> AnalyseAsync(string title, IReadOnlyList<MediaItem> items, bool embeddings)
    {
        IsBusy = true;
        var dlg = await _dialogs.ShowProgressAsync(title, $"0 of {items.Count}", cancellable: true);
        var progress = new Progress<int>(n => dlg.Report(n * 100.0 / items.Count, $"{n} of {items.Count}"));
        try { return await _analyzer.AnalyzeAsync(items, embeddings, progress, dlg.CancellationToken); }
        catch (OperationCanceledException) { return null; }
        finally { await dlg.CloseAsync(); IsBusy = false; }
    }

    /// <summary>
    /// Groups near-duplicates (bursts, retakes) among the selected photos, or all photos shown, and suggests which to keep.
    /// Works without the AI model too (hashes, sharpness, exposure); with it, also same-scene frames and a look tie-break.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAnalyse))]
    async Task FindDuplicates()
    {
        var photos = PhotoSelectionCount >= 2 ? SelectedPhotos : Items.Where(v => v.Item.Kind == MediaKind.Photo).ToList();
        if (photos.Count < 2) { await _dialogs.InfoAsync("Select two or more photos, or show a day with several photos.", "Find duplicates"); return; }

        var features = await AnalyseAsync($"Finding duplicates in {photos.Count} photos", photos.Select(p => p.Item).ToList(), embeddings: true);
        if (features == null) return;
        var groups = await Task.Run(() => Culling.Plan(features, _prompts.Get(PromptCategories.Quality)));
        ApplyTopics(features);
        if (groups.Count == 0)
        {
            _toasts.ShowInfo($"No near-duplicates among {features.Count} photos.", "Find duplicates");
            return;
        }
        var toDelete = _windows.ShowCull(new CullViewModel(groups, photos.ToDictionary(p => p.Item), features.Count));
        if (toDelete is not { Count: > 0 }) return;
        Selection.Select(toDelete);
        await DeleteSelected(); // the usual confirmation and card database repair
    }

    /// <summary>Tags every photo on the card with topics (season, subject) for the sidebar filter.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyse))]
    async Task FindTopics()
    {
        if (!await EnsureModelAsync("Topics")) return;
        var photos = _all.Where(v => v.Item.Kind == MediaKind.Photo).Select(v => v.Item).ToList();
        var features = await AnalyseAsync($"Finding topics in {photos.Count} photos", photos, embeddings: true);
        if (features != null) ApplyTopics(features);
    }

    /// <summary>After a card opens: topics from photos analysed in earlier sessions (cache reads only, no decoding).</summary>
    async Task LoadCachedTopicsAsync(List<MediaItemViewModel> all, CancellationToken ct)
    {
        try
        {
            var cached = await Task.Run(() =>
            {
                var d = new Dictionary<MediaItem, PhotoFeatures>();
                foreach (var v in all)
                {
                    ct.ThrowIfCancellationRequested();
                    if (v.Item.Kind == MediaKind.Photo && _analyzer.Cached(v.Item) is { Embedding: not null } f) d[v.Item] = f;
                }
                return d;
            }, ct);
            if (!ct.IsCancellationRequested && cached.Count > 0) ApplyTopics(cached);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* the cache is optional */ }
    }

    /// <summary>Tags the analysed photos and rebuilds the topic chips (keeps the selected topic when it still exists).</summary>
    void ApplyTopics(IReadOnlyDictionary<MediaItem, PhotoFeatures> features)
    {
        var labels = _prompts.Get(PromptCategories.Topic);
        var model = _analyzer.Embedder.ModelId;
        var threshold = (float)_settings.Current.Ai.TopicThreshold;
        int tagged = 0;
        foreach (var v in _all)
            if (features.TryGetValue(v.Item, out var f) && f.HasEmbedding(model))
            {
                v.Topics = ZeroShot.Tags(f.Embedding!, labels, threshold);
                tagged++;
            }
        if (tagged == 0) return;

        var selected = SelectedTopic;
        var analysed = _all.Count(v => v.Item.Kind == MediaKind.Photo && (features.ContainsKey(v.Item) || v.Topics.Count > 0));
        Topics = _all.SelectMany(v => v.Topics).GroupBy(t => t).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => new TopicViewModel(g.Key, g.Count(), _ => { })).ToList();   // picking goes through PickTopicCommand
        if (Topics.FirstOrDefault(t => t.Label == selected) is { } keep) keep.Set(true);
        else IsAllTopics = true;
        TopicsNote = analysed < _photoCount ? $"{analysed} of {_photoCount} photos analysed. Find topics for the rest." : "";
        ApplyFilter();
    }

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
