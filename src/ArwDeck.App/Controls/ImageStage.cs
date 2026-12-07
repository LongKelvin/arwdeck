using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ArwDeck.Core;

namespace ArwDeck.Controls;

/// <summary>
/// The editor's viewport: shows the picture fitted into the available space, with zoom (mouse wheel around the cursor,
/// or <see cref="Zoom"/> set by buttons), panning, and an interactive crop box.
/// Zoom and pan only change how the picture is drawn here, never the image or the recipe.
///
/// <see cref="Zoom"/> 1 = fit to the control. Pan: left-drag when zoomed in (and not cropping), middle-drag any time.
/// Cropping: while <see cref="IsCropping"/>, drag inside the box to move it, drag its edges / corners to resize it, or drag
/// on the picture outside it to draw a new one. <see cref="CropRect"/> is in fractions of the picture shown.
/// </summary>
public sealed class ImageStage : FrameworkElement
{
    const double Pad = 28;            // empty margin around the picture at fit
    const double HandleHit = 11;      // pointer distance (px) that grabs an edge or corner
    const double HandleSize = 10;
    const double WheelStep = 1.15;    // zoom per wheel notch

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(ImageStage), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(ImageStage),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnZoomChanged, CoerceZoom));

    public static readonly DependencyProperty MaxZoomProperty = DependencyProperty.Register(
        nameof(MaxZoom), typeof(double), typeof(ImageStage), new PropertyMetadata(12.0, (d, _) => d.CoerceValue(ZoomProperty)));

    public static readonly DependencyProperty IsCroppingProperty = DependencyProperty.Register(
        nameof(IsCropping), typeof(bool), typeof(ImageStage), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ImageStage)d).UpdateCursor(null)));

    public static readonly DependencyProperty CropRectProperty = DependencyProperty.Register(
        nameof(CropRect), typeof(CropRect), typeof(ImageStage),
        new FrameworkPropertyMetadata(CropRect.Full, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    /// <summary>1 = fit to the control, larger = zoomed in.</summary>
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double MaxZoom { get => (double)GetValue(MaxZoomProperty); set => SetValue(MaxZoomProperty, value); }
    public bool IsCropping { get => (bool)GetValue(IsCroppingProperty); set => SetValue(IsCroppingProperty, value); }
    /// <summary>The crop box, as fractions of the picture shown (only used while <see cref="IsCropping"/>).</summary>
    public CropRect CropRect { get => (CropRect)GetValue(CropRectProperty); set => SetValue(CropRectProperty, value); }

    Vector _pan;                       // offset of the picture's centre from the control's centre, in px
    bool _zoomingAtPoint;              // Zoom is being set by ZoomAt, which has already placed the pan
    Drag _drag = Drag.None;
    Point _dragStart;                  // pointer at press, control coordinates
    CropRect _cropStart;               // box at press
    Vector _panStart;

    enum Drag { None, Pan, Move, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight, New }

    public ImageStage()
    {
        ClipToBounds = true;
        Focusable = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    // ------------------------------------------------------------------ zoom

    static object CoerceZoom(DependencyObject d, object v) => Math.Clamp((double)v, 1.0, Math.Max(1.0, ((ImageStage)d).MaxZoom));

    static void OnZoomChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var s = (ImageStage)d;
        double old = (double)e.OldValue, now = (double)e.NewValue;
        // Zoomed from outside (buttons): keep what is in the middle of the view in the middle.
        if (!s._zoomingAtPoint && old > 0) s._pan *= now / old;
        if (now <= 1.0001) s._pan = default;
        s.ClampPan();
    }

    /// <summary>Zooms so the picture point under <paramref name="p"/> stays under it.</summary>
    void ZoomAt(Point p, double newZoom)
    {
        newZoom = Math.Clamp(newZoom, 1, Math.Max(1, MaxZoom));
        var r = ImageRect();
        if (r.IsEmpty || newZoom == Zoom) return;
        double k = newZoom / Zoom;
        var topLeft = new Point(p.X - (p.X - r.X) * k, p.Y - (p.Y - r.Y) * k);
        _pan = new Vector(topLeft.X + r.Width * k / 2 - ActualWidth / 2, topLeft.Y + r.Height * k / 2 - ActualHeight / 2);
        _zoomingAtPoint = true;
        try { SetCurrentValue(ZoomProperty, newZoom); }
        finally { _zoomingAtPoint = false; }
    }

    // ------------------------------------------------------------------ geometry

    /// <summary>Where the picture is drawn, in control coordinates.</summary>
    Rect ImageRect()
    {
        if (Source is not { Width: > 0, Height: > 0 } src || ActualWidth <= 0 || ActualHeight <= 0) return Rect.Empty;
        double fit = Math.Min(Math.Max(1, ActualWidth - 2 * Pad) / src.Width, Math.Max(1, ActualHeight - 2 * Pad) / src.Height);
        double w = src.Width * fit * Zoom, h = src.Height * fit * Zoom;
        return new Rect(ActualWidth / 2 + _pan.X - w / 2, ActualHeight / 2 + _pan.Y - h / 2, w, h);
    }

    /// <summary>Keeps the picture from being dragged out of view.</summary>
    void ClampPan()
    {
        if (Source is not { Width: > 0, Height: > 0 } src || ActualWidth <= 0 || ActualHeight <= 0) return;
        double fit = Math.Min(Math.Max(1, ActualWidth - 2 * Pad) / src.Width, Math.Max(1, ActualHeight - 2 * Pad) / src.Height);
        double w = src.Width * fit * Zoom, h = src.Height * fit * Zoom;
        double mx = Math.Max(0, (w - ActualWidth) / 2 + Pad), my = Math.Max(0, (h - ActualHeight) / 2 + Pad);
        _pan = new Vector(Math.Clamp(_pan.X, -mx, mx), Math.Clamp(_pan.Y, -my, my));
    }

    Rect CropOnScreen(Rect img)
    {
        var c = CropRect.Clamped();
        return new Rect(img.X + c.X * img.Width, img.Y + c.Y * img.Height, c.W * img.Width, c.H * img.Height);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        ClampPan();
    }

    // ------------------------------------------------------------------ drawing

    static Brush Res(FrameworkElement e, string key, Brush fallback) => e.TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit-testable everywhere
        var img = ImageRect();
        if (Source == null || img.IsEmpty) return;

        dc.DrawImage(Source, img);
        if (!IsCropping) return;

        var box = CropOnScreen(img);
        var shade = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0));
        shade.Freeze();
        // dim everything outside the box (four bands, clipped to the picture)
        dc.DrawRectangle(shade, null, new Rect(img.Left, img.Top, img.Width, Math.Max(0, box.Top - img.Top)));
        dc.DrawRectangle(shade, null, new Rect(img.Left, box.Bottom, img.Width, Math.Max(0, img.Bottom - box.Bottom)));
        dc.DrawRectangle(shade, null, new Rect(img.Left, box.Top, Math.Max(0, box.Left - img.Left), box.Height));
        dc.DrawRectangle(shade, null, new Rect(box.Right, box.Top, Math.Max(0, img.Right - box.Right), box.Height));

        var thin = new Pen(new SolidColorBrush(Color.FromArgb(0x70, 255, 255, 255)), 1); thin.Freeze();
        for (int i = 1; i <= 2; i++) // rule of thirds
        {
            dc.DrawLine(thin, new Point(box.Left + box.Width * i / 3, box.Top), new Point(box.Left + box.Width * i / 3, box.Bottom));
            dc.DrawLine(thin, new Point(box.Left, box.Top + box.Height * i / 3), new Point(box.Right, box.Top + box.Height * i / 3));
        }

        var accent = Res(this, "AccentBrush", Brushes.White);
        dc.DrawRectangle(null, new Pen(accent, 2), box);

        var dark = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), 1); dark.Freeze();
        foreach (var p in HandlePoints(box))
            dc.DrawRoundedRectangle(Brushes.White, dark, new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize), 2, 2);
    }

    static IEnumerable<Point> HandlePoints(Rect b)
    {
        double mx = b.Left + b.Width / 2, my = b.Top + b.Height / 2;
        yield return b.TopLeft; yield return new Point(mx, b.Top); yield return b.TopRight;
        yield return new Point(b.Left, my); yield return new Point(b.Right, my);
        yield return b.BottomLeft; yield return new Point(mx, b.Bottom); yield return b.BottomRight;
    }

    // ------------------------------------------------------------------ input

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Source == null) return;
        ZoomAt(e.GetPosition(this), Zoom * Math.Pow(WheelStep, e.Delta / 120.0));
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        var p = e.GetPosition(this);
        var img = ImageRect();
        if (img.IsEmpty) return;

        if (e.ChangedButton == MouseButton.Middle) { BeginDrag(Drag.Pan, p); e.Handled = true; return; }
        if (e.ChangedButton != MouseButton.Left) return;

        if (IsCropping)
        {
            var mode = HitTest(p, img);
            if (mode == Drag.None) { if (Zoom > 1.0001) BeginDrag(Drag.Pan, p); }
            else BeginDrag(mode, p);
        }
        else if (e.ClickCount == 2) ZoomAt(p, Zoom > 1.01 ? 1 : 2.5);   // double-click: fit <-> 2.5x
        else if (Zoom > 1.0001) BeginDrag(Drag.Pan, p);
        e.Handled = true;
    }

    void BeginDrag(Drag mode, Point p)
    {
        _drag = mode; _dragStart = p; _cropStart = CropRect.Clamped(); _panStart = _pan;
        CaptureMouse();
        UpdateCursor(p);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_drag == Drag.None) { UpdateCursor(p); return; }

        var img = ImageRect();
        if (img.IsEmpty) return;
        if (_drag == Drag.Pan)
        {
            _pan = _panStart + (p - _dragStart);
            ClampPan();
            InvalidateVisual();
            return;
        }

        double dx = (p.X - _dragStart.X) / img.Width, dy = (p.Y - _dragStart.Y) / img.Height;
        var s = _cropStart;
        double l = s.X, t = s.Y, r = s.Right, b = s.Bottom;
        const double min = CropRect.MinSide;
        switch (_drag)
        {
            case Drag.Move:
                l = Math.Clamp(s.X + dx, 0, 1 - s.W); t = Math.Clamp(s.Y + dy, 0, 1 - s.H);
                r = l + s.W; b = t + s.H;
                break;
            case Drag.New:
            {
                double ax = Math.Clamp((_dragStart.X - img.X) / img.Width, 0, 1), ay = Math.Clamp((_dragStart.Y - img.Y) / img.Height, 0, 1);
                double cx = Math.Clamp((p.X - img.X) / img.Width, 0, 1), cy = Math.Clamp((p.Y - img.Y) / img.Height, 0, 1);
                l = Math.Min(ax, cx); r = Math.Max(ax, cx); t = Math.Min(ay, cy); b = Math.Max(ay, cy);
                break;
            }
            default:
                if (_drag is Drag.Left or Drag.TopLeft or Drag.BottomLeft) l = Math.Clamp(s.X + dx, 0, r - min);
                if (_drag is Drag.Right or Drag.TopRight or Drag.BottomRight) r = Math.Clamp(s.Right + dx, l + min, 1);
                if (_drag is Drag.Top or Drag.TopLeft or Drag.TopRight) t = Math.Clamp(s.Y + dy, 0, b - min);
                if (_drag is Drag.Bottom or Drag.BottomLeft or Drag.BottomRight) b = Math.Clamp(s.Bottom + dy, t + min, 1);
                break;
        }
        CropRect = new CropRect(l, t, r - l, b - t).Clamped();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag == Drag.None || e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) return;
        _drag = Drag.None;
        ReleaseMouseCapture();
        UpdateCursor(e.GetPosition(this));
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = Drag.None;
    }

    /// <summary>What a press at <paramref name="p"/> would grab. None = outside the picture.</summary>
    Drag HitTest(Point p, Rect img)
    {
        var box = CropOnScreen(img);
        bool nearL = Math.Abs(p.X - box.Left) <= HandleHit, nearR = Math.Abs(p.X - box.Right) <= HandleHit;
        bool nearT = Math.Abs(p.Y - box.Top) <= HandleHit, nearB = Math.Abs(p.Y - box.Bottom) <= HandleHit;
        bool inX = p.X >= box.Left - HandleHit && p.X <= box.Right + HandleHit, inY = p.Y >= box.Top - HandleHit && p.Y <= box.Bottom + HandleHit;
        if (nearT && nearL) return Drag.TopLeft;
        if (nearT && nearR) return Drag.TopRight;
        if (nearB && nearL) return Drag.BottomLeft;
        if (nearB && nearR) return Drag.BottomRight;
        if (nearT && inX) return Drag.Top;
        if (nearB && inX) return Drag.Bottom;
        if (nearL && inY) return Drag.Left;
        if (nearR && inY) return Drag.Right;
        if (box.Contains(p)) return Drag.Move;
        return img.Contains(p) ? Drag.New : Drag.None;
    }

    void UpdateCursor(Point? p)
    {
        Drag mode = _drag;
        if (mode == Drag.None)
        {
            var img = ImageRect();
            if (IsCropping && p is { } q && !img.IsEmpty) mode = HitTest(q, img);
            else if (Zoom > 1.0001) mode = Drag.Pan;
        }
        Cursor = mode switch
        {
            Drag.Pan => _drag == Drag.Pan ? Cursors.ScrollAll : Cursors.Hand,
            Drag.Move => Cursors.SizeAll,
            Drag.Left or Drag.Right => Cursors.SizeWE,
            Drag.Top or Drag.Bottom => Cursors.SizeNS,
            Drag.TopLeft or Drag.BottomRight => Cursors.SizeNWSE,
            Drag.TopRight or Drag.BottomLeft => Cursors.SizeNESW,
            Drag.New => Cursors.Cross,
            _ => null,
        };
    }
}
