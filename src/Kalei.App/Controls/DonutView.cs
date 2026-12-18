using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Kalei.Donut;

namespace Kalei.App;

/// <summary>
/// The Donut of ticket 12a: the Slices of a <see cref="DonutFace"/> around the Bloom (the Hub), the Slice under the cursor in the Category accent.
/// It is a control and not an host: the window that shows it (ticket 12b) gives it a Face, tells it where the cursor is and reads
/// <see cref="HotIndex"/> on release. It never takes the focus and is not in the tab order: the keyboard way to every Format is the Format list
/// of the main window. For a screen reader it is a list with one item per Slice ("Convert to WEBP", n of N).
/// </summary>
public sealed class DonutView : Panel
{
    /// <summary>The ring of the brief: 52 and 120 DIP, a gap of 4 degrees (design brief, Donut). The one place these numbers are written.</summary>
    public static readonly DonutShape Shape = new(52, 120, 4);

    /// <summary>0 hidden, 1 shown: the opening animates it (opacity, and a scale from 0.85).</summary>
    public static readonly StyledProperty<double> RevealProperty = AvaloniaProperty.Register<DonutView, double>(nameof(Reveal), 1);

    private const double Pad = 2; // room for the 1 px outline of the outer edge
    private const double HubSize = 40;
    private static readonly double Side = (2 * (Shape.OuterRadius + Pad)) + 1;
    private const double StartScale = 0.85;

    private static readonly Animation Opening = new()
    {
        Duration = TimeSpan.FromMilliseconds(160),
        Easing = new CubicEaseOut(),
        FillMode = FillMode.None,
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(RevealProperty, 0.0) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(RevealProperty, 1.0) } },
        },
    };

    private readonly Localizer _text;
    private readonly Func<bool> _animationsEnabled;
    private readonly BloomIcon _hub = new() { Width = HubSize, Height = HubSize, Focusable = false, IsHitTestVisible = false };
    private readonly ScaleTransform _scale = new();
    private readonly List<DonutSlice> _slices = [];
    private DonutFace? _face;
    private int _hot = -1;

    public DonutView(Localizer text, Func<bool> animationsEnabled)
    {
        _text = text;
        _animationsEnabled = animationsEnabled;
        Focusable = false;
        IsTabStop = false;
        Background = Brushes.Transparent; // so the pointer reaches the view
        UseLayoutRounding = false; // the Slices are placed where the geometry says, not nudged to whole pixels
        RenderTransform = _scale;
        AutomationProperties.SetName(this, text["target.list.a11y"]);
        AutomationProperties.SetAccessibilityView(_hub, AccessibilityView.Raw);
        Children.Add(_hub);
    }

    public double Reveal
    {
        get => GetValue(RevealProperty);
        set => SetValue(RevealProperty, value);
    }

    /// <summary>The Slices to draw; null or a Face that is not Ready leaves only the Hub. Build it with <see cref="Shape"/>.</summary>
    public DonutFace? Face
    {
        get => _face;
        set
        {
            _face = value;
            PointAt(null);
            Children.RemoveAll(_slices);
            _slices.Clear();
            if (value is { Outcome: DonutOutcome.Ready })
            {
                foreach (var slice in value.Slices)
                {
                    var name = _text.Format("donut.slice.a11y", Localizer.FormatName(slice.Format));
                    var drawn = new DonutSlice(slice, value.Shape, Centre, Localizer.FormatName(slice.Format), name, value.Slices.Count);
                    _slices.Add(drawn);
                    Children.Add(drawn);
                }
            }

            InvalidateMeasure();
        }
    }

    /// <summary>The Slice under the cursor, or null.</summary>
    public int? HotIndex => _hot >= 0 ? _hot : null;

    /// <summary>The centre of the ring: half a DIP past the whole margin, so that the outline at twelve, three, six and nine o'clock falls on whole pixels at 100% and 200%.</summary>
    private Point Centre { get; } = new(Shape.OuterRadius + Pad + 0.5, Shape.OuterRadius + Pad + 0.5);

    /// <summary>
    /// Tells the Donut where the cursor is (null: nowhere). The point is in the coordinates of this view (a host takes it with <c>e.GetPosition(donut)</c>,
    /// which already follows the opening scale: while it opens, what is hit is what is drawn). The host calls it during a drag; the pointer calls it when the cursor moves over the view.
    /// </summary>
    public void PointAt(Point? point)
    {
        var next = point is { } p ? _face?.HitTest(p.X - Centre.X, p.Y - Centre.Y) ?? -1 : -1;
        if (next == _hot)
        {
            return;
        }

        if (_hot >= 0)
        {
            _slices[_hot].IsHot = false;
        }

        if (next >= 0)
        {
            _slices[next].IsHot = true;
        }

        _hot = next;
    }

    /// <summary>
    /// Opens the Donut: 160 ms, ease-out, a fade and a scale from 0.85 (design brief). With Windows "Reduce animations" on there is no animation at all:
    /// the Donut is shown as it is, in the same frame. The setting is read at each opening.
    /// </summary>
    public async Task OpenAsync()
    {
        if (!_animationsEnabled())
        {
            Show(1);
            return;
        }

        // Reveal stays 1 (its resting value) and the animation only draws the way from 0, as AccentTransition does: when the animation lets go
        // the value falls back to 1 and not to a hidden state, so nothing blinks at its end. The Donut is hidden by hand until the first frame.
        Show(0);
        try
        {
            await Opening.RunAsync(this);
        }
        finally
        {
            Show(Reveal);
        }
    }

    private void Show(double reveal)
    {
        Opacity = reveal;
        _scale.ScaleX = _scale.ScaleY = StartScale + ((1 - StartScale) * reveal); // the origin is the centre of the view, which is the centre of the ring
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(child is DonutSlice slice ? slice.Frame.Size : new Size(HubSize, HubSize));
        }

        return new Size(Side, Side);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _hub.Arrange(new Rect(Centre.X - (HubSize / 2), Centre.Y - (HubSize / 2), HubSize, HubSize));
        foreach (var slice in _slices)
        {
            slice.Arrange(slice.Frame);
        }

        return new Size(Side, Side); // not finalSize: in a larger container the view keeps its size and is centred, so its centre stays the centre of the ring
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        PointAt(e.GetPosition(this));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PointAt(null);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RevealProperty)
        {
            Show(Reveal);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DonutPeer(this, AutomationControlType.List);
}
