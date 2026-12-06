using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentDialogs.Abstractions;

namespace SonyMediaManager.ViewModels;

/// <summary>One photo in the editor's filmstrip and its edit recipe.</summary>
public sealed class StripEntryViewModel(MediaItemViewModel vm, EditSettings settings) : ObservableObject
{
    public MediaItemViewModel Vm { get; } = vm;
    public EditSettings Settings { get; set; } = settings;
    public bool IsEdited => !Settings.IsDefault;
    public void Touch() => OnPropertyChanged(nameof(IsEdited));
}

/// <summary>
/// Per-photo editor (or batch look: one shared recipe for all photos). Owns the preview pipeline: decode the current photo
/// once at preview size, then re-render colour on every slider change, coalescing changes that arrive mid-render.
/// </summary>
public sealed partial class EditorViewModel : ObservableObject, IDisposable
{
    const int PreviewSide = 1800;

    readonly IImageLoader _loader;
    readonly IDialogService _dialogs;
    readonly IToastService _toasts;
    readonly ExportCoordinator _export;

    PixelImage? _base;            // upright preview-size pixels of the current photo, unedited
    string _baseKey = "";
    WriteableBitmap? _wb;
    byte[]? _scratch;             // render target, reused every frame (a fresh 8.6 MB array per slider tick churned the LOH)
    BitmapSource? _originalBmp;   // built on first compare
    bool _rendering, _renderPending;
    CancellationTokenSource? _loadCts;

    public EditorViewModel(AdjustViewModel adjust, IImageLoader loader, IDialogService dialogs, IToastService toasts, ExportCoordinator export)
    {
        Adjust = adjust; _loader = loader; _dialogs = dialogs; _toasts = toasts; _export = export;
        adjust.Changed += reload =>
        {
            if (Current == null) return;
            if (IsBatch) foreach (var x in Strip) x.Touch(); else Current.Touch();
            if (reload) _ = LoadBaseAsync(); else RequestRender();
        };
    }

    public AdjustViewModel Adjust { get; }
    public ObservableCollection<StripEntryViewModel> Strip { get; } = new();
    public bool IsBatch { get; private set; }

    [ObservableProperty] StripEntryViewModel? _current;
    [ObservableProperty] ImageSource? _previewImage;
    [ObservableProperty] string _infoText = "";
    [ObservableProperty] string? _busyText;
    [ObservableProperty] bool _isComparing;

    public string Title => Current == null ? "Edit" : IsBatch ? $"Batch look — {Strip.Count} photos" : $"Edit — {Current.Vm.Name}";
    public string BarTitle => IsBatch ? "Batch look" : "Edit";
    public string BarSubtitle => Current == null ? "" : IsBatch
        ? $"{Strip.Count} photos · previewing {Current.Vm.Name} ({Strip.IndexOf(Current) + 1} of {Strip.Count})"
        : $"{Current.Vm.Name} · {Strip.IndexOf(Current) + 1} of {Strip.Count}";

    public bool ShowRotate => !IsBatch;
    public bool ShowSync => !IsBatch && Strip.Count > 1;
    public bool ShowExportOne => !IsBatch && Strip.Count > 1;
    public string ExportAllText => IsBatch ? $"Apply to {Strip.Count} photos and export…"
        : Strip.Count == 1 ? "Export photo…" : $"Export all {Strip.Count} photos…";

    /// <param name="batch">Batch mode: one shared look for every photo (browse the strip to check it on different shots).</param>
    public void Load(IEnumerable<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch)
    {
        IsBatch = batch;
        var shared = new EditSettings();
        foreach (var vm in photos) Strip.Add(new StripEntryViewModel(vm, batch ? shared : new EditSettings()));
        Current = Strip.FirstOrDefault(e => e.Vm == start) ?? Strip.FirstOrDefault();
    }

    public void Dispose() { _loadCts?.Cancel(); Adjust.Dispose(); }

