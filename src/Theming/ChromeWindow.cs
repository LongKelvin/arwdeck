using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace A6400MediaManager.Theming;

/// <summary>
/// Window with the app's own title bar (<see cref="TitleBar"/>): keeps Windows 11 rounded corners, shadow,
/// resize borders, Aero Snap and the Snap Layouts flyout on the maximize button, and follows the theme.
/// </summary>
public class ChromeWindow : Window
{
    public const double CaptionHeight = 44;
    internal Button? MaxButton { get; set; }
    HwndSource? _hwnd;

    public ChromeWindow()
    {
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = CaptionHeight,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0, 0, 0, 1), // keeps the DWM shadow
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        SetResourceReference(BackgroundProperty, "BgBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        Icon = AppIcon;
        StateChanged += (_, _) => FixMaximizedPadding();
        ThemeService.Changed += OnThemeChanged;
        Closed += (_, _) => ThemeService.Changed -= OnThemeChanged;
    }

    public static ImageSource? AppIcon { get; } = LoadIcon();
    static ImageSource? LoadIcon()
    {
        try { return BitmapFrameFrom("pack://application:,,,/Assets/app.ico"); } catch { return null; }
    }
    static ImageSource BitmapFrameFrom(string uri) => System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(uri));

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = (HwndSource)PresentationSource.FromVisual(this);
        _hwnd.AddHook(WndProc);
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(_hwnd.Handle, 33, ref round, sizeof(int));
        OnThemeChanged();
        FixMaximizedPadding();
    }

    void OnThemeChanged()
    {
        if (_hwnd == null) return;
        int dark = ThemeService.IsDark ? 1 : 0;
        DwmSetWindowAttribute(_hwnd.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        var c = (Color)FindResource("LineColor");
        int border = c.R | (c.G << 8) | (c.B << 16);
        DwmSetWindowAttribute(_hwnd.Handle, 34, ref border, sizeof(int)); // DWMWA_BORDER_COLOR
    }

    /// <summary>A maximized borderless window overhangs the screen by the resize border: pad it back in.</summary>
    void FixMaximizedPadding()
    {
        if (Content is not FrameworkElement root) return;
        if (WindowState == WindowState.Maximized)
        {
            var b = SystemParameters.WindowResizeBorderThickness;
            root.Margin = new Thickness(b.Left + 2, b.Top + 2, b.Right + 2, b.Bottom + 2);
        }
        else root.Margin = new Thickness(0);
    }

    // ------------------------------------------------------------ Snap Layouts on the maximize button

    const int WM_NCHITTEST = 0x0084, WM_NCLBUTTONDOWN = 0x00A1, WM_NCLBUTTONUP = 0x00A2, WM_NCMOUSELEAVE = 0x02A2, WM_NCMOUSEMOVE = 0x00A0;
    const int HTMAXBUTTON = 9;

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_NCHITTEST when MaxButton is { IsVisible: true } btn && IsOver(btn, lParam):
                SetHover(btn, true);
                handled = true;
                return HTMAXBUTTON;
            case WM_NCMOUSELEAVE or WM_NCMOUSEMOVE when MaxButton != null && wParam.ToInt32() != HTMAXBUTTON:
                SetHover(MaxButton, false);
                break;
            case WM_NCLBUTTONDOWN when wParam.ToInt32() == HTMAXBUTTON:
                handled = true;
                break;
            case WM_NCLBUTTONUP when wParam.ToInt32() == HTMAXBUTTON:
                handled = true;
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                break;
        }
        return IntPtr.Zero;
    }

    static void SetHover(Button b, bool on) => b.Tag = on ? "hover" : null;

    bool IsOver(FrameworkElement el, IntPtr lParam)
    {
        try
        {
            int x = (short)(lParam.ToInt64() & 0xFFFF), y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
            var p = el.PointFromScreen(new Point(x, y));
            return p.X >= 0 && p.Y >= 0 && p.X <= el.ActualWidth && p.Y <= el.ActualHeight;
        }
        catch { return false; }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
