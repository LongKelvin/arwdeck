using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ArwDeck.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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
    readonly PhotoAnalyzer _analyzer;
    readonly IPromptBank _prompts;
    readonly IAnalysisStore _store;

    PixelImage? _base;            // upright preview-size pixels of the current photo (rotated), unedited
    PixelImage? _view;            // _base with flip (and crop, unless the crop box is being edited): what the colour engine renders
    string _baseKey = "";
    WriteableBitmap? _wb, _wbSpare;   // double buffer: render into the spare, then swap, so the view always gets a new instance
    byte[]? _scratch;             // render target, reused every frame (a fresh 8.6 MB array per slider tick churned the LOH)
    Bitmap? _originalBmp;   // built on first compare
    bool _rendering, _renderPending;
    CancellationTokenSource? _loadCts;

    public EditorViewModel(AdjustViewModel adjust, IImageLoader loader, IDialogService dialogs, IToastService toasts, ExportCoordinator export,
                           PhotoAnalyzer analyzer, IPromptBank prompts, IAnalysisStore store)
    {
        Adjust = adjust; _loader = loader; _dialogs = dialogs; _toasts = toasts; _export = export;
        _analyzer = analyzer; _prompts = prompts; _store = store;
        adjust.Changed += reload =>
        {
            if (Current == null) return;
            if (IsBatch) foreach (var x in Strip) x.Touch(); else Current.Touch();
            if (reload) _ = LoadBaseAsync(); else RequestRender();
        };
        adjust.AutoRequested += AutoCurrentAsync;
    }

    public AdjustViewModel Adjust { get; }
    public ObservableCollection<StripEntryViewModel> Strip { get; } = new();
    public bool IsBatch { get; private set; }

    [ObservableProperty] StripEntryViewModel? _current;
    [ObservableProperty] Bitmap? _previewImage;
    [ObservableProperty] string _infoText = "";
    [ObservableProperty] string? _busyText;
    [ObservableProperty] bool _isComparing;

    // Viewport (never part of the recipe)
    [ObservableProperty] double _zoom = 1;                    // 1 = fit to window

    // Crop mode: the whole picture is shown with a draggable box; Apply commits it to the recipe, Cancel drops it
    [ObservableProperty] bool _isCropping;
    [ObservableProperty] CropRect _cropDraft = CropRect.Full;

    /// <summary>A tool to start once the first photo has loaded (the gallery's Edit menu: Crop, Rotate, Flip).</summary>
    public EditorTool StartTool { get; set; }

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

    /// <param name="batch">Batch mode: one shared look for every photo (browse the strip to check it on different shots).
    /// Per-photo mode opens each photo with its saved recipe and saves it again (batch looks are not saved per photo).</param>
    public void Load(IEnumerable<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch)
    {
        IsBatch = batch;
        var shared = new EditSettings();
        foreach (var vm in photos) Strip.Add(new StripEntryViewModel(vm, batch ? shared : Saved(vm) ?? new EditSettings()));
        Current = Strip.FirstOrDefault(e => e.Vm == start) ?? Strip.FirstOrDefault();
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _autoCts?.Cancel();
        foreach (var e in Strip) Persist(e);
        Adjust.Dispose();
    }

    // ---------------------------------------------------------------- saved edits

    EditSettings? Saved(MediaItemViewModel vm)
    {
        try { return _store.GetEdit(PhotoIdentity.Of(vm.Item)); }
        catch (Exception) { return null; } // an unreadable store must never stop the editor
    }

    /// <summary>Saves a photo's recipe (a reset one is removed). Batch looks are shared, not per photo: not saved.</summary>
    void Persist(StripEntryViewModel e)
    {
        if (IsBatch) return;
        try { _store.PutEdit(PhotoIdentity.Of(e.Vm.Item), e.Settings); }
        catch (Exception) { }
    }

    partial void OnCurrentChanged(StripEntryViewModel? oldValue, StripEntryViewModel? newValue)
    {
        if (oldValue != null) Persist(oldValue);
        Adjust.AutoText = null;
    }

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
            _wb = _wbSpare = null;      // new photo: fresh bitmaps
            RebuildView();
            InfoText = $"{entry.Vm.Name} · {SourceModes.ShortName(mode)} · preview {_view!.Width}×{_view.Height}";
            BusyText = null;
            RefreshGeometryCommands();
            if (newPhoto || SourceModes.IsRaw(mode)) Adjust.SetPreviewBase(img);
            RequestRender();
            RunStartTool();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BusyText = null;
            if (entry == Current) await _dialogs.ErrorAsync($"Couldn't open {entry.Vm.Name}.", ex);
        }
    }

    void RunStartTool()
    {
        var tool = StartTool;
        StartTool = EditorTool.None;
        switch (tool)
        {
            case EditorTool.Crop: ToggleCrop(); break;
            case EditorTool.RotateLeft: _ = RotateLeft(); break;
            case EditorTool.RotateRight: _ = RotateRight(); break;
            case EditorTool.FlipHorizontal: FlipHorizontal(); break;
            case EditorTool.FlipVertical: FlipVertical(); break;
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
        if (_wb == null || _wb.PixelSize.Width != _view.Width || _wb.PixelSize.Height != _view.Height)
        {
            _wb = AvaloniaBitmaps.NewWriteable(_view.Width, _view.Height);
            _wbSpare = AvaloniaBitmaps.NewWriteable(_view.Width, _view.Height);
        }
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
                var src = _view!; var wb = _wbSpare!;   // never the bitmap on screen
                var s = Current!.Settings.Clone();
                var lut = Adjust.Luts.Find(s.LutPath);
                if (_scratch == null || _scratch.Length != src.Pixels.Length) _scratch = GC.AllocateUninitializedArray<byte>(src.Pixels.Length);
                var px = _scratch;
                await Task.Run(() => ColorEngine.Apply(src.Pixels, px, src.Width, src.Height, src.Stride, s, lut));
                if (src != _view || wb != _wbSpare) continue; // photo or geometry changed meanwhile: render the new one
                wb.Write(px, src.Width, src.Height);
                (_wb, _wbSpare) = (wb, _wb);
                if (!IsComparing) PreviewImage = _wb;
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

    // ---------------------------------------------------------------- auto edit

    const int AutoSide = 1024; // enough for the histogram; the scene comes from the cached embedding when there is one

    /// <summary>Tone from the pixels the photo will be edited from (its source, rotation, flip and crop); scene from CLIP.</summary>
    AutoEditResult Suggest(MediaItem item, PixelImage toneSource, IReadOnlyList<CubeLut> luts, CancellationToken ct)
    {
        var tone = ToneStats.Measure(toneSource);
        float[]? embedding = null;
        var embedder = _analyzer.Embedder;
        if (embedder.IsAvailable)
            embedding = _analyzer.Cached(item) is { } f && f.HasEmbedding(embedder.ModelId) ? f.Embedding : embedder.Embed(toneSource, ct);
        return AutoEdit.Suggest(tone, embedding, _prompts.Get(PromptCategories.Scene), luts);
    }

    void ApplyAuto(StripEntryViewModel entry, AutoEditResult r)
    {
        r.ApplyTo(entry.Settings);
        if (IsBatch) foreach (var x in Strip) x.Touch(); else entry.Touch();
        Persist(entry);
        if (entry != Current) return;
        Adjust.Bind(entry.Settings, entry.Vm.Item.HasRaw, entry.Vm.Item.HasJpeg);
        Adjust.AutoText = r.Describe();
        RequestRender();
    }

    /// <summary>The Auto button: the photo on screen (in batch mode the shared look, judged on this photo).</summary>
    async Task AutoCurrentAsync()
    {
        if (Current is not { } entry || _view is not { } view) return;
        try
        {
            var luts = await Adjust.LutsAsync();
            var r = await Task.Run(() => Suggest(entry.Vm.Item, view, luts, CancellationToken.None));
            if (entry == Current) ApplyAuto(entry, r);
        }
        catch (Exception ex) { await _dialogs.ErrorAsync("Auto edit failed.", ex); }
    }

    CancellationTokenSource? _autoCts;

    /// <summary>
    /// "Auto edit" from the gallery: every photo in the strip gets its own auto settings, behind a cancellable progress
    /// dialog. Photos finished before a cancel keep theirs. Each is then reviewed and tweaked like any edit.
    /// </summary>
    public async Task AutoEditAllAsync()
    {
        if (IsBatch || Strip.Count <= 1) { await AutoCurrentAsync(); return; }
        var entries = Strip.ToList();
        var luts = await Adjust.LutsAsync();
        var dlg = await _dialogs.ShowProgressAsync($"Auto editing {entries.Count} photos", $"0 of {entries.Count}", cancellable: true);
        _autoCts = CancellationTokenSource.CreateLinkedTokenSource(dlg.CancellationToken);
        var ct = _autoCts.Token;
        int shown = 0, edited = 0, failed = 0; // shown: UI thread; edited / failed: counted by the workers
        var progress = new Progress<(StripEntryViewModel Entry, AutoEditResult? Result)>(p =>
        {
            if (p.Result != null) ApplyAuto(p.Entry, p.Result);
            shown++;
            dlg.Report(shown * 100.0 / entries.Count, $"{shown} of {entries.Count}");
        });
        IProgress<(StripEntryViewModel, AutoEditResult?)> report = progress;
        try
        {
            await Task.Run(() => Parallel.ForEach(entries, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, e =>
            {
                try
                {
                    var s = e.Settings.Clone();
                    var img = _loader.Load(e.Vm.Item, s, AutoSide, ct).WithGeometry(s);
                    report.Report((e, Suggest(e.Vm.Item, img, luts, ct)));
                    Interlocked.Increment(ref edited);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { Interlocked.Increment(ref failed); report.Report((e, null)); }
            }), ct);
        }
        catch (OperationCanceledException) { }
        finally { await dlg.CloseAsync(); }

        var msg = $"{edited} photo(s) auto edited" + (failed > 0 ? $", {failed} couldn't be read" : "") +
                  (ct.IsCancellationRequested ? " (stopped)" : "") + ". Review each one; Reset (Ctrl+0) undoes a photo.";
        _toasts.ShowSuccess(msg, "Auto edit");
    }
}

/// <summary>What the editor starts with when opened from the gallery's Edit menu.</summary>
public enum EditorTool { None, Crop, RotateLeft, RotateRight, FlipHorizontal, FlipVertical }