    partial void OnCurrentChanged(StripEntryViewModel? value)
    {
        OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(BarSubtitle));
        if (value == null) return;
        Adjust.Bind(value.Settings, value.Vm.Item.HasRaw, value.Vm.Item.HasJpeg);
        _ = LoadBaseAsync();
    }

    partial void OnIsComparingChanged(bool value)
    {
        if (value && _base != null) { _originalBmp ??= _base.ToBitmap(); PreviewImage = _originalBmp; }
        else if (!value) PreviewImage = _wb;
    }

    // ---------------------------------------------------------------- loading

    async Task LoadBaseAsync()
    {
        if (Current is not { } entry) return;
        var s = entry.Settings.Clone();
        var mode = SourceModes.Effective(entry.Vm.Item, s.Source);
        var key = $"{entry.Vm.Item.Key}|{s.Rotation}|{mode}";
        if (key == _baseKey && _base != null) { RequestRender(); return; }

        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        bool newPhoto = _baseKey.Split('|')[0] != entry.Vm.Item.Key;
        BusyText = SourceModes.IsRaw(mode) && _loader.HasRawDeveloper ? "Developing RAW…" : "Loading…";
        if (newPhoto) PreviewImage = entry.Vm.Thumbnail;
        try
        {
            var img = await Task.Run(() => _loader.Load(entry.Vm.Item, s, PreviewSide, cts.Token), cts.Token);
            if (cts.IsCancellationRequested || entry != Current) return;
            _base = img;
            _baseKey = key;
            _originalBmp = null;
            _wb = new WriteableBitmap(img.Width, img.Height, 96, 96, PixelFormats.Bgra32, null);
            InfoText = $"{entry.Vm.Name} · {SourceModes.ShortName(mode)} · preview {img.Width}×{img.Height}";
            BusyText = null;
            if (newPhoto || SourceModes.IsRaw(mode)) Adjust.SetPreviewBase(img);
            RequestRender();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BusyText = null;
            if (entry == Current) await _dialogs.ErrorAsync($"Couldn't open {entry.Vm.Name}.", ex);
        }
    }

    // ---------------------------------------------------------------- rendering

    void RequestRender()
    {
        if (_base == null || _wb == null) return;
        if (_rendering) { _renderPending = true; return; }
        _ = RenderLoop();
    }

    async Task RenderLoop()
    {
        _rendering = true;
        try
        {
            do
            {
                _renderPending = false;
                var src = _base!; var wb = _wb!;
                var s = Current!.Settings.Clone();
                var lut = Adjust.Luts.Find(s.LutPath);
                if (_scratch == null || _scratch.Length != src.Pixels.Length) _scratch = GC.AllocateUninitializedArray<byte>(src.Pixels.Length);
                var px = _scratch;
                await Task.Run(() => ColorEngine.Apply(src.Pixels, px, src.Width, src.Height, src.Stride, s, lut));
                if (src != _base || wb != _wb) continue; // photo changed meanwhile
                wb.WritePixels(new Int32Rect(0, 0, src.Width, src.Height), px, src.Stride, 0);
                if (!IsComparing) PreviewImage = wb;
            } while (_renderPending && _base != null);
        }
        finally { _rendering = false; }
    }

    // ---------------------------------------------------------------- commands

    [RelayCommand] Task RotateLeft() => Rotate(270);
    [RelayCommand] Task RotateRight() => Rotate(90);

    Task Rotate(int by)
    {
        if (Current == null || IsBatch) return Task.CompletedTask;
        Current.Settings.Rotation = (Current.Settings.Rotation + by) % 360;
        Current.Touch();
        return LoadBaseAsync();
    }

    [RelayCommand]
    Task Reset()
    {
        if (Current == null) return Task.CompletedTask;
        var fresh = new EditSettings { Source = Current.Settings.Source };
        if (IsBatch) foreach (var x in Strip) { x.Settings = fresh; x.Touch(); }
        else { Current.Settings = fresh; Current.Touch(); }
        Adjust.Bind(Current.Settings, Current.Vm.Item.HasRaw, Current.Vm.Item.HasJpeg);
        return LoadBaseAsync();
    }

    [RelayCommand]
    async Task Sync()
    {
        if (Current is not { } cur) return;
        var others = Strip.Where(x => x != cur).ToList();
        if (!await _dialogs.ConfirmAsync($"Copy this photo's source, look and sliders to the other {others.Count} photos? Each keeps its own rotation.",
                                         "Copy look to all")) return;
        foreach (var o in others) { o.Settings.CopyLookFrom(cur.Settings); o.Touch(); }
        _toasts.ShowSuccess($"Look copied to {others.Count} photos.", "Synced");
    }

    [RelayCommand] void Previous() => Step(-1);
    [RelayCommand] void Next() => Step(+1);
    void Step(int d) { if (Current != null) Current = Strip[Math.Clamp(Strip.IndexOf(Current) + d, 0, Strip.Count - 1)]; }

    [RelayCommand]
    async Task ExportOne()
    {
        if (Current == null) return;
        var o = await _dialogs.AskExportOptionsAsync("Export this photo", Current.Vm.Name);
        if (o != null) await _export.RunAsync([Job(Current)], o);
    }

    [RelayCommand]
    async Task ExportAll()
    {
        var o = await _dialogs.AskExportOptionsAsync($"Export {Strip.Count} photos",
            IsBatch ? "The same look is applied to every photo." : "Each photo is exported with its own settings.");
        if (o != null) await _export.RunAsync(Strip.Select(Job).ToList(), o);
    }

    ExportJob Job(StripEntryViewModel e) => new(e.Vm.Item, e.Settings.Clone(), Adjust.Luts.Find(e.Settings.LutPath));
}
