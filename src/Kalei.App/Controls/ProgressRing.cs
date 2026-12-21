using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Kalei.App;

/// <summary>
/// The ring that shows a Conversion started from the Donut (ticket 12b): a still circle of 4 DIP. With a known progress an arc in the Category accent,
/// from twelve o'clock, grows over the track; with none the track alone is drawn, full. It never turns (design brief: nothing loops).
/// </summary>
public sealed class ProgressRing : Control
{
    public const double Thickness = 4;

    /// <summary>0 to 1, or a negative number when no progress is known.</summary>
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<ProgressRing, double>(nameof(Value), -1);

    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<ProgressRing, IBrush?>(nameof(Track));

    public static readonly StyledProperty<IBrush?> ArcProperty = AvaloniaProperty.Register<ProgressRing, IBrush?>(nameof(Arc));

    static ProgressRing() => AffectsRender<ProgressRing>(ValueProperty, TrackProperty, ArcProperty);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public IBrush? Arc { get => GetValue(ArcProperty); set => SetValue(ArcProperty, value); }

    public override void Render(DrawingContext context)
    {
        var radius = (Math.Min(Bounds.Width, Bounds.Height) - Thickness) / 2;
        if (radius <= 0)
        {
            return;
        }

        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        context.DrawEllipse(null, new Pen(Track, Thickness), centre, radius, radius);
        var value = Math.Clamp(double.IsFinite(Value) ? Value : -1, -1, 1);
        if (value <= 0)
        {
            return;
        }

        var pen = new Pen(Arc, Thickness, lineCap: PenLineCap.Flat);
        if (value >= 1)
        {
            context.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }

        var end = (value * 2 * Math.PI) - (Math.PI / 2);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(centre.X, centre.Y - radius), false);
            g.ArcTo(new Point(centre.X + (radius * Math.Cos(end)), centre.Y + (radius * Math.Sin(end))), new Size(radius, radius), 0, value > 0.5, SweepDirection.Clockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}
