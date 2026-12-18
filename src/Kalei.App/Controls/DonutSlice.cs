using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Kalei.Donut;

namespace Kalei.App;

/// <summary>
/// One Slice of the Donut: an arc drawn from exactly the angles and radii of <see cref="Kalei.Donut.Slice"/> and <see cref="DonutShape"/> (nothing is
/// recomputed here), its Format label, and the hot state. The geometry, pen and texts are built once (per Face and per theme), so a frame allocates nothing
/// in this code. It never takes the pointer or the focus: <see cref="DonutView"/> does the hit-test.
/// </summary>
public sealed class DonutSlice : Control
{
    private const double LabelSize = 16;

    private readonly Matrix _toLocal;
    private readonly string _label;
    private readonly Point _labelCentre;
    private bool _isHot;
    private IBrush? _surface;
    private SolidColorBrush? _accent, _onAccent;
    private Pen? _outline;
    private TextLayout? _plain, _hot;
    private Point _plainAt, _hotAt;
    private Typeface? _typeface;
    private Color _hotColour;

    /// <param name="centre">The centre of the ring in the coordinates of the view.</param>
    public DonutSlice(Kalei.Donut.Slice slice, DonutShape shape, Point centre, string label, string name, int count)
    {
        Focusable = false;
        IsHitTestVisible = false;
        _label = label;
        Area = Build(slice, shape, centre);
        var bounds = Area.Bounds;
        var left = Math.Floor(bounds.X) - 1;
        var top = Math.Floor(bounds.Y) - 1;
        Frame = new Rect(left, top, Math.Ceiling(bounds.Right) + 1 - left, Math.Ceiling(bounds.Bottom) + 1 - top);
        _toLocal = Matrix.CreateTranslation(-Frame.X, -Frame.Y);
        var middle = Radians(slice.StartDegrees + (slice.SweepDegrees / 2));
        var radius = (shape.InnerRadius + shape.OuterRadius) / 2;
        _labelCentre = Position(centre, radius, middle);
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetPositionInSet(this, slice.Index + 1);
        AutomationProperties.SetSizeOfSet(this, count);
    }

    /// <summary>The Slice as drawn, in the coordinates of the view: what the hit-test must agree with.</summary>
    public Geometry Area { get; }

    /// <summary>Where the view arranges the Slice: the geometry with room for the outline.</summary>
    public Rect Frame { get; }

