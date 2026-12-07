using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ArwDeck.Controls;

/// <summary>
/// The editor's viewport (port of the WPF ImageStage): the picture fitted into the control, zoom (wheel around the pointer, or
/// <see cref="Zoom"/> from buttons), panning, and an interactive crop box. Zoom and pan only change how the picture is drawn.
/// <see cref="Zoom"/> 1 = fit. Pan: left-drag when zoomed in (and not cropping), middle-drag any time.
/// Cropping: drag inside the box to move it, its edges / corners to resize it, or outside it to draw a new one.
/// </summary>
public sealed class ImageStage : Control
{
    const double Pad = 28;
    const double HandleHit = 11;
    const double HandleSize = 10;
    const double WheelStep = 1.15;

    public static readonly StyledProperty<IImage?> SourceProperty = AvaloniaProperty.Register<ImageStage, IImage?>(nameof(Source));
    public static readonly StyledProperty<double> ZoomProperty = AvaloniaProperty.Register<ImageStage, double>(
        nameof(Zoom), 1.0, defaultBindingMode: BindingMode.TwoWay, coerce: (o, v) => Math.Clamp(v, 1.0, Math.Max(1.0, ((ImageStage)o).MaxZoom)));
    public static readonly StyledProperty<double> MaxZoomProperty = AvaloniaProperty.Register<ImageStage, double>(nameof(MaxZoom), 12.0);
    public static readonly StyledProperty<bool> IsCroppingProperty = AvaloniaProperty.Register<ImageStage, bool>(nameof(IsCropping));
    public static readonly StyledProperty<CropRect> CropRectProperty = AvaloniaProperty.Register<ImageStage, CropRect>(
        nameof(CropRect), CropRect.Full, defaultBindingMode: BindingMode.TwoWay);

    static ImageStage() => AffectsRender<ImageStage>(SourceProperty, ZoomProperty, IsCroppingProperty, CropRectProperty);

    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double MaxZoom { get => GetValue(MaxZoomProperty); set => SetValue(MaxZoomProperty, value); }
    public bool IsCropping { get => GetValue(IsCroppingProperty); set => SetValue(IsCroppingProperty, value); }
    public CropRect CropRect { get => GetValue(CropRectProperty); set => SetValue(CropRectProperty, value); }

    Vector _pan;
    bool _zoomingAtPoint;
    Drag _drag = Drag.None;
    Point _dragStart;
    CropRect _cropStart;
    Vector _panStart;

    enum Drag { None, Pan, Move, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight, New }

