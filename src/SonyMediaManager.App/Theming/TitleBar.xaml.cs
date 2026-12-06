using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SonyMediaManager.Theming;

/// <summary>The app's title bar: logo, title, optional slots, theme + settings buttons, caption buttons.</summary>
public partial class TitleBar : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(TitleBar));
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(TitleBar));
    public static readonly DependencyProperty LeftContentProperty = DependencyProperty.Register(nameof(LeftContent), typeof(object), typeof(TitleBar));
    public static readonly DependencyProperty CenterContentProperty = DependencyProperty.Register(nameof(CenterContent), typeof(object), typeof(TitleBar));
    public static readonly DependencyProperty RightContentProperty = DependencyProperty.Register(nameof(RightContent), typeof(object), typeof(TitleBar));
    public static readonly DependencyProperty ShowMinMaxProperty = DependencyProperty.Register(nameof(ShowMinMax), typeof(bool), typeof(TitleBar),
        new PropertyMetadata(true, (d, e) => ((TitleBar)d).UpdateButtons()));
    public static readonly DependencyProperty ShowAppButtonsProperty = DependencyProperty.Register(nameof(ShowAppButtons), typeof(bool), typeof(TitleBar),
        new PropertyMetadata(true, (d, e) => ((TitleBar)d).UpdateButtons()));

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Subtitle { get => (string?)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public object? LeftContent { get => GetValue(LeftContentProperty); set => SetValue(LeftContentProperty, value); }
    public object? CenterContent { get => GetValue(CenterContentProperty); set => SetValue(CenterContentProperty, value); }
    public object? RightContent { get => GetValue(RightContentProperty); set => SetValue(RightContentProperty, value); }
    public bool ShowMinMax { get => (bool)GetValue(ShowMinMaxProperty); set => SetValue(ShowMinMaxProperty, value); }
    public bool ShowAppButtons { get => (bool)GetValue(ShowAppButtonsProperty); set => SetValue(ShowAppButtonsProperty, value); }

    Window? _window;

    public TitleBar()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is ChromeWindow cw) cw.MaxButton = MaxBtn;
            if (_window != null)
            {
                _window.StateChanged += (_, _) => UpdateMaxGlyph();
                if (string.IsNullOrEmpty(Title)) Title = _window.Title;
            }
            UpdateMaxGlyph();
            UpdateThemeGlyph();
            ThemeService.Changed += UpdateThemeGlyph;
        };
        Unloaded += (_, _) => ThemeService.Changed -= UpdateThemeGlyph;
        UpdateButtons();
    }

    void UpdateButtons()
    {
        if (MinBtn == null) return;
        MinBtn.Visibility = MaxBtn.Visibility = ShowMinMax ? Visibility.Visible : Visibility.Collapsed;
        ThemeBtn.Visibility = SettingsBtn.Visibility = ShowAppButtons ? Visibility.Visible : Visibility.Collapsed;
    }

    void UpdateMaxGlyph()
    {
        bool max = _window?.WindowState == WindowState.Maximized;
        MaxGlyph.Data = Geometry.Parse(max ? "M2.5 0.5H9.5V7.5 M0.5 2.5H7.5V9.5H0.5Z" : "M0.5 0.5H9.5V9.5H0.5Z");
        System.Windows.Automation.AutomationProperties.SetName(MaxBtn, max ? "Restore" : "Maximize");
    }

    void UpdateThemeGlyph()
    {
        // moon in dark mode (click -> light), sun in light mode (click -> dark)
        ThemeGlyph.Data = Geometry.Parse(ThemeService.IsDark
            ? "M12 4V2 M12 22v-2 M4.9 4.9 3.5 3.5 M20.5 20.5l-1.4-1.4 M4 12H2 M22 12h-2 M4.9 19.1l-1.4 1.4 M20.5 3.5l-1.4 1.4 M12 17a5 5 0 1 0 0-10 5 5 0 0 0 0 10z"
            : "M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z");
        ThemeBtn.ToolTip = ThemeService.IsDark ? "Switch to light" : "Switch to dark";
    }

    void Theme_Click(object sender, RoutedEventArgs e)
    {
        JsonSettingsStore.Instance.Current.Theme = ThemeService.IsDark ? AppTheme.Light : AppTheme.Dark;
        JsonSettingsStore.Instance.Save();
        ThemeService.Apply();
    }

    void Settings_Click(object sender, RoutedEventArgs e) => SettingsWindow.ShowSingle(_window);
    void Min_Click(object sender, RoutedEventArgs e) { if (_window != null) _window.WindowState = WindowState.Minimized; }
    void Max_Click(object sender, RoutedEventArgs e)
    {
        if (_window != null) _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    void Close_Click(object sender, RoutedEventArgs e) => _window?.Close();
}
