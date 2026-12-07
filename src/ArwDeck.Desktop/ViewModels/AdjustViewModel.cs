using System.Collections.ObjectModel;

using Avalonia.Media;
using Avalonia.Media.Imaging;
using ArwDeck.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArwDeck.ViewModels;

/// <summary>One look tile (None or a LUT) with a small preview rendered on the current photo.</summary>
public sealed partial class LookViewModel(string name, CubeLut? lut, string category) : ObservableObject
{
    public string Name { get; } = name;
    public CubeLut? Lut { get; } = lut;
    public string Category { get; } = category;
    [ObservableProperty] Bitmap? _preview;
}

/// <summary>A labelled slider bound to one <see cref="EditSettings"/> value. Double-click the label resets it.</summary>
public sealed partial class SliderViewModel : ObservableObject
{
    readonly Func<EditSettings, double> _get;
    readonly Action<EditSettings, double> _set;
    readonly AdjustViewModel _owner;

    public SliderViewModel(AdjustViewModel owner, Geometry icon, string label, double min, double max,
                           Func<EditSettings, double> get, Action<EditSettings, double> set,
                           string format = "+0;-0;0", double @default = 0)
    {
        _owner = owner; Icon = icon; Label = label; Min = min; Max = max; _get = get; _set = set; Format = format; Default = @default;
    }

    public Geometry Icon { get; }
    public string Label { get; }
    public double Min { get; }
    public double Max { get; }
    public string Format { get; }
    public double Default { get; }
    public double SmallChange => (Max - Min) / 200;
    public double LargeChange => (Max - Min) / 20;

    public double Value
    {
        get => _get(_owner.Settings);
        set
        {
            var v = Math.Round(value, 2);
            if (v == Value) return;
            _set(_owner.Settings, v);
            OnPropertyChanged(); OnPropertyChanged(nameof(ValueText));
            _owner.RaiseChanged(reload: false);
        }
    }

    public string ValueText => Value.ToString(Format);

    [RelayCommand] void Reset() => Value = Default;

    /// <summary>Settings object swapped: re-read without raising a change.</summary>
    internal void Refresh() { OnPropertyChanged(nameof(Value)); OnPropertyChanged(nameof(ValueText)); }
}

public sealed partial class SourceOptionViewModel(SourceMode mode, string label, Action<OptionViewModel> picked) : OptionViewModel(picked)
{
    public SourceMode Mode { get; } = mode;
    public string Label { get; } = label;
    [ObservableProperty] bool _isEnabled = true;
}

/// <summary>
/// Source + look + sliders for one <see cref="EditSettings"/>. Shared by the editor and batch looks.
/// Raises <see cref="Changed"/> (reload = true when the photo must be decoded again, e.g. source changed).
/// </summary>
public sealed partial class AdjustViewModel : ObservableObject, IDisposable
{
    readonly ILutLibrary _lutLibrary;
    readonly IImageLoader _loader;
    readonly IDialogService _dialogs;
    readonly IToastService _toasts;
    readonly ISettingsStore _settings;
    bool _suppress, _hasRaw, _hasJpeg;
    PixelImage? _previewBase;
    int _previewGen;

    public AdjustViewModel(ILutLibrary lutLibrary, IImageLoader loader, IDialogService dialogs, IToastService toasts, ISettingsStore settings)
    {
        _lutLibrary = lutLibrary; _loader = loader; _dialogs = dialogs; _toasts = toasts; _settings = settings;
        Sources =
        [
            new(SourceMode.CameraJpeg, "Camera JPG", PickSource),
            new(SourceMode.RawMatched, "RAW matched", PickSource),
            new(SourceMode.RawStock, "RAW stock", PickSource),
        ];
        Strength = new(this, Theming.EditIcons.Strength, "Strength", 0, 100, s => s.LutStrength, (s, v) => s.LutStrength = v, "0'%'", 100);
        LightSliders =
        [
            new(this, Theming.EditIcons.Exposure, "Exposure", -3, 3, s => s.Exposure, (s, v) => s.Exposure = v, "+0.00;-0.00;0.00"),
            new(this, Theming.EditIcons.Contrast, "Contrast", -100, 100, s => s.Contrast, (s, v) => s.Contrast = v),
            new(this, Theming.EditIcons.Highlights, "Highlights", -100, 100, s => s.Highlights, (s, v) => s.Highlights = v),
            new(this, Theming.EditIcons.Shadows, "Shadows", -100, 100, s => s.Shadows, (s, v) => s.Shadows = v),
            new(this, Theming.EditIcons.Whites, "Whites", -100, 100, s => s.Whites, (s, v) => s.Whites = v),
            new(this, Theming.EditIcons.Blacks, "Blacks", -100, 100, s => s.Blacks, (s, v) => s.Blacks = v),
        ];
        ColourSliders =
        [
            new(this, Theming.EditIcons.Temperature, "Temperature", -100, 100, s => s.Temperature, (s, v) => s.Temperature = v),
            new(this, Theming.EditIcons.Tint, "Tint", -100, 100, s => s.Tint, (s, v) => s.Tint = v),
            new(this, Theming.EditIcons.Vibrance, "Vibrance", -100, 100, s => s.Vibrance, (s, v) => s.Vibrance = v),
            new(this, Theming.EditIcons.Saturation, "Saturation", -100, 100, s => s.Saturation, (s, v) => s.Saturation = v),
        ];
        lutLibrary.Changed += OnLutsChanged;
        _ = ReloadLooksAsync();
    }