    static readonly IBrush Shade = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0));
    static readonly IPen Thin = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x70, 255, 255, 255)), 1);
    static readonly IPen Dark = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), 1);

    public ImageStage()
    {
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ZoomProperty)
        {
            double old = change.GetOldValue<double>(), now = change.GetNewValue<double>();
            if (!_zoomingAtPoint && old > 0) _pan *= now / old;   // buttons: keep the middle in the middle
            if (now <= 1.0001) _pan = default;
            ClampPan();
        }
        else if (change.Property == IsCroppingProperty) UpdateCursor(null);
        else if (change.Property == BoundsProperty) ClampPan();
    }

    void ZoomAt(Point p, double newZoom)
    {
        newZoom = Math.Clamp(newZoom, 1, Math.Max(1, MaxZoom));
        var r = ImageRect();
        if (r is not { } img || newZoom == Zoom) return;
        double k = newZoom / Zoom;
        var topLeft = new Point(p.X - (p.X - img.X) * k, p.Y - (p.Y - img.Y) * k);
        _pan = new Vector(topLeft.X + img.Width * k / 2 - Bounds.Width / 2, topLeft.Y + img.Height * k / 2 - Bounds.Height / 2);
        _zoomingAtPoint = true;
        try { SetCurrentValue(ZoomProperty, newZoom); }
        finally { _zoomingAtPoint = false; }
    }

    // ------------------------------------------------------------------ geometry

    Rect? ImageRect()
    {
        if (Source is not { } src || src.Size.Width <= 0 || src.Size.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return null;
        double fit = Math.Min(Math.Max(1, Bounds.Width - 2 * Pad) / src.Size.Width, Math.Max(1, Bounds.Height - 2 * Pad) / src.Size.Height);
        double w = src.Size.Width * fit * Zoom, h = src.Size.Height * fit * Zoom;
        return new Rect(Bounds.Width / 2 + _pan.X - w / 2, Bounds.Height / 2 + _pan.Y - h / 2, w, h);
    }

    void ClampPan()
    {
        if (Source is not { } src || src.Size.Width <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        double fit = Math.Min(Math.Max(1, Bounds.Width - 2 * Pad) / src.Size.Width, Math.Max(1, Bounds.Height - 2 * Pad) / src.Size.Height);
        double w = src.Size.Width * fit * Zoom, h = src.Size.Height * fit * Zoom;
        double mx = Math.Max(0, (w - Bounds.Width) / 2 + Pad), my = Math.Max(0, (h - Bounds.Height) / 2 + Pad);
        _pan = new Vector(Math.Clamp(_pan.X, -mx, mx), Math.Clamp(_pan.Y, -my, my));
    }

    Rect CropOnScreen(Rect img)
    {
        var c = CropRect.Clamped();
        return new Rect(img.X + c.X * img.Width, img.Y + c.Y * img.Height, c.W * img.Width, c.H * img.Height);
    }

    // ------------------------------------------------------------------ drawing

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // hit-testable everywhere
        if (Source is not { } src || ImageRect() is not { } img) return;

        dc.DrawImage(src, new Rect(src.Size), img);
        if (!IsCropping) return;

        var box = CropOnScreen(img);
        dc.FillRectangle(Shade, new Rect(img.Left, img.Top, img.Width, Math.Max(0, box.Top - img.Top)));
        dc.FillRectangle(Shade, new Rect(img.Left, box.Bottom, img.Width, Math.Max(0, img.Bottom - box.Bottom)));
        dc.FillRectangle(Shade, new Rect(img.Left, box.Top, Math.Max(0, box.Left - img.Left), box.Height));
        dc.FillRectangle(Shade, new Rect(box.Right, box.Top, Math.Max(0, img.Right - box.Right), box.Height));

        for (int i = 1; i <= 2; i++)
        {
            dc.DrawLine(Thin, new Point(box.Left + box.Width * i / 3, box.Top), new Point(box.Left + box.Width * i / 3, box.Bottom));
            dc.DrawLine(Thin, new Point(box.Left, box.Top + box.Height * i / 3), new Point(box.Right, box.Top + box.Height * i / 3));
        }

        var accent = this.TryFindResource("AccentBrush", ActualThemeVariant, out var res) && res is IBrush b ? b : Brushes.White;
        dc.DrawRectangle(new Pen(accent, 2), box);
        foreach (var p in HandlePoints(box))
            dc.DrawRectangle(Brushes.White, Dark, new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize), 2, 2);
    }

    static IEnumerable<Point> HandlePoints(Rect b)
    {
        double mx = b.Left + b.Width / 2, my = b.Top + b.Height / 2;
        yield return b.TopLeft; yield return new Point(mx, b.Top); yield return b.TopRight;
        yield return new Point(b.Left, my); yield return new Point(b.Right, my);
        yield return b.BottomLeft; yield return new Point(mx, b.Bottom); yield return b.BottomRight;
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Source == null) return;
        ZoomAt(e.GetPosition(this), Zoom * Math.Pow(WheelStep, e.Delta.Y));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        if (ImageRect() is not { } img) return;
        var props = e.GetCurrentPoint(this).Properties;

        if (props.IsMiddleButtonPressed) { BeginDrag(Drag.Pan, p, e); e.Handled = true; return; }
        if (!props.IsLeftButtonPressed) return;

        if (IsCropping)
        {
            var mode = HitTest(p, img);
            if (mode == Drag.None) { if (Zoom > 1.0001) BeginDrag(Drag.Pan, p, e); }
            else BeginDrag(mode, p, e);
        }
        else if (e.ClickCount == 2) ZoomAt(p, Zoom > 1.01 ? 1 : 2.5);
        else if (Zoom > 1.0001) BeginDrag(Drag.Pan, p, e);
        e.Handled = true;
    }

    void BeginDrag(Drag mode, Point p, PointerPressedEventArgs e)
    {
        _drag = mode; _dragStart = p; _cropStart = CropRect.Clamped(); _panStart = _pan;
        e.Pointer.Capture(this);
        UpdateCursor(p);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag == Drag.None) { UpdateCursor(p); return; }
        if (ImageRect() is not { } img) return;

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
        SetCurrentValue(CropRectProperty, new CropRect(l, t, r - l, b - t).Clamped());
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == Drag.None || e.InitialPressMouseButton is not (MouseButton.Left or MouseButton.Middle)) return;
        _drag = Drag.None;
        e.Pointer.Capture(null);
        UpdateCursor(e.GetPosition(this));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = Drag.None;
    }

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
            if (IsCropping && p is { } q && ImageRect() is { } img) mode = HitTest(q, img);
            else if (Zoom > 1.0001) mode = Drag.Pan;
        }
        Cursor = mode switch
        {
            Drag.Pan => new Cursor(_drag == Drag.Pan ? StandardCursorType.SizeAll : StandardCursorType.Hand),
            Drag.Move => new Cursor(StandardCursorType.SizeAll),
            Drag.Left or Drag.Right => new Cursor(StandardCursorType.SizeWestEast),
            Drag.Top or Drag.Bottom => new Cursor(StandardCursorType.SizeNorthSouth),
            Drag.TopLeft => new Cursor(StandardCursorType.TopLeftCorner),
            Drag.BottomRight => new Cursor(StandardCursorType.BottomRightCorner),
            Drag.TopRight => new Cursor(StandardCursorType.TopRightCorner),
            Drag.BottomLeft => new Cursor(StandardCursorType.BottomLeftCorner),
            Drag.New => new Cursor(StandardCursorType.Cross),
            _ => Cursor.Default,
        };
    }
}
