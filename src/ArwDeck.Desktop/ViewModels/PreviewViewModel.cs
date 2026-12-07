using System.ComponentModel;

using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArwDeck.ViewModels;

public enum PreviewPanel { None, Info, Edit }

/// <summary>One line of the info panel; <see cref="IsHeader"/> rows start a section.</summary>
public sealed record InfoRow(string Label, string Value = "", bool IsHeader = false);

/// <summary>
/// Viewer for photos and clips with prev/next and delete, plus a side panel: Info (EXIF details) or Edit (quick edit of the
/// photo shown, same adjust panel and render pipeline as the editor window, created on first use).
/// </summary>
public sealed partial class PreviewViewModel : ObservableObject, IDisposable
{
    readonly IReadOnlyList<MediaItemViewModel> _items;
    readonly IPhotoMetadataReader _metadata;
    readonly Func<EditorViewModel> _editorFactory;
    readonly IShellService _shell;
    int _loadId;

    public PreviewViewModel(IReadOnlyList<MediaItemViewModel> items, int index,
                            IPhotoMetadataReader metadata, Func<EditorViewModel> editorFactory, IShellService shell)
    {
        _items = items; _metadata = metadata; _editorFactory = editorFactory; _shell = shell;
        _index = Math.Max(0, index);
    }

