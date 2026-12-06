using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SonyMediaManager.Core;

namespace SonyMediaManager;

/// <summary>Per-photo editor. Independent top-level window (own taskbar button), several can be open.</summary>
public partial class EditorWindow : Theming.ChromeWindow
{
    public sealed class StripEntry : INotifyPropertyChanged
    {
        public required MediaItemViewModel Vm { get; init; }
        public EditSettings Settings { get; set; } = new();
        public Visibility EditedVisibility => Settings.IsDefault ? Visibility.Collapsed : Visibility.Visible;
        public void Touch() => PropertyChanged?.Invoke(this, new(nameof(EditedVisibility)));
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    const int PreviewSide = 1800;
    readonly ObservableCollection<StripEntry> _strip = new();
    readonly AdjustPanel _adjust = new();

    StripEntry? _current;
    PixelImage? _base;            // upright preview-size pixels of the current photo, unedited
    string _baseKey = "";
    WriteableBitmap? _wb;
    byte[]? _scratch;             // render target, reused every frame (a fresh 8.6 MB array per slider tick churned the LOH)
    BitmapSource? _originalBmp;   // built on first compare
    bool _rendering, _renderPending, _comparing;
    CancellationTokenSource? _loadCts;

    StripEntry Current => _current!;
    EditSettings S => Current.Settings;

    readonly bool _batch;

    /// <param name="batch">Batch mode: one shared look for every photo (browse the strip to check it on different shots).</param>
    public EditorWindow(IEnumerable<MediaItemViewModel> photos, MediaItemViewModel? start = null, bool batch = false)
    {
        InitializeComponent();
        _batch = batch;
        var shared = new EditSettings();
        foreach (var vm in photos) _strip.Add(batch ? new StripEntry { Vm = vm, Settings = shared } : new StripEntry { Vm = vm });
        Strip.ItemsSource = _strip;
        AdjustHost.Content = _adjust;
        _adjust.Changed += reload =>
        {
            if (_current == null) return;
            if (_batch) foreach (var x in _strip) x.Touch(); else Current.Touch();
            if (reload) _ = LoadBaseAsync(); else RequestRender();
        };

        Loaded += (_, _) => Strip.SelectedItem = _strip.FirstOrDefault(e => e.Vm == start) ?? _strip.FirstOrDefault();
        Closed += (_, _) => _loadCts?.Cancel();
        ExportAllBtn.Content = $"Export all {_strip.Count} photos…";
        if (_strip.Count == 1 && !batch)
        {
            ExportAllBtn.Content = "Export photo…";
            ExportOneBtn.Visibility = SyncBtn.Visibility = Visibility.Collapsed;
        }
        if (batch)
        {
            SyncBtn.Visibility = RotateLeftBtn.Visibility = RotateRightBtn.Visibility = Visibility.Collapsed;
            ExportOneBtn.Visibility = Visibility.Collapsed;
            ExportAllBtn.Content = $"Apply to {_strip.Count} photos and export…";
        }
    }

    // ---------------------------------------------------------------- navigation / loading

