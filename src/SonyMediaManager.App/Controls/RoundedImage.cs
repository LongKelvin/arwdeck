using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SonyMediaManager.Controls;

/// <summary>
/// An Image with softly rounded corners. Clips while drawing instead of painting through an ImageBrush on a
/// rounded Border (that costs a brush realisation per tile). With Stretch=Uniform and centred alignment the
/// element is exactly the picture's size, so portrait shots are rounded too, not their letterbox.
/// </summary>
public sealed class RoundedImage : Image
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
        nameof(Radius), typeof(double), typeof(RoundedImage), new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Radius <= 0) { base.OnRender(dc); return; }
        var clip = new RectangleGeometry(new Rect(RenderSize), Radius, Radius);
        clip.Freeze();
        dc.PushClip(clip);
        base.OnRender(dc);
        dc.Pop();
    }
}