    [ObservableProperty] int _index;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DisplayImage))] Bitmap? _photo;
    [ObservableProperty] Uri? _videoSource;
    [ObservableProperty] bool _isPlaying;
    [ObservableProperty] string _message = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPanelOpen), nameof(IsInfo), nameof(IsEdit), nameof(DisplayImage))]
    PreviewPanel _panel;
    [ObservableProperty] IReadOnlyList<InfoRow> _info = [];

    /// <summary>Quick-edit state; null until Edit is opened the first time.</summary>
    [ObservableProperty] EditorViewModel? _editor;

    public MediaItemViewModel? Current => _items.Count == 0 ? null : _items[Index];
    public bool IsPhoto => Current?.Item.Kind == MediaKind.Photo;
    public bool IsVideo => VideoSource != null;
    public bool CanDelete => Current?.Item.CanDelete == true;
    public bool IsPanelOpen => Panel != PreviewPanel.None;
    public bool IsInfo => Panel == PreviewPanel.Info;
    public bool IsEdit => Panel == PreviewPanel.Edit;
    public string Title => Current is { } c ? $"{c.Name} — {Index + 1}/{_items.Count}" : "Preview";
    public string Subtitle => $"{Index + 1} of {_items.Count}";
    public string Caption => Current?.Item is { } i
        ? $"{i.Badge} · {i.Taken:yyyy-MM-dd HH:mm:ss} · {ByteSize.Format(i.TotalBytes)} · {string.Join(", ", i.Files.Select(Path.GetFileName))}"
        : "";

    /// <summary>The edited render while editing a photo, otherwise the plain preview.</summary>
    public Bitmap? DisplayImage => IsEdit && IsPhoto && Editor?.PreviewImage is { } edited ? edited : Photo;

    /// <summary>Set when the user pressed Delete; the gallery performs the delete after the window closes.</summary>
    public MediaItemViewModel? DeleteRequested { get; private set; }
    public event Action? CloseRequested;

    partial void OnVideoSourceChanged(Uri? value) => OnPropertyChanged(nameof(IsVideo));

    partial void OnEditorChanged(EditorViewModel? oldValue, EditorViewModel? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= Editor_PropertyChanged;
        if (newValue != null) newValue.PropertyChanged += Editor_PropertyChanged;
    }

    void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.PreviewImage)) OnPropertyChanged(nameof(DisplayImage));
    }

    public Task ShowCurrentAsync() => ShowAsync(Index);

    async Task ShowAsync(int index)
    {
        if (_items.Count == 0) return;
        Index = (index + _items.Count) % _items.Count;
        var vm = _items[Index];
        int id = ++_loadId;

        foreach (var p in new[] { nameof(Current), nameof(IsPhoto), nameof(CanDelete), nameof(Title), nameof(Subtitle), nameof(Caption) })
            OnPropertyChanged(p);
        DeleteCommand.NotifyCanExecuteChanged();
        ToggleEditCommand.NotifyCanExecuteChanged();
        ShowEditCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        VideoSource = null;
        IsPlaying = false;
        Message = "";
        Photo = vm.Thumbnail; // instant low-res placeholder
        if (!IsPhoto && IsEdit) Panel = PreviewPanel.Info;   // clips can't be edited
        SyncEditor();
        _ = LoadInfoAsync(vm, id);

        if (vm.Item.Kind == MediaKind.Photo)
        {
            var src = await Task.Run(() => SkiaBitmaps.LoadPreview(vm.Item) is { } px ? ArwDeck.Controls.AvaloniaBitmaps.ToBitmap(px) : null);
            if (id != _loadId) return;
            if (src != null) Photo = src;
            else Message = "Could not decode this image.";
        }
        else
        {
            VideoSource = new Uri(vm.Item.PrimaryFile);
            IsPlaying = true;
        }
    }

    // ---------------------------------------------------------------- panel

    [RelayCommand]
    void ToggleInfo() => Panel = IsInfo ? PreviewPanel.None : PreviewPanel.Info;

    [RelayCommand(CanExecute = nameof(IsPhoto))]
    void ToggleEdit()
    {
        if (IsEdit) { Panel = PreviewPanel.None; return; }
        if (Editor == null)
        {
            var editor = _editorFactory();
            editor.Load(_items.Where(i => i.Item.Kind == MediaKind.Photo), Current, batch: false);
            Editor = editor;
        }
        Panel = PreviewPanel.Edit;
        SyncEditor();
    }

    [RelayCommand] void ClosePanel() => Panel = PreviewPanel.None;

    // Panel tabs: switch to, never toggle off
    [RelayCommand] void ShowInfo() => Panel = PreviewPanel.Info;
    [RelayCommand(CanExecute = nameof(IsPhoto))] void ShowEdit() { if (!IsEdit) ToggleEdit(); }

    /// <summary>The editor follows the photo shown (each photo keeps its own edits while the window is open).</summary>
    void SyncEditor()
    {
        if (Editor == null || !IsPhoto || !IsEdit) return; // don't decode for a hidden editor
        var entry = Editor.Strip.FirstOrDefault(e => e.Vm == Current);
        if (entry != null && entry != Editor.Current) Editor.Current = entry;
    }

    [RelayCommand(CanExecute = nameof(IsPhoto))]
    async Task Export()
    {
        if (Editor == null) ToggleEdit();
        await Editor!.ExportOneCommand.ExecuteAsync(null);
    }

    [RelayCommand] void Reveal() { if (Current != null) _shell.Reveal(Current.Item.PrimaryFile); }

    // ---------------------------------------------------------------- info

    async Task LoadInfoAsync(MediaItemViewModel vm, int id)
    {
        var item = vm.Item;
        var meta = item.Kind == MediaKind.Photo ? await Task.Run(() => _metadata.Read(item)) : null;
        if (id != _loadId) return;
        Info = BuildInfo(item, meta, video: null);
    }

    /// <summary>Clip opened: add what the player knows (length, frame size).</summary>
    public void OnMediaOpened(TimeSpan? duration, int width, int height)
    {
        Photo = null; // drop the placeholder frame
        if (Current is { } c) Info = BuildInfo(c.Item, null, (duration, width, height));
    }

    static IReadOnlyList<InfoRow> BuildInfo(MediaItem item, PhotoMetadata? m, (TimeSpan? duration, int w, int h)? video)
    {
        var rows = new List<InfoRow>();
        void Add(string label, object? value) { if (value is not null && value.ToString() is { Length: > 0 } s) rows.Add(new(label, s)); }

        rows.Add(new("Shot", IsHeader: true));
        Add("Name", item.DisplayName);
        Add("Type", item.Badge);
        Add("Taken", (m?.Taken ?? item.Taken).ToString("dddd, d MMMM yyyy  HH:mm:ss"));
        if (m?.Width is { } w && m.Height is { } h) Add("Dimensions", $"{w} × {h}  ({w * (long)h / 1e6:0.#} MP)");
        if (video is { } v)
        {
            if (v.w > 0) Add("Frame size", $"{v.w} × {v.h}");
            if (v.duration is { } d) Add("Length", d.ToString(d.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss"));
        }

        if (m != null && (m.Camera ?? m.Lens ?? m.Aperture ?? m.Shutter) != null)
        {
            rows.Add(new("Camera", IsHeader: true));
            Add("Camera", m.Camera);
            Add("Lens", m.Lens);
            Add("Focal length", m.FocalLength);
            Add("Aperture", m.Aperture);
            Add("Shutter", m.Shutter);
            Add("ISO", m.Iso);
            Add("Exposure comp.", m.ExposureBias);
            Add("Mode", m.ExposureProgram);
            Add("Metering", m.Metering);
            Add("White balance", m.WhiteBalance);
            Add("Flash", m.Flash);
            Add("Software", m.Software);
        }

        rows.Add(new("Files", IsHeader: true));
        foreach (var f in item.Files)
        {
            long size = 0;
            try { size = new FileInfo(f).Length; } catch { }
            Add(Path.GetFileName(f), ByteSize.Format(size));
        }
        Add("Total", ByteSize.Format(item.TotalBytes));
        Add("Folder", Path.GetDirectoryName(item.PrimaryFile));
        return rows;
    }

    // ---------------------------------------------------------------- navigation / playback / delete

    [RelayCommand] Task Previous() => ShowAsync(Index - 1);
    [RelayCommand] Task Next() => ShowAsync(Index + 1);
    [RelayCommand] void TogglePlay() { if (IsVideo) PlayExternal(); }

    /// <summary>Clips play in the system video player (the app has no built-in player on Linux / macOS).</summary>
    [RelayCommand] void PlayExternal() { if (Current != null) _shell.OpenUrl(Current.Item.PrimaryFile); }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    void Delete()
    {
        DeleteRequested = Current;
        CloseRequested?.Invoke();
    }

    public void OnMediaFailed(string error) =>
        Message = "Can't play this clip here (" + error + "). Use Play to open it in your video player.";

    public void Dispose() => Editor?.Dispose();
}