    void OnLutsChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ReloadLooksAsync());
    public void Dispose() => _lutLibrary.Changed -= OnLutsChanged;

    public EditSettings Settings { get; private set; } = new();
    public event Action<bool>? Changed;

    public IReadOnlyList<SourceOptionViewModel> Sources { get; }
    public SliderViewModel Strength { get; }
    public IReadOnlyList<SliderViewModel> LightSliders { get; }
    public IReadOnlyList<SliderViewModel> ColourSliders { get; }
    public ObservableCollection<LookViewModel> Looks { get; } = new();
    /// <summary>Looks grouped by group (yours, default, brands), filtered by <see cref="SelectedGroup"/>.</summary>
    public ObservableCollection<LookViewModel> LooksView { get; } = new();

    /// <summary>"None" and the chosen look always stay visible, whatever group is filtered.</summary>
    bool IsVisible(LookViewModel l) => SelectedGroup is not { IsAll: false } || l.Lut == null || l.Category == SelectedGroup.Key || l == SelectedLook;

    /// <summary>Brings <see cref="LooksView"/> in line with the filter by removing / inserting (never a reset, which would drop the selection).</summary>
    void RefreshLooksView()
    {
        var target = Looks.Where(IsVisible).ToList();
        var keep = target.ToHashSet();
        for (int i = LooksView.Count - 1; i >= 0; i--) if (!keep.Contains(LooksView[i])) LooksView.RemoveAt(i);
        for (int i = 0; i < target.Count; i++) if (i >= LooksView.Count || LooksView[i] != target[i]) LooksView.Insert(i, target[i]);
    }

    /// <summary>The group filter: "All looks", then My groups / Default / Brands (the picker shows those as sections).</summary>
    public ObservableCollection<LookGroupOption> GroupOptions { get; } = new() { LookGroupOption.All };
    [ObservableProperty] LookGroupOption? _selectedGroup = LookGroupOption.All;
    bool _groupChosen;            // the user picked a group in this editor: stop applying the Settings default
    string? _groupToSelect;       // a group just added: select it once the reload has put it in the list
    partial void OnSelectedGroupChanged(LookGroupOption? value)
    {
        if (!_suppress) _groupChosen = true;
        RefreshLooksView();
    }
    public IReadOnlyList<CubeLut> Luts { get; private set; } = [];
    public CubeLut? CurrentLut => Luts.Find(Settings.LutPath);

    [ObservableProperty] LookViewModel? _selectedLook;
    [ObservableProperty] string _sourceNote = "";

    // ------------------------------------------------------------ auto (the editor does the work)

    /// <summary>Raised by the Auto button; the editor analyses the photo and applies the result.</summary>
    public event Func<Task>? AutoRequested;
    /// <summary>What the last auto edit found ("Auto: Portrait (93%) · look …"); cleared when the photo changes.</summary>
    [ObservableProperty] string? _autoText;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AutoCommand))] bool _isAutoRunning;

    [RelayCommand(CanExecute = nameof(CanAuto))]
    async Task Auto()
    {
        if (AutoRequested == null) return;
        IsAutoRunning = true;
        try { await AutoRequested(); }
        finally { IsAutoRunning = false; }
    }
    bool CanAuto() => !IsAutoRunning;

    /// <summary>All looks, once they are parsed (auto edit needs them to pick one).</summary>
    public Task<IReadOnlyList<CubeLut>> LutsAsync() => _lutLibrary.GetAsync();

    internal void RaiseChanged(bool reload) { if (!_suppress) Changed?.Invoke(reload); }

    /// <summary>Shows (and from now on edits) the given settings object.</summary>
    public void Bind(EditSettings s, bool hasRaw, bool hasJpeg)
    {
        _suppress = true;
        Settings = s;
        _hasRaw = hasRaw; _hasJpeg = hasJpeg;
        Strength.Refresh();
        foreach (var sl in LightSliders.Concat(ColourSliders)) sl.Refresh();
        var shown = s.Source == SourceMode.Auto ? (hasJpeg ? SourceMode.CameraJpeg : SourceMode.RawStock) : s.Source;
        foreach (var o in Sources)
        {
            o.Set(o.Mode == shown);
            o.IsEnabled = o.Mode switch { SourceMode.CameraJpeg => hasJpeg, SourceMode.RawMatched => hasRaw && hasJpeg, _ => hasRaw };
        }
        SelectedLook = Looks.FirstOrDefault(l => l.Lut?.Path == s.LutPath) ?? Looks.FirstOrDefault();
        RefreshLooksView();
        UpdateSourceNote();
        _suppress = false;
    }

    void PickSource(OptionViewModel o)
    {
        Settings.Source = ((SourceOptionViewModel)o).Mode;
        UpdateSourceNote();
        RaiseChanged(reload: true);
    }

    partial void OnSelectedLookChanged(LookViewModel? value)
    {
        if (_suppress || value == null) return;
        Settings.LutPath = value.Lut?.Path;
        RaiseChanged(reload: false);
    }

    void UpdateSourceNote() =>
        SourceNote = !_hasRaw ? "JPG only: no RAW for this shot."
            : !_loader.HasRawDeveloper ? "bionz-cli.exe not found: RAW uses the 1616 px preview inside the ARW."
            : Settings.Source switch
            {
                SourceMode.RawMatched when !_hasJpeg => "No JPG twin to match: uses Sony stock RAW develop.",
                SourceMode.RawMatched => "Full-resolution RAW detail, colours fitted to the camera JPG so the looks render as intended. ~3 s per photo.",
                SourceMode.RawStock => "Sony stock develop: cooler/flatter than the camera JPG, looks may render differently.",
                _ => "Looks were designed on camera JPGs: fastest and most faithful.",
            };

    // ------------------------------------------------------------ looks

    async Task ReloadLooksAsync()
    {
        Luts = await _lutLibrary.GetAsync();
        var selectedPath = Settings.LutPath;
        _suppress = true;
        Looks.Clear();
        Looks.Add(new LookViewModel("None", null, ""));
        foreach (var l in Luts) Looks.Add(new LookViewModel(l.Name, l, l.Category));

        // Group picker: a group just added wins, then the user's choice in this editor, then the Settings default, else all looks.
        var wanted = _groupToSelect ?? (_groupChosen ? SelectedGroup?.Key : _settings.Current.DefaultLookGroup);
        GroupOptions.Clear();
        foreach (var o in LookGroupOption.From(Luts)) GroupOptions.Add(o);
        SelectedGroup = GroupOptions.FirstOrDefault(o => o.Key != null && string.Equals(o.Key, wanted, StringComparison.CurrentCultureIgnoreCase)) ?? LookGroupOption.All;
        if (_groupToSelect != null) { _groupToSelect = null; _groupChosen = true; }
        RefreshLooksView();
        SelectedLook = Looks.FirstOrDefault(l => l.Lut?.Path == selectedPath) ?? Looks[0];
        RefreshLooksView();   // the selected look stays listed even outside the group
        _suppress = false;
        if (_lutLibrary.Errors.Count > 0)
            _toasts.ShowWarning(string.Join("\n", _lutLibrary.Errors.Take(3)), "Some LUTs couldn't be loaded");
        _ = RenderLookPreviewsAsync();
        RaiseChanged(reload: false); // the current LUT object may now be resolvable
    }

    [RelayCommand]
    async Task AddLut()
    {
        if (await _dialogs.PickFilesAsync("3D LUT", ["*.cube"], "Add looks (.cube)") is not { } files) return;

        // Into one of your groups (or a new one): never into the built-in brands
        var userGroups = await _lutLibrary.GetUserGroupsAsync();
        var suggested = SelectedGroup?.Key is { } k && userGroups.Contains(k) ? k : "";
        if (await _dialogs.AskLookGroupAsync(userGroups, suggested, files.Count) is not { } group) return;

        var result = await _lutLibrary.AddAsync(files, group,
            (f, ex) => _dialogs.ErrorAsync($"{Path.GetFileName(f)} can't be used as a look.\n{ex.Message}", ex));
        if (result.Added == 0) return;
        _toasts.ShowSuccess($"{result.Added} look(s) added to {result.Group}.", "Looks");
        // Show them: the reload (queued by the library) may or may not have run yet
        if (GroupOptions.FirstOrDefault(o => o.Key == result.Group) is { } option) SelectedGroup = option;
        else _groupToSelect = result.Group;
    }

    /// <summary>Photo the look tiles are previewed on (any size; it is shrunk to a tile).</summary>
    public void SetPreviewBase(PixelImage img)
    {
        _previewBase = img.Downscaled(160);
        _ = RenderLookPreviewsAsync();
    }

    async Task RenderLookPreviewsAsync()
    {
        var small = _previewBase;
        if (small == null || Looks.Count == 0) return;
        int gen = ++_previewGen;
        var looks = Looks.ToList();
        var results = await Task.Run(() => looks.AsParallel().AsOrdered().Select(look =>
        {
            var img = small.Copy();
            ColorEngine.Apply(img.Pixels, img.Width, img.Height, img.Stride, new EditSettings { LutPath = look.Lut?.Path }, look.Lut);
            return img.ToBitmap();
        }).ToList());
        if (gen != _previewGen) return;
        for (int i = 0; i < looks.Count; i++) looks[i].Preview = results[i];
    }
}