    /// <summary>Under the cursor: the Slice takes the Category accent.</summary>
    public bool IsHot
    {
        get => _isHot;
        set
        {
            if (_isHot != value)
            {
                _isHot = value;
                InvalidateVisual();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize) => Frame.Size;

    protected override AutomationPeer OnCreateAutomationPeer() => new DonutPeer(this, AutomationControlType.ListItem);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnThemeChanged;
        Resolve();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnThemeChanged;
        Watch(false);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e) => Resolve(); // also called when the Slice leaves its parent: then nothing is found and nothing changes

    public override void Render(DrawingContext context)
    {
        if (_outline is null)
        {
            return;
        }

        if (_isHot && _onAccent!.Color != _hotColour)
        {
            _hot = Text(_typeface!.Value, new ImmutableSolidColorBrush(_onAccent.Color), out _hotAt); // the window changed the text-on-accent colour (theme): once, not per frame
            _hotColour = _onAccent.Color;
        }

        using (context.PushTransform(_toLocal))
        {
            context.DrawGeometry(_isHot ? _accent : _surface, _outline, Area);
            (_isHot ? _hot! : _plain!).Draw(context, _isHot ? _hotAt : _plainAt);
        }
    }

    // The tokens come from the theme dictionaries; the accent and the text-on-accent are shared brushes that the window changes (AccentTransition),
    // so the Slice listens to them and draws again when they change.
    private void Resolve()
    {
        if (Brush("SurfaceBrush") is not { } surface || Brush("AccentBrush") is not SolidColorBrush accent || Brush("OnAccentBrush") is not SolidColorBrush onAccent
            || Brush("OutlineBrush") is not { } outline || Brush("TextBrush") is not { } text || !this.TryFindResource("LogoFont", ActualThemeVariant, out var family))
        {
            return;
        }

        Watch(false);
        (_surface, _accent, _onAccent, _outline) = (surface, accent, onAccent, new Pen(outline, 1));
        var font = (FontFamily)family!;
        _typeface = new Typeface(font, FontStyle.Normal, FontWeight.SemiBold);
        _plain = Text(_typeface.Value, text, out _plainAt);
        _hotColour = _onAccent.Color;
        _hot = Text(_typeface.Value, new ImmutableSolidColorBrush(_hotColour), out _hotAt);
        Watch(true);
        InvalidateVisual();
    }

    private void Watch(bool on)
    {
        foreach (var brush in new[] { _accent, _onAccent })
        {
            if (brush is null)
            {
                continue;
            }

            brush.PropertyChanged -= OnBrushChanged;
            if (on)
            {
                brush.PropertyChanged += OnBrushChanged;
            }
        }
    }

    private void OnBrushChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isHot)
        {
            InvalidateVisual(); // only the hot Slice shows the accent
        }
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    // A TextLayout is laid out once and drawn from then on (FormattedText.Draw would lay the text out again at each frame: 2.6 KB each).
    private TextLayout Text(Typeface typeface, IBrush brush, out Point at)
    {
        var text = new TextLayout(_label, typeface, LabelSize, brush);
        at = new Point(_labelCentre.X - (text.Width / 2), _labelCentre.Y - (text.Height / 2));
        return text;
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>Degrees are clockwise from twelve o'clock, as in the hit-test: x grows with sin, y (down) shrinks with cos.</summary>
    private static Point Position(Point centre, double radius, double radians) =>
        new(centre.X + (radius * Math.Sin(radians)), centre.Y - (radius * Math.Cos(radians)));

    private static void Circle(StreamGeometryContext path, Point centre, double radius)
    {
        var size = new Size(radius, radius);
        path.BeginFigure(new Point(centre.X - radius, centre.Y), true);
        path.ArcTo(new Point(centre.X + radius, centre.Y), size, 0, false, SweepDirection.Clockwise);
        path.ArcTo(new Point(centre.X - radius, centre.Y), size, 0, false, SweepDirection.Clockwise);
        path.EndFigure(true);
    }

    private static StreamGeometry Build(Kalei.Donut.Slice slice, DonutShape shape, Point centre)
    {
        if (slice.SweepDegrees >= 360)
        {
            // One Slice is a closed ring: an arc from a point to itself has no direction, so each circle is two half arcs, and the two circles
            // are filled with the even-odd rule so that the inner one is a hole.
            var ring = new StreamGeometry();
            using (var path = ring.Open())
            {
                path.SetFillRule(FillRule.EvenOdd);
                Circle(path, centre, shape.OuterRadius);
                Circle(path, centre, shape.InnerRadius);
            }

            return ring;
        }

        // The sweep of a Slice never passes 180 degrees (two Slices at the most have a half circle each), so no arc is a large arc.
        var start = Radians(slice.StartDegrees);
        var end = Radians(slice.StartDegrees + slice.SweepDegrees);
        var outer = new Size(shape.OuterRadius, shape.OuterRadius);
        var inner = new Size(shape.InnerRadius, shape.InnerRadius);
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(Position(centre, shape.OuterRadius, start), true);
            path.ArcTo(Position(centre, shape.OuterRadius, end), outer, 0, false, SweepDirection.Clockwise);
            path.LineTo(Position(centre, shape.InnerRadius, end));
            path.ArcTo(Position(centre, shape.InnerRadius, start), inner, 0, false, SweepDirection.CounterClockwise);
            path.EndFigure(true);
        }

        return geometry;
    }
}

/// <summary>The automation peer of the Donut and of its Slices: a control type, and the name and the position in the set that the control sets as attached properties.</summary>
internal sealed class DonutPeer(Control owner, AutomationControlType type) : ControlAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;

    protected override string? GetNameCore() => AutomationProperties.GetName(Owner);

    protected override bool IsKeyboardFocusableCore() => false;
}
