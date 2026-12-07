using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentDialogs.Abstractions;

namespace ArwDeck.ViewModels;

/// <summary>One photo in the editor's filmstrip and its edit recipe.</summary>
public sealed class StripEntryViewModel(MediaItemViewModel vm, EditSettings settings) : ObservableObject
{
    public MediaItemViewModel Vm { get; } = vm;
    public EditSettings Settings { get; set; } = settings;
    /// <summary>Undo / redo of this photo's rotate, flip and crop (each photo keeps its own).</summary>
    public EditHistory<GeometryState> History { get; } = new();
    public bool IsEdited => !Settings.IsDefault;
    public void Touch() => OnPropertyChanged(nameof(IsEdited));
}

/// <summary>
/// Per-photo editor (or batch look: one shared recipe for all photos). Owns the preview pipeline: decode the current photo
/// once at preview size, then re-render colour on every slider change, coalescing changes that arrive mid-render.
/// Flip and crop are cheap pixel operations on that decoded base (no reload); rotate changes the base, so it reloads.
/// </summary>
public sealed partial class EditorViewModel : ObservableObject, IDisposable
{
    const int PreviewSide = 1800;
    public const double MaxZoom = 12;
    const double ZoomStep = 1.25;

    readonly IImageLoader _loader;
    readonly IDialogService _dialogs;
    readonly IToastService _toasts;
    readonly ExportCoordinator _export;

    PixelImage? _base;            // upright preview-size pixels of the current photo (rotated), unedited
    PixelImage? _view;            // _base with flip (and crop, unless the crop box is being edited): what the colour engine renders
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

    // Viewport (never part of the recipe)
    [ObservableProperty] double _zoom = 1;                    // 1 = fit to window

    // Crop mode: the whole picture is shown with a draggable box; Apply commits it to the recipe, Cancel drops it
    [ObservableProperty] bool _isCropping;
    [ObservableProperty] CropRect _cropDraft = CropRect.Full;

    public string ZoomText => Zoom <= 1.0001 ? "Fit" : $"{Zoom * 100:0}%";

    public string Title => Current == null ? "Edit" : IsBatch ? $"Batch look — {Strip.Count} photos" : $"Edit — {Current.Vm.Name}";
    public string BarTitle => IsBatch ? "Batch look" : "Edit";
    public string BarSubtitle => Current == null ? "" : IsBatch
        ? $"{Strip.Count} photos · previewing {Current.Vm.Name} ({Strip.IndexOf(Current) + 1} of {Strip.Count})"
        : $"{Current.Vm.Name} · {Strip.IndexOf(Current) + 1} of {Strip.Count}";

