using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using SonyMediaManager.Core;

namespace SonyMediaManager;

/// <summary>
/// Source + look + sliders for one <see cref="EditSettings"/>. Shared by the editor and the batch window.
/// Raises <see cref="Changed"/> (reload = true when the photo must be decoded again, e.g. source changed).
/// </summary>
public sealed class AdjustPanel : StackPanel
{
    public sealed class LookEntry : INotifyPropertyChanged
    {
        public required string Name { get; init; }
        public CubeLut? Lut { get; init; }
        ImageSource? _preview;
        public ImageSource? Preview { get => _preview; set { _preview = value; PropertyChanged?.Invoke(this, new(nameof(Preview))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed record SliderSpec(string Label, double Min, double Max, Func<EditSettings, double> Get, Action<EditSettings, double> Set,
                             string Format = "+0;-0;0", double Default = 0);

    public EditSettings Settings { get; private set; } = new();
    public event Action<bool>? Changed;

    readonly ObservableCollection<LookEntry> _looks = new();
    readonly List<(Slider slider, TextBlock value, SliderSpec spec)> _sliders = new();
    readonly ListBox _lookList;
    readonly RadioButton[] _sourceButtons;
    static readonly SourceMode[] SourceChoices = { SourceMode.CameraJpeg, SourceMode.RawMatched, SourceMode.RawStock };
    readonly TextBlock _sourceNote;
    bool _suppress;
    PixelImage? _previewBase;
    int _previewGen;
    IReadOnlyList<CubeLut> _luts = Array.Empty<CubeLut>();


    public AdjustPanel()
    {
        // ---- source
        Children.Add(Section("Source"));
        // segmented: Camera JPG | RAW matched | RAW stock
        var seg = new UniformGrid { Columns = 3 };
        _sourceButtons = new[] { "Camera JPG", "RAW matched", "RAW stock" }.Select((label, i) =>
        {
            var rb = new RadioButton { Content = label, GroupName = "source-" + GetHashCode(), Padding = new Thickness(4, 0, 4, 0), Height = 30, FontSize = 12 };
            rb.SetResourceReference(StyleProperty, "Segment");
            var mode = SourceChoices[i];
            rb.Checked += (_, _) =>
            {
                if (_suppress) return;
                Settings.Source = mode;
                UpdateSourceNote();
                Changed?.Invoke(true);
            };
            seg.Children.Add(rb);
            return rb;
        }).ToArray();
        var segHost = new Border { Child = seg, Margin = new Thickness(0, 0, 0, 8) };
        segHost.SetResourceReference(StyleProperty, "SegmentHost");
        Children.Add(segHost);
        _sourceNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 4), LineHeight = 17 };
        _sourceNote.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        Children.Add(_sourceNote);

        // ---- looks
        var addBtn = new Button { Content = "Add .cube…", FontSize = 12, MinHeight = 26 };
        addBtn.SetResourceReference(StyleProperty, "Ghost");
        addBtn.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
        addBtn.Click += async (_, _) => await AddLutAsync();
        var head = new DockPanel { Margin = new Thickness(0, 14, 0, 6) };
        DockPanel.SetDock(addBtn, Dock.Right);
        head.Children.Add(addBtn);
        var lookLabel = new TextBlock { Text = "Look", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        lookLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        head.Children.Add(lookLabel);
        Children.Add(head);

        _lookList = new ListBox
        {
            ItemsSource = _looks, Background = Brushes.Transparent, BorderThickness = new Thickness(0), MaxHeight = 330,
            ItemsPanel = new ItemsPanelTemplate(UniformColumns()),
            ItemTemplate = LookTemplate(),
            ItemContainerStyle = LookContainerStyle(),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_lookList, ScrollBarVisibility.Disabled);
        _lookList.SelectionChanged += (_, _) =>
        {
            if (_suppress || _lookList.SelectedItem is not LookEntry look) return;
            Settings.LutPath = look.Lut?.Path;
            Changed?.Invoke(false);
        };
        Children.Add(_lookList);

        AddSlider(this, new("Strength", 0, 100, s => s.LutStrength, (s, v) => s.LutStrength = v, "0'%'", 100));
        Children.Add(Section("Light"));
        foreach (var spec in new SliderSpec[]
        {
            new("Exposure", -3, 3, s => s.Exposure, (s, v) => s.Exposure = v, "+0.00;-0.00;0.00"),
            new("Contrast", -100, 100, s => s.Contrast, (s, v) => s.Contrast = v),
            new("Highlights", -100, 100, s => s.Highlights, (s, v) => s.Highlights = v),
            new("Shadows", -100, 100, s => s.Shadows, (s, v) => s.Shadows = v),
            new("Whites", -100, 100, s => s.Whites, (s, v) => s.Whites = v),
            new("Blacks", -100, 100, s => s.Blacks, (s, v) => s.Blacks = v),
        }) AddSlider(this, spec);
        Children.Add(Section("Colour"));
        foreach (var spec in new SliderSpec[]
        {
            new("Temperature", -100, 100, s => s.Temperature, (s, v) => s.Temperature = v),
            new("Tint", -100, 100, s => s.Tint, (s, v) => s.Tint = v),
            new("Vibrance", -100, 100, s => s.Vibrance, (s, v) => s.Vibrance = v),
            new("Saturation", -100, 100, s => s.Saturation, (s, v) => s.Saturation = v),
        }) AddSlider(this, spec);

        Loaded += async (_, _) => await ReloadLooksAsync();
        App.Get<ILutLibrary>().Changed += () => Dispatcher.BeginInvoke(async () => await ReloadLooksAsync());
    }

    public IReadOnlyList<CubeLut> Luts => _luts;
    public CubeLut? CurrentLut => _luts.Find(Settings.LutPath);

    // ------------------------------------------------------------ binding

    /// <summary>Shows (and from now on edits) the given settings object.</summary>
    public void Bind(EditSettings s, bool hasRaw, bool hasJpeg)
    {
        Settings = s;
        _suppress = true;
        foreach (var (slider, value, spec) in _sliders) { slider.Value = spec.Get(s); value.Text = slider.Value.ToString(spec.Format); }
        var shown = s.Source == SourceMode.Auto ? (hasJpeg ? SourceMode.CameraJpeg : SourceMode.RawStock) : s.Source;
        for (int i = 0; i < 3; i++)
        {
            _sourceButtons[i].IsChecked = SourceChoices[i] == shown;
            _sourceButtons[i].IsEnabled = SourceChoices[i] switch
            {
                SourceMode.CameraJpeg => hasJpeg,
                SourceMode.RawMatched => hasRaw && hasJpeg,
                _ => hasRaw,
            };
        }
        _lookList.SelectedItem = _looks.FirstOrDefault(l => l.Lut?.Path == s.LutPath) ?? _looks.FirstOrDefault();
        if (_lookList.SelectedItem != null) _lookList.ScrollIntoView(_lookList.SelectedItem);
        _hasRaw = hasRaw; _hasJpeg = hasJpeg;
        UpdateSourceNote();
        _suppress = false;
    }
    bool _hasRaw, _hasJpeg;

    void UpdateSourceNote()
    {
        _sourceNote.Text = !_hasRaw ? "JPG only: no RAW for this shot."
            : !App.Get<IImageLoader>().HasRawDeveloper ? "bionz-cli.exe not found: RAW uses the 1616 px preview inside the ARW."
            : Settings.Source switch
            {
                SourceMode.RawMatched when !_hasJpeg => "No JPG twin to match: uses Sony stock RAW develop.",
                SourceMode.RawMatched => "Full-resolution RAW detail, colours fitted to the camera JPG so the looks render as intended. ~3 s per photo.",
                SourceMode.RawStock => "Sony stock develop: cooler/flatter than the camera JPG, looks may render differently.",
                _ => "Looks were designed on camera JPGs: fastest and most faithful.",
            };
    }

    // ------------------------------------------------------------ looks

    async Task ReloadLooksAsync()
    {
        _luts = await App.Get<ILutLibrary>().GetAsync();
        var selectedPath = Settings.LutPath;
        _suppress = true;
        _looks.Clear();
        _looks.Add(new LookEntry { Name = "None" });
        foreach (var l in _luts) _looks.Add(new LookEntry { Name = l.Name, Lut = l });
        _lookList.SelectedItem = _looks.FirstOrDefault(l => l.Lut?.Path == selectedPath) ?? _looks[0];
        _suppress = false;
        if (App.Get<ILutLibrary>().Errors.Count > 0)
            App.Toasts.ShowWarning(string.Join("\n", App.Get<ILutLibrary>().Errors.Take(3)), "Some LUTs couldn't be loaded");
        _ = RenderLookPreviewsAsync();
        Changed?.Invoke(false); // the current LUT object may now be resolvable
    }

    async Task AddLutAsync()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "3D LUT (*.cube)|*.cube", Multiselect = true, Title = "Add looks (.cube)" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var added = await App.Get<ILutLibrary>().AddAsync(dlg.FileNames,
            (f, ex) => App.Dialogs.ErrorAsync($"{System.IO.Path.GetFileName(f)} can't be used as a look.\n{ex.Message}", ex));
        if (added > 0) App.Toasts.ShowSuccess($"{added} look(s) added.", "Looks");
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
        if (small == null || _looks.Count == 0) return;
        int gen = ++_previewGen;
        var looks = _looks.ToList();
        var results = await Task.Run(() => looks.AsParallel().AsOrdered().Select(look =>
        {
            var img = small.Copy();
            ColorEngine.Apply(img.Pixels, img.Width, img.Height, img.Stride, new EditSettings { LutPath = look.Lut?.Path }, look.Lut);
            return img.ToBitmap();
        }).ToList());
        if (gen != _previewGen) return;
        for (int i = 0; i < looks.Count; i++) looks[i].Preview = results[i];
    }

    // ------------------------------------------------------------ UI helpers

    static TextBlock Section(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 8) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return tb;
    }

