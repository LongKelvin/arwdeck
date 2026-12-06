using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SonyMediaManager.Theming;

namespace SonyMediaManager;

public partial class SettingsWindow : ChromeWindow
{
    static SettingsWindow? _open;

    /// <summary>One settings window at a time; brings it forward if already open.</summary>
    public static void ShowSingle(Window? owner, bool about = false)
    {
        if (_open != null) { _open.Activate(); if (about) _open.AboutSection.BringIntoView(); return; }
        _open = new SettingsWindow();
        if (about) _open.Loaded += (_, _) => _open?.AboutSection.BringIntoView();
        if (owner != null && owner.IsVisible) _open.Owner = owner;
        _open.Closed += (_, _) => { _open = null; JsonSettingsStore.Instance.Save(); };
        _open.Show();
    }

    bool _loading = true;

    public SettingsWindow()
    {
        InitializeComponent();
        VersionText.Text = VersionString;
        var s = JsonSettingsStore.Instance.Current;

        foreach (var (mode, label, note, a, b) in new[]
        {
            (AppTheme.System, "System", "Follows Windows light / dark", ThemeService.LightTokens["Bg"], ThemeService.DarkTokens["Bg"]),
            (AppTheme.Light, "Light", "Print grey, for daylight", ThemeService.LightTokens["Chrome"], ThemeService.LightTokens["Raised"]),
            (AppTheme.Dark, "Dark", "Darkroom grey, easy on photos", ThemeService.DarkTokens["Chrome"], ThemeService.DarkTokens["Raised"]),
        })
        {
            var preview = new Grid { Height = 78 };
            preview.ColumnDefinitions.Add(new ColumnDefinition());
            preview.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new Border { Background = Brush(a), CornerRadius = new CornerRadius(8, 0, 0, 8) };
            var r = new Border { Background = Brush(b), CornerRadius = new CornerRadius(0, 8, 8, 0) };
            Grid.SetColumn(r, 1);
            preview.Children.Add(l); preview.Children.Add(r);
            var stack = new StackPanel();
            stack.Children.Add(new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Child = preview });
            ((Border)stack.Children[0]).SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 10, 0, 2) });
            var n = new TextBlock { Text = note, FontSize = 12, Margin = new Thickness(2, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            n.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            stack.Children.Add(n);

            var card = new RadioButton { GroupName = "theme", Content = stack, Margin = new Thickness(0, 0, 12, 0), IsChecked = s.Theme == mode, Style = CardStyle() };
            AutomationName(card, label + " theme");
            var m = mode;
            card.Checked += (_, _) => { if (_loading) return; s.Theme = m; JsonSettingsStore.Instance.Save(); ThemeService.Apply(); };
            ThemeCards.Children.Add(card);
        }

        UseWindowsAccent.IsChecked = s.UseWindowsAccent;
        foreach (var (name, hex) in ThemeService.Presets)
        {
            var swatch = new RadioButton
            {
                GroupName = "accent", Width = 40, Height = 40, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 10, 0), Cursor = System.Windows.Input.Cursors.Hand,
                IsChecked = !s.UseWindowsAccent && string.Equals(s.Accent, hex, StringComparison.OrdinalIgnoreCase),
                Template = SwatchTemplate(hex), ToolTip = name,
            };
            AutomationName(swatch, name);
            var h = hex;
            swatch.Checked += (_, _) =>
            {
                if (_loading) return;
                s.Accent = h; s.UseWindowsAccent = false;
                _loading = true; UseWindowsAccent.IsChecked = false; _loading = false;
                JsonSettingsStore.Instance.Save(); ThemeService.Apply();
            };
            Swatches.Children.Add(swatch);
        }

        ExportHost.Content = new ExportOptionsPanel(s.Export);
        UpdateCacheText();
        _loading = false;
    }

    void Accent_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = JsonSettingsStore.Instance.Current;
        s.UseWindowsAccent = UseWindowsAccent.IsChecked == true;
        if (s.UseWindowsAccent) foreach (RadioButton r in Swatches.Children) r.IsChecked = false;
        JsonSettingsStore.Instance.Save();
        ThemeService.Apply();
    }

    void UpdateCacheText()
    {
        long bytes = 0; int files = 0;
        try
        {
            if (Directory.Exists(ThumbnailService.CacheDir))
                foreach (var f in new DirectoryInfo(ThumbnailService.CacheDir).EnumerateFiles()) { bytes += f.Length; files++; }
        }
        catch { }
        CacheText.Text = $"{ByteSize.Format(bytes)} in {files} thumbnails. Clearing only means they are rebuilt next time.";
    }

    void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(ThumbnailService.CacheDir)) File.Delete(f);
            App.Toasts.ShowSuccess("Thumbnail cache cleared.", "Settings");
        }
        catch (Exception ex) { App.Toasts.ShowError(ex.Message, "Couldn't clear the cache"); }
        UpdateCacheText();
    }

    void Done_Click(object sender, RoutedEventArgs e) => Close();

    public const string GitHubUrl = "https://github.com/LongKelvin";

    void GitHub_Click(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GitHubUrl) { UseShellExecute = true });

    public static string VersionString
    {
        get
        {
            var v = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            return v == null ? "" : $"Version {v.Major}.{v.Minor}.{v.Build}";
        }
    }

    // ------------------------------------------------------------ templates

    static SolidColorBrush Brush(string hex) { var b = new SolidColorBrush(ThemeService.Parse(hex)); b.Freeze(); return b; }

    static void AutomationName(DependencyObject d, string name) => System.Windows.Automation.AutomationProperties.SetName(d, name);

    Style CardStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border), "b");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.PaddingProperty, new Thickness(10));
        border.SetResourceReference(Border.BackgroundProperty, "RaisedBrush");
        border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var tpl = new ControlTemplate(typeof(RadioButton)) { VisualTree = border };
        var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentBrush"), "b"));
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("HoverBrush"), "b"));
        tpl.Triggers.Add(hover);
        tpl.Triggers.Add(on);
        var st = new Style(typeof(RadioButton));
        st.Setters.Add(new Setter(TemplateProperty, tpl));
        st.Setters.Add(new Setter(CursorProperty, System.Windows.Input.Cursors.Hand));
        st.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("TextBrush")));
        return st;
    }

    static ControlTemplate SwatchTemplate(string hex)
    {
        var ring = new FrameworkElementFactory(typeof(Ellipse), "ring");
        ring.SetValue(Shape.StrokeThicknessProperty, 3.0);
        ring.SetValue(Shape.StrokeProperty, Brushes.Transparent);
        var dot = new FrameworkElementFactory(typeof(Ellipse));
        dot.SetValue(Shape.FillProperty, Brush(hex));
        dot.SetValue(MarginProperty, new Thickness(5));
        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        grid.AppendChild(ring);
        grid.AppendChild(dot);
        var tpl = new ControlTemplate(typeof(RadioButton)) { VisualTree = grid };
        var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"), "ring"));
        tpl.Triggers.Add(on);
        return tpl;
    }
}
