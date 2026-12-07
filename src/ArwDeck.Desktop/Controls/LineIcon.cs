using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace ArwDeck.Controls;

/// <summary>
/// A 24×24-grid line icon (2 px round stroke) drawn at any size. Stroke follows the inherited Foreground, so an icon
/// inside a button takes the button's text colour. Cheaper than a Viewbox + Canvas + Path per icon.
/// </summary>
public sealed class LineIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<LineIcon, Geometry?>(nameof(Data));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<LineIcon>();
    public static readonly StyledProperty<double> StrokeThicknessProperty = AvaloniaProperty.Register<LineIcon, double>(nameof(StrokeThickness), 2);

    static LineIcon() => AffectsRender<LineIcon>(DataProperty, ForegroundProperty, StrokeThicknessProperty);

    public LineIcon() { Width = 16; Height = 16; }

    public Geometry? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } g || Foreground is not { } brush) return;
        double k = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        if (k <= 0) return;
        using (context.PushTransform(Matrix.CreateScale(k, k)))
            context.DrawGeometry(null, new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), g);
    }
}

/// <summary>Command-bar button: line icon + label (the WPF app's "Tool" style with its Segoe glyph Tag).</summary>
public class ToolButton : Button
{
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<ToolButton, Geometry?>(nameof(Icon));
    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
}
