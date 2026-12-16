namespace Kalei.Donut;

/// <summary>The ring: radii in any one unit (the control uses device-independent pixels) and the angular gap left between two Slices.</summary>
public sealed record DonutShape
{
    /// <exception cref="ArgumentException">A value is not finite, 0 &lt; inner &lt; outer does not hold, or the gap is not in [0, 45): 45 degrees is a Slice of a Donut with 8.</exception>
    public DonutShape(double innerRadius, double outerRadius, double gapDegrees)
    {
        if (!double.IsFinite(innerRadius) || !double.IsFinite(outerRadius) || !double.IsFinite(gapDegrees))
        {
            throw new ArgumentException("The shape of the Donut holds a value that is not finite.");
        }

        if (innerRadius <= 0 || outerRadius <= innerRadius)
        {
            throw new ArgumentException("The radii of the Donut must satisfy 0 < inner < outer.");
        }

        if (gapDegrees is < 0 or >= 360.0 / DonutFace.MaxSlices)
        {
            throw new ArgumentException("The gap of the Donut must be at least 0 and less than a Slice of a full Donut.");
        }

        InnerRadius = innerRadius;
        OuterRadius = outerRadius;
        GapDegrees = gapDegrees;
    }

    /// <summary>Inside this radius is the Hub.</summary>
    public double InnerRadius { get; }

    /// <summary>From this radius outwards is outside the ring.</summary>
    public double OuterRadius { get; }

    /// <summary>Angular gap between two neighbouring Slices; a Donut with one Slice is a closed ring and has none.</summary>
    public double GapDegrees { get; }
}

/// <summary>Why a Donut has the Slices it has (or none).</summary>
public enum DonutOutcome
{
    /// <summary>1 to 8 Slices were laid out.</summary>
    Ready,

    /// <summary>No target: nothing to lay out.</summary>
    NoTargets,

    /// <summary>More than <see cref="DonutFace.MaxSlices"/> targets: nothing is laid out. The back Face comes with the first Module that needs it.</summary>
    TooManyTargets,
}

/// <summary>
/// One Slice. Angles are in degrees, clockwise from twelve o'clock, and already exclude the gap: the control draws
/// exactly [<see cref="StartDegrees"/>, <see cref="StartDegrees"/> + <see cref="SweepDegrees"/>) and the hit-test uses the same numbers.
/// The start of Slice 0 is negative (it crosses twelve o'clock); the others are in [0, 360).
/// </summary>
public readonly record struct Slice(int Index, string Format, double StartDegrees, double SweepDegrees);

/// <summary>The layout of a Donut. Format ids are the canonical ones of the manifests (lower case) and are compared as they come (ordinal).</summary>
public sealed class DonutFace
{
    /// <summary>A Donut holds at most this many Slices (glossary: Face).</summary>
    public const int MaxSlices = 8;

    private DonutFace(DonutOutcome outcome, IReadOnlyList<Slice> slices, DonutShape shape)
    {
        Outcome = outcome;
        Slices = slices;
        Shape = shape;
    }

    public DonutOutcome Outcome { get; }

    /// <summary>In the order of the formats given, clockwise from twelve o'clock; empty unless <see cref="Outcome"/> is Ready.</summary>
    public IReadOnlyList<Slice> Slices { get; }

    public DonutShape Shape { get; }

    /// <summary>Lays out one Slice per format, the first one centred at twelve o'clock.</summary>
    /// <exception cref="ArgumentException">A format is empty or repeated.</exception>
    public static DonutFace Layout(IReadOnlyList<string> formats, DonutShape shape)
    {
        ArgumentNullException.ThrowIfNull(formats);
        ArgumentNullException.ThrowIfNull(shape);
        FormatIds.RequireDistinct(formats, nameof(formats));

        if (formats.Count == 0)
        {
            return new DonutFace(DonutOutcome.NoTargets, [], shape);
        }

        if (formats.Count > MaxSlices)
        {
            return new DonutFace(DonutOutcome.TooManyTargets, [], shape);
        }

        var n = formats.Count;
        var step = 360.0 / n;
        var sweep = step - EffectiveGap(n, shape);
        var slices = new Slice[n];
        for (var i = 0; i < n; i++)
        {
            slices[i] = new Slice(i, formats[i], (i * step) - (sweep / 2), sweep);
        }

        return new DonutFace(DonutOutcome.Ready, slices, shape);
    }

    /// <summary>
    /// The index of the Slice under the point, or null over the Hub, in a gap, outside the ring, for a point that is not finite
    /// and always when the Donut is not Ready. The point is relative to the centre, x to the right and y down (as on the screen).
    /// The radius limits are half-open: the inner radius is in the ring, the outer one is outside. A Slice owns its start edge, not its end edge.
    /// </summary>
    public int? HitTest(double dx, double dy)
    {
        if (Outcome != DonutOutcome.Ready || !double.IsFinite(dx) || !double.IsFinite(dy))
        {
            return null;
        }

        var radius = Math.Sqrt((dx * dx) + (dy * dy)); // overflow gives infinity, which is outside
        if (radius < Shape.InnerRadius || radius >= Shape.OuterRadius)
        {
            return null;
        }

        var n = Slices.Count;
        var step = 360.0 / n;

        // Clockwise from twelve, moved by half a Slice so that Slice 0 starts at 0 and every Slice is [i * step, (i + 1) * step).
        var shifted = (Math.Atan2(dx, -dy) * (180 / Math.PI)) + (step / 2);
        if (shifted < 0)
        {
            shifted += 360;
        }
        else if (shifted >= 360)
        {
            shifted -= 360;
        }

        var index = Math.Min((int)(shifted / step), n - 1);
        var halfGap = EffectiveGap(n, Shape) / 2;

        // Rounding can put a point on an edge a hair outside its Slice; with no gap that would be "no Slice", so the offset is held inside [0, step).
        var offset = Math.Clamp(shifted - (index * step), 0, Math.BitDecrement(step));
        return offset >= halfGap && offset < step - halfGap ? index : null;
    }

    /// <summary>A closed ring (one Slice) has no gap: a cut at the top would look like a drawing fault.</summary>
    internal static double EffectiveGap(int slices, DonutShape shape) => slices == 1 ? 0 : shape.GapDegrees;
}

internal static class FormatIds
{
    /// <summary>Format ids must be non-empty and pairwise different (ordinal): a repeat is a mistake of the caller.</summary>
    public static void RequireDistinct(IReadOnlyList<string> formats, string parameter)
    {
        var seen = new HashSet<string>(formats.Count, StringComparer.Ordinal);
        foreach (var format in formats)
        {
            if (string.IsNullOrEmpty(format))
            {
                throw new ArgumentException("A format id is empty.", parameter);
            }

            if (!seen.Add(format))
            {
                throw new ArgumentException("A format id is repeated.", parameter);
            }
        }
    }
}
