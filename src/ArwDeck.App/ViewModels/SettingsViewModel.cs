using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentDialogs.Abstractions;
using ArwDeck.Theming;

namespace ArwDeck.ViewModels;

/// <summary>A selectable card or swatch; tells its owner when the user picks it.</summary>
public abstract partial class OptionViewModel(Action<OptionViewModel> picked) : ObservableObject
{
    [ObservableProperty] bool _isSelected;
    internal bool Silent;
    partial void OnIsSelectedChanged(bool value) { if (value && !Silent) picked(this); }
    internal void Set(bool selected) { Silent = true; IsSelected = selected; Silent = false; }
}

public sealed class ThemeOptionViewModel(AppTheme mode, string label, string note, Brush left, Brush right, Action<OptionViewModel> picked)
    : OptionViewModel(picked)
{
    public AppTheme Mode { get; } = mode;
    public string Label { get; } = label;
    public string Note { get; } = note;
    public Brush Left { get; } = left;
    public Brush Right { get; } = right;
}

public sealed class AccentOptionViewModel(string name, string hex, Action<OptionViewModel> picked) : OptionViewModel(picked)
{
    public string Name { get; } = name;
    public string Hex { get; } = hex;
    public Brush Brush { get; } = SettingsViewModel.BrushOf(hex);
}

public sealed partial class SettingsViewModel : ObservableObject
{
    public const string GitHubUrl = "https://github.com/LongKelvin";

    readonly ISettingsStore _settings;
    readonly ThumbnailCache _cache;
    readonly IToastService _toasts;
    readonly IShellService _shell;
    readonly ILutLibrary _luts;

    public IReadOnlyList<ThemeOptionViewModel> Themes { get; }
    public IReadOnlyList<AccentOptionViewModel> Accents { get; }
    public ExportOptionsViewModel Export { get; }
    public string VersionText { get; } = AppInfo.VersionString;

    [ObservableProperty] bool _useWindowsAccent;
    [ObservableProperty] string _cacheText = "";

    public SettingsViewModel(ISettingsStore settings, ThumbnailCache cache, IDialogService dialogs, IToastService toasts, IShellService shell, ILutLibrary luts)
    {
        _settings = settings; _cache = cache; _toasts = toasts; _shell = shell; _luts = luts;
        var s = settings.Current;
        var light = ThemeService.LightTokens; var dark = ThemeService.DarkTokens;
        Themes =
        [
            new(AppTheme.System, "System", "Follows Windows light / dark", BrushOf(light["Bg"]), BrushOf(dark["Bg"]), PickTheme),
            new(AppTheme.Light, "Light", "Print grey, for daylight", BrushOf(light["Chrome"]), BrushOf(light["Raised"]), PickTheme),
            new(AppTheme.Dark, "Dark", "Darkroom grey, easy on photos", BrushOf(dark["Chrome"]), BrushOf(dark["Raised"]), PickTheme),
        ];
        foreach (var t in Themes) t.Set(t.Mode == s.Theme);
        Accents = ThemeService.Presets.Select(p => new AccentOptionViewModel(p.Name, p.Hex, PickAccent)).ToList();
        foreach (var a in Accents) a.Set(!s.UseWindowsAccent && string.Equals(s.Accent, a.Hex, StringComparison.OrdinalIgnoreCase));
        _useWindowsAccent = s.UseWindowsAccent;
        Export = new ExportOptionsViewModel(s.Export, dialogs);
        UpdateCacheText();
        var groups = new System.Windows.Data.ListCollectionView(LookGroups);
        groups.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(LookGroupOption.Section)));
        LookGroupsView = groups;
        _ = LoadLookGroupsAsync();
    }

    void PickTheme(OptionViewModel o)
    {
        _settings.Current.Theme = ((ThemeOptionViewModel)o).Mode;
        Apply();
    }

    void PickAccent(OptionViewModel o)
    {
        _settings.Current.Accent = ((AccentOptionViewModel)o).Hex;
        if (UseWindowsAccent) UseWindowsAccent = false; // saves and applies (see OnUseWindowsAccentChanged)
        else Apply();
    }

    partial void OnUseWindowsAccentChanged(bool value)
    {
        _settings.Current.UseWindowsAccent = value;
        if (value) foreach (var a in Accents) a.Set(false);
        Apply();
    }

    void Apply()
    {
        _settings.Save();
        ThemeService.Apply();
    }

    void UpdateCacheText()
    {
        var (bytes, files) = _cache.Measure();
        CacheText = $"{ByteSize.Format(bytes)} in {files} thumbnails. Clearing only means they are rebuilt next time.";
    }

    [RelayCommand]
    void ClearCache()
    {
        try
        {
            _cache.Clear();
            _toasts.ShowSuccess("Thumbnail cache cleared.", "Settings");
        }
        catch (Exception ex) { _toasts.ShowError(ex.Message, "Couldn't clear the cache"); }
        UpdateCacheText();
    }

    // ---------------------------------------------------------------- looks

    /// <summary>"All looks" and every group: which one the editor opens on.</summary>
    public ObservableCollection<LookGroupOption> LookGroups { get; } = new() { LookGroupOption.All };
    public System.ComponentModel.ICollectionView LookGroupsView { get; }
    [ObservableProperty] LookGroupOption? _defaultLookGroup = LookGroupOption.All;
    bool _loadingGroups;

    partial void OnDefaultLookGroupChanged(LookGroupOption? value)
    {
        if (_loadingGroups || value == null) return;
        _settings.Current.DefaultLookGroup = value.Key;   // null = all looks
        _settings.Save();
    }

    async Task LoadLookGroupsAsync()
    {
        var options = LookGroupOption.From(await _luts.GetAsync());
        _loadingGroups = true;
        LookGroups.Clear();
        foreach (var o in options) LookGroups.Add(o);
        // A saved group that no longer exists falls back to all looks (the setting itself is kept, it may come back)
        DefaultLookGroup = LookGroups.FirstOrDefault(o => o.Key != null && o.Key == _settings.Current.DefaultLookGroup) ?? LookGroupOption.All;
        _loadingGroups = false;
    }

    [RelayCommand] void OpenLooksFolder() => _shell.OpenFolder(_luts.UserFolder);

    [RelayCommand]
    async Task ReloadLooks()
    {
        await _luts.ReloadAsync();
        await LoadLookGroupsAsync();
        _toasts.ShowSuccess("Looks reloaded.", "Looks");
    }

    [RelayCommand] void OpenGitHub() => _shell.OpenUrl(GitHubUrl);
    [RelayCommand] void OpenUrl(string url) => _shell.OpenUrl(url);

    /// <summary>Persists everything (export defaults are edited in place).</summary>
    public void Save() => _settings.Save();

    internal static Brush BrushOf(string hex) { var b = new SolidColorBrush(ThemeService.Parse(hex)); b.Freeze(); return b; }
}