    /// <summary>Rotate / flip / crop / undo are per photo, so not in batch mode (one shared look).</summary>
    public bool ShowGeometry => !IsBatch;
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
        IsCropping = false;
        Zoom = 1;
        RefreshGeometryCommands();
        if (value == null) return;
        Adjust.Bind(value.Settings, value.Vm.Item.HasRaw, value.Vm.Item.HasJpeg);
        _ = LoadBaseAsync();
    }

    partial void OnIsComparingChanged(bool value)
    {
        if (value && _view != null) { _originalBmp ??= _view.ToBitmap(); PreviewImage = _originalBmp; }
        else if (!value) PreviewImage = _wb;
    }

    partial void OnZoomChanged(double value)
    {
        OnPropertyChanged(nameof(ZoomText));
        ZoomInCommand.NotifyCanExecuteChanged(); ZoomOutCommand.NotifyCanExecuteChanged(); ZoomFitCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsCroppingChanged(bool value)
    {
        // The box is edited on the whole (flipped) picture; leaving crop mode shows the result.
        RebuildView();
        RequestRender();
        RefreshGeometryCommands();
    }

    // ---------------------------------------------------------------- loading

    async Task LoadBaseAsync()
    {
        if (Current is not { } entry) return;
        var s = entry.Settings.Clone();
        var mode = SourceModes.Effective(entry.Vm.Item, s.Source);
        var key = $"{entry.Vm.Item.Key}|{s.Rotation}|{mode}";
        if (key == _baseKey && _base != null) { RebuildView(); RequestRender(); return; }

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
            _wb = null;                 // new photo: always a fresh bitmap, so the view swaps to it
            RebuildView();
            InfoText = $"{entry.Vm.Name} · {SourceModes.ShortName(mode)} · preview {_view!.Width}×{_view.Height}";
            BusyText = null;
            RefreshGeometryCommands();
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

    /// <summary>
    /// Recomputes what the colour engine renders from the decoded base and the current photo's flip and crop.
    /// While the crop box is open the crop is left out, so the box can be dragged over the whole picture.
    /// Keeps the bitmap when the size is unchanged (a slider tick should not swap it).
    /// </summary>
    void RebuildView()
    {
        if (_base == null || Current == null) return;
        var s = Current.Settings;
        _view = _base.WithGeometry(new EditSettings { FlipH = s.FlipH, FlipV = s.FlipV, Crop = IsCropping ? CropRect.Full : s.Crop });
        _originalBmp = null;
        if (_wb == null || _wb.PixelWidth != _view.Width || _wb.PixelHeight != _view.Height)
            _wb = new WriteableBitmap(_view.Width, _view.Height, 96, 96, PixelFormats.Bgra32, null);
    }

    void RequestRender()
    {
        if (_view == null || _wb == null) return;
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
                var src = _view!; var wb = _wb!;
                var s = Current!.Settings.Clone();
                var lut = Adjust.Luts.Find(s.LutPath);
                if (_scratch == null || _scratch.Length != src.Pixels.Length) _scratch = GC.AllocateUninitializedArray<byte>(src.Pixels.Length);
                var px = _scratch;
                await Task.Run(() => ColorEngine.Apply(src.Pixels, px, src.Width, src.Height, src.Stride, s, lut));
                if (src != _view || wb != _wb) continue; // photo or geometry changed meanwhile: render the new one
                wb.WritePixels(new Int32Rect(0, 0, src.Width, src.Height), px, src.Stride, 0);
                if (!IsComparing) PreviewImage = wb;
            } while (_renderPending && _view != null);
        }
        finally { _rendering = false; }
    }

    // ---------------------------------------------------------------- commands

    // ---- geometry: rotate, flip, crop (per photo, undoable)

    /// <summary>Photo-level geometry edits are open: a photo is loaded, not in batch mode, and the crop box is closed.</summary>
    bool CanEditGeometry() => Current != null && !IsBatch && _base != null && !IsCropping;

    /// <summary>Remembers the geometry as it is now, before a change (clears redo).</summary>
    void RecordUndo()
    {
        Current!.History.Push(GeometryState.From(Current.Settings));
        RefreshGeometryCommands();
    }

    /// <summary>Re-evaluates every command that depends on the current photo, its history, or the crop mode.</summary>
    void RefreshGeometryCommands()
    {
        foreach (var c in new IRelayCommand[] { RotateLeftCommand, RotateRightCommand, FlipHorizontalCommand, FlipVerticalCommand,
                                                ToggleCropCommand, UndoCommand, RedoCommand })
            c.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanEditGeometry))] Task RotateLeft() => Rotate(270);
    [RelayCommand(CanExecute = nameof(CanEditGeometry))] Task RotateRight() => Rotate(90);

    /// <param name="by">Clockwise degrees as the user sees the picture (90 or 270).</param>
    Task Rotate(int by)
    {
        if (!CanEditGeometry()) return Task.CompletedTask;
        var s = Current!.Settings;
        RecordUndo();
        // Rotation is applied before the flip. A single mirror turns the picture the other way round, so compensate
        // to keep "rotate right" clockwise on screen. The crop box turns with the picture.
        int step = s.FlipH ^ s.FlipV ? -by : by;
        s.Rotation = ((s.Rotation + step) % 360 + 360) % 360;
        s.Crop = s.Crop.Rotated(by);
        Current.Touch();
        return LoadBaseAsync();
    }

    [RelayCommand(CanExecute = nameof(CanEditGeometry))]
    void FlipHorizontal()
    {
        if (!CanEditGeometry()) return;
        var s = Current!.Settings;
        RecordUndo();
        s.FlipH = !s.FlipH;
        s.Crop = s.Crop.FlippedHorizontally();
        GeometryChanged();
    }

    [RelayCommand(CanExecute = nameof(CanEditGeometry))]
    void FlipVertical()
    {
        if (!CanEditGeometry()) return;
        var s = Current!.Settings;
        RecordUndo();
        s.FlipV = !s.FlipV;
        s.Crop = s.Crop.FlippedVertically();
        GeometryChanged();
    }

    void GeometryChanged()
    {
        Current!.Touch();
        RebuildView();
        RequestRender();
    }

    // ---- crop

    /// <summary>The crop tool: opens the box on the whole picture (starting from the current crop), or drops it again.</summary>
    [RelayCommand(CanExecute = nameof(CanToggleCrop))]
    void ToggleCrop()
    {
        if (IsCropping) { CancelCrop(); return; }
        if (!CanEditGeometry()) return;
        CropDraft = Current!.Settings.Crop;
        Zoom = 1;
        IsCropping = true;
    }
    bool CanToggleCrop() => IsCropping || CanEditGeometry();

    [RelayCommand]
    void ApplyCrop()
    {
        if (!IsCropping || Current == null) return;
        var crop = CropDraft.Clamped();
        if (crop.IsFull) crop = CropRect.Full;
        if (crop != Current.Settings.Crop)
        {
            RecordUndo();
            Current.Settings.Crop = crop;
            Current.Touch();
        }
        Zoom = 1;
        IsCropping = false;     // rebuilds the view with the new crop
    }

    [RelayCommand] void CancelCrop() => IsCropping = false;

    /// <summary>Selects the whole picture again (applying that removes the crop).</summary>
    [RelayCommand] void ResetCropBox() => CropDraft = CropRect.Full;

    // ---- undo / redo

    bool CanUndo() => Current is { } c && !IsBatch && !IsCropping && c.History.CanUndo;
    bool CanRedo() => Current is { } c && !IsBatch && !IsCropping && c.History.CanRedo;

    [RelayCommand(CanExecute = nameof(CanUndo))] Task Undo() => Travel(undo: true);
    [RelayCommand(CanExecute = nameof(CanRedo))] Task Redo() => Travel(undo: false);

    Task Travel(bool undo)
    {
        if (undo ? !CanUndo() : !CanRedo()) return Task.CompletedTask;
        var entry = Current!;
        var now = GeometryState.From(entry.Settings);
        if (!(undo ? entry.History.TryUndo(now, out var target) : entry.History.TryRedo(now, out target))) return Task.CompletedTask;
        target.ApplyTo(entry.Settings);
        entry.Touch();
        RefreshGeometryCommands();
        if (target.Rotation != now.Rotation) return LoadBaseAsync();   // a different base picture: reload (rebuilds the view)
        RebuildView();
        RequestRender();
        return Task.CompletedTask;
    }

    // ---- zoom (the viewport only: never part of the recipe)

    [RelayCommand(CanExecute = nameof(CanZoomIn))] void ZoomIn() => Zoom = Math.Min(MaxZoom, Zoom * ZoomStep);
    [RelayCommand(CanExecute = nameof(CanZoomOut))] void ZoomOut() => Zoom = Math.Max(1, Zoom / ZoomStep);
    [RelayCommand(CanExecute = nameof(CanZoomFit))] void ZoomFit() => Zoom = 1;
    bool CanZoomIn() => Zoom < MaxZoom - 0.0001;
    bool CanZoomOut() => Zoom > 1.0001;
    bool CanZoomFit() => Zoom > 1.0001;

    [RelayCommand]
    Task Reset()
    {
        if (Current == null) return Task.CompletedTask;
        IsCropping = false;
        if (!IsBatch && !GeometryState.From(Current.Settings).Equals(GeometryState.From(new EditSettings()))) RecordUndo(); // the geometry reset can be undone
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
        if (!await _dialogs.ConfirmAsync($"Copy this photo's source, look and sliders to the other {others.Count} photos? Each keeps its own rotation, flip and crop.",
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