    /// <summary>Three equal columns for the look tiles.</summary>
    static FrameworkElementFactory UniformColumns()
    {
        var f = new FrameworkElementFactory(typeof(UniformGrid));
        f.SetValue(UniformGrid.ColumnsProperty, 3);
        return f;
    }

    static FrameworkElementFactory TextTemplate()
    {
        var tb = new FrameworkElementFactory(typeof(TextBlock));
        tb.SetBinding(TextBlock.TextProperty, new Binding { Converter = new SourceNameConverter() });
        return tb;
    }

    sealed class SourceNameConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, System.Globalization.CultureInfo c) => value is SourceMode m ? SourceModes.Describe(m) : "";
        public object ConvertBack(object value, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
    }

    static DataTemplate LookTemplate()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));

        var img = new FrameworkElementFactory(typeof(Image));
        img.SetBinding(Image.SourceProperty, new Binding(nameof(LookEntry.Preview)));
        img.SetValue(HeightProperty, 54.0);
        img.SetValue(Image.StretchProperty, Stretch.UniformToFill);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(LookEntry.Name)));
        text.SetValue(TextBlock.FontSizeProperty, 10.0);
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        text.SetValue(MarginProperty, new Thickness(4, 2, 4, 3));
        panel.AppendChild(img);
        panel.AppendChild(text);
        return new DataTemplate { VisualTree = panel };
    }

    static Style LookContainerStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border), "bd");
        border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetResourceReference(Border.BackgroundProperty, "RaisedBrush");
        border.SetValue(ClipToBoundsProperty, true);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var tpl = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("LineBrush"), "bd"));
        var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        sel.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentBrush"), "bd"));
        tpl.Triggers.Add(over);
        tpl.Triggers.Add(sel);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(3)));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, null));
        style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
        return style;
    }

    void AddSlider(Panel host, SliderSpec spec)
    {
        var label = new TextBlock { Text = spec.Label };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        value.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var head = new DockPanel { ToolTip = "Double-click to reset", Background = Brushes.Transparent, Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(value, Dock.Right);
        head.Children.Add(value);
        head.Children.Add(label);
        var slider = new Slider
        {
            Minimum = spec.Min, Maximum = spec.Max, Value = spec.Default,
            SmallChange = (spec.Max - spec.Min) / 200, LargeChange = (spec.Max - spec.Min) / 20,
            IsMoveToPointEnabled = true, Margin = new Thickness(0, 2, 0, 4),
        };
        slider.ValueChanged += (_, e) =>
        {
            value.Text = e.NewValue.ToString(spec.Format);
            if (_suppress) return;
            spec.Set(Settings, Math.Round(e.NewValue, 2));
            Changed?.Invoke(false);
        };
        head.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) slider.Value = spec.Default; };
        value.Text = spec.Default.ToString(spec.Format);
        host.Children.Add(head);
        host.Children.Add(slider);
        _sliders.Add((slider, value, spec));
    }
}