    async void Strip_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Strip.SelectedItem is not StripEntry entry) return;
        _current = entry;
        Strip.ScrollIntoView(entry);
        Title = _batch ? $"Batch look — {_strip.Count} photos" : $"Edit — {entry.Vm.Name}";
        Bar.Title = _batch ? "Batch look" : "Edit";
        Bar.Subtitle = _batch
            ? $"{_strip.Count} photos · previewing {entry.Vm.Name} ({_strip.IndexOf(entry) + 1} of {_strip.Count})"
            : $"{entry.Vm.Name} · {_strip.IndexOf(entry) + 1} of {_strip.Count}";
        _adjust.Bind(entry.Settings, entry.Vm.Item.HasRaw, entry.Vm.Item.HasJpeg);
        await LoadBaseAsync();
    }

    async Task LoadBaseAsync()
    {
        if (_current == null) return;
        var entry = Current;
        var s = S.Clone();
        var mode = SourceModes.Effective(entry.Vm.Item, s.Source);
        var key = $"{entry.Vm.Item.Key}|{s.Rotation}|{mode}";
        if (key == _baseKey && _base != null) { RequestRender(); return; }

        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        bool newPhoto = _baseKey.Split('|')[0] != entry.Vm.Item.Key;
        SetBusy(SourceModes.IsRaw(mode) && App.Get<IImageLoader>().HasRawDeveloper ? "Developing RAW…" : "Loading…");
        if (newPhoto) Preview.Source = entry.Vm.Thumbnail;
        try
        {
            var img = await Task.Run(() => App.Get<IImageLoader>().Load(entry.Vm.Item, s, PreviewSide, cts.Token), cts.Token);
            if (cts.IsCancellationRequested || entry != _current) return;
            _base = img;
            _baseKey = key;
            _originalBmp = null;
            _wb = new WriteableBitmap(img.Width, img.Height, 96, 96, PixelFormats.Bgra32, null);
            InfoText.Text = $"{entry.Vm.Name} · {mode switch { SourceMode.RawMatched => "RAW (matched)", SourceMode.RawStock => "RAW (stock)", _ => "JPG" }} · preview {img.Width}×{img.Height}";
            SetBusy(null);
            if (newPhoto || SourceModes.IsRaw(mode)) _adjust.SetPreviewBase(img);
            RequestRender();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            SetBusy(null);
            if (entry == _current) await App.Dialogs.ErrorAsync($"Couldn't open {entry.Vm.Name}.", ex);
        }
    }

    void SetBusy(string? text)
    {
        BusyBadge.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        BusyText.Text = text ?? "";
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
                var s = S.Clone();
                var lut = _adjust.Luts.Find(s.LutPath);
                if (_scratch == null || _scratch.Length != src.Pixels.Length) _scratch = GC.AllocateUninitializedArray<byte>(src.Pixels.Length);
                var px = _scratch;
                await Task.Run(() => ColorEngine.Apply(src.Pixels, px, src.Width, src.Height, src.Stride, s, lut));
                if (src != _base || wb != _wb) continue; // photo changed meanwhile
                wb.WritePixels(new Int32Rect(0, 0, src.Width, src.Height), px, src.Stride, 0);
                if (!_comparing) Preview.Source = wb;
            } while (_renderPending && _base != null);
        }
        finally { _rendering = false; }
    }

    // ---------------------------------------------------------------- handlers

    async void RotateLeft_Click(object sender, RoutedEventArgs e) { if (_current == null || _batch) return; S.Rotation = (S.Rotation + 270) % 360; Current.Touch(); await LoadBaseAsync(); }
    async void RotateRight_Click(object sender, RoutedEventArgs e) { if (_current == null || _batch) return; S.Rotation = (S.Rotation + 90) % 360; Current.Touch(); await LoadBaseAsync(); }

    async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        var fresh = new EditSettings { Source = S.Source };
        if (_batch) foreach (var x in _strip) { x.Settings = fresh; x.Touch(); }
        else { Current.Settings = fresh; Current.Touch(); }
        _adjust.Bind(Current.Settings, Current.Vm.Item.HasRaw, Current.Vm.Item.HasJpeg);
        await LoadBaseAsync();
    }

    async void Sync_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        var others = _strip.Where(x => x != _current).ToList();
        if (await App.Dialogs.ConfirmAsync(
                $"Copy this photo's source, look and sliders to the other {others.Count} photos? Each keeps its own rotation.",
                "Copy look to all") != MessageBoxResult.Yes) return;
        foreach (var o in others) { o.Settings.CopyLookFrom(S); o.Touch(); }
        App.Toasts.ShowSuccess($"Look copied to {others.Count} photos.", "Synced");
    }

    void Prev_Click(object sender, RoutedEventArgs e) => Strip.SelectedIndex = Math.Max(0, Strip.SelectedIndex - 1);
    void Next_Click(object sender, RoutedEventArgs e) => Strip.SelectedIndex = Math.Min(_strip.Count - 1, Strip.SelectedIndex + 1);

    void Compare_Down(object sender, MouseButtonEventArgs e) => ShowOriginal(true);
    void Compare_Up(object sender, MouseEventArgs e) => ShowOriginal(false);

    void ShowOriginal(bool on)
    {
        if (on && _base != null)
        {
            _originalBmp ??= _base.ToBitmap();
            _comparing = true;
            Preview.Source = _originalBmp;
        }
        else if (!on && _comparing) { _comparing = false; Preview.Source = _wb; }
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is Slider or TextBox or ComboBox) return;
        switch (e.Key)
        {
            case Key.Right: Strip.SelectedIndex = Math.Min(_strip.Count - 1, Strip.SelectedIndex + 1); e.Handled = true; break;
            case Key.Left: Strip.SelectedIndex = Math.Max(0, Strip.SelectedIndex - 1); e.Handled = true; break;
            case Key.R: RotateRight_Click(sender, e); break;
            case Key.L: RotateLeft_Click(sender, e); break;
            case Key.OemBackslash or Key.Oem5: if (!e.IsRepeat) ShowOriginal(true); break;
            case Key.D0 when Keyboard.Modifiers == ModifierKeys.Control: Reset_Click(sender, e); break;
            case Key.Escape: Close(); break;
        }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5) ShowOriginal(false);
        base.OnPreviewKeyUp(e);
    }

    // ---------------------------------------------------------------- export

    async void ExportOne_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        var o = await App.Get<IDialogService>().AskExportOptionsAsync("Export this photo", Current.Vm.Name);
        if (o != null) await App.Get<ExportCoordinator>().RunAsync(new[] { Job(Current) }, o);
    }

    async void ExportAll_Click(object sender, RoutedEventArgs e)
    {
        var o = await App.Get<IDialogService>().AskExportOptionsAsync($"Export {_strip.Count} photos",
            _batch ? "The same look is applied to every photo." : "Each photo is exported with its own settings.");
        if (o != null) await App.Get<ExportCoordinator>().RunAsync(_strip.Select(Job).ToList(), o);
    }

    ExportJob Job(StripEntry e) => new(e.Vm.Item, e.Settings.Clone(), _adjust.Luts.Find(e.Settings.LutPath));
}
