using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentDialogs.Abstractions;

namespace SonyMediaManager.ViewModels;

/// <summary>One look tile (None or a LUT) with a small preview rendered on the current photo.</summary>
public sealed partial class LookViewModel(string name, CubeLut? lut, string category) : ObservableObject
{
    public string Name { get; } = name;
    public CubeLut? Lut { get; } = lut;
    public string Category { get; } = category;
    [ObservableProperty] ImageSource? _preview;
}

/// <summary>A labelled slider bound to one <see cref="EditSettings"/> value. Double-click the label resets it.</summary>
public sealed partial class SliderViewModel : ObservableObject
{
    readonly Func<EditSettings, double> _get;
    readonly Action<EditSettings, double> _set;
    readonly AdjustViewModel _owner;

    public SliderViewModel(AdjustViewModel owner, System.Windows.Media.Geometry icon, string label, double min, double max,
                           Func<EditSettings, double> get, Action<EditSettings, double> set,
                           string format = "+0;-0;0", double @default = 0)
    {
        _owner = owner; Icon = icon; Label = label; Min = min; Max = max; _get = get; _set = set; Format = format; Default = @default;
    }

    public System.Windows.Media.Geometry Icon { get; }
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
    bool _suppress, _hasRaw, _hasJpeg;
    PixelImage? _previewBase;
    int _previewGen;

    public AdjustViewModel(ILutLibrary lutLibrary, IImageLoader loader, IDialogService dialogs, IToastService toasts)
    {
        _lutLibrary = lutLibrary; _loader = loader; _dialogs = dialogs; _toasts = toasts;
        var view = new System.Windows.Data.ListCollectionView(Looks);
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(LookViewModel.Category)));
        // "None" and the chosen look always stay visible, whatever brand is filtered
        view.Filter = o => o is LookViewModel l && (SelectedCategory == AllCategories || l.Lut == null || l.Category == SelectedCategory || l == SelectedLook);
        LooksView = view;
        Sources =
        [
            new(SourceMode.CameraJpeg, "Camera JPG", PickSource),
            new(SourceMode.RawMatched, "RAW matched", PickSource),
            new(SourceMode.RawStock, "RAW stock", PickSource),
        ];
        Strength = new(this, Themes.EditIcons.Strength, "Strength", 0, 100, s => s.LutStrength, (s, v) => s.LutStrength = v, "0'%'", 100);
        LightSliders =
        [
            new(this, Themes.EditIcons.Exposure, "Exposure", -3, 3, s => s.Exposure, (s, v) => s.Exposure = v, "+0.00;-0.00;0.00"),
            new(this, Themes.EditIcons.Contrast, "Contrast", -100, 100, s => s.Contrast, (s, v) => s.Contrast = v),
            new(this, Themes.EditIcons.Highlights, "Highlights", -100, 100, s => s.Highlights, (s, v) => s.Highlights = v),
            new(this, Themes.EditIcons.Shadows, "Shadows", -100, 100, s => s.Shadows, (s, v) => s.Shadows = v),
            new(this, Themes.EditIcons.Whites, "Whites", -100, 100, s => s.Whites, (s, v) => s.Whites = v),
            new(this, Themes.EditIcons.Blacks, "Blacks", -100, 100, s => s.Blacks, (s, v) => s.Blacks = v),
        ];
        ColourSliders =
        [
            new(this, Themes.EditIcons.Temperature, "Temperature", -100, 100, s => s.Temperature, (s, v) => s.Temperature = v),
            new(this, Themes.EditIcons.Tint, "Tint", -100, 100, s => s.Tint, (s, v) => s.Tint = v),
            new(this, Themes.EditIcons.Vibrance, "Vibrance", -100, 100, s => s.Vibrance, (s, v) => s.Vibrance = v),
            new(this, Themes.EditIcons.Saturation, "Saturation", -100, 100, s => s.Saturation, (s, v) => s.Saturation = v),
        ];
        lutLibrary.Changed += OnLutsChanged;
        _ = ReloadLooksAsync();
    }

    void OnLutsChanged() => System.Windows.Application.Current.Dispatcher.BeginInvoke(ReloadLooksAsync);
    public void Dispose() => _lutLibrary.Changed -= OnLutsChanged;

    public EditSettings Settings { get; private set; } = new();
    public event Action<bool>? Changed;

    public IReadOnlyList<SourceOptionViewModel> Sources { get; }
    public SliderViewModel Strength { get; }
    public IReadOnlyList<SliderViewModel> LightSliders { get; }
    public IReadOnlyList<SliderViewModel> ColourSliders { get; }
    public ObservableCollection<LookViewModel> Looks { get; } = new();
    /// <summary>Looks grouped by brand, filtered by <see cref="SelectedCategory"/>.</summary>
    public System.ComponentModel.ICollectionView LooksView { get; }
    public const string AllCategories = "All brands";
    [ObservableProperty] IReadOnlyList<string> _categories = [AllCategories];
    [ObservableProperty] string _selectedCategory = AllCategories;
    partial void OnSelectedCategoryChanged(string value) => LooksView.Refresh();
    public IReadOnlyList<CubeLut> Luts { get; private set; } = [];
    public CubeLut? CurrentLut => Luts.Find(Settings.LutPath);

    [ObservableProperty] LookViewModel? _selectedLook;
    [ObservableProperty] string _sourceNote = "";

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
        Categories = [AllCategories, .. Luts.Select(l => l.Category).Distinct()];
        if (!Categories.Contains(SelectedCategory)) SelectedCategory = AllCategories;
        SelectedLook = Looks.FirstOrDefault(l => l.Lut?.Path == selectedPath) ?? Looks[0];
        _suppress = false;
        if (_lutLibrary.Errors.Count > 0)
            _toasts.ShowWarning(string.Join("\n", _lutLibrary.Errors.Take(3)), "Some LUTs couldn't be loaded");
        _ = RenderLookPreviewsAsync();
        RaiseChanged(reload: false); // the current LUT object may now be resolvable
    }

    [RelayCommand]
    async Task AddLut()
    {
        if (_dialogs.PickFiles("3D LUT (*.cube)|*.cube", "Add looks (.cube)") is not { } files) return;
        var added = await _lutLibrary.AddAsync(files,
            (f, ex) => _dialogs.ErrorAsync($"{Path.GetFileName(f)} can't be used as a look.\n{ex.Message}", ex));
        if (added > 0) _toasts.ShowSuccess($"{added} look(s) added.", "Looks");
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
