using Kalei.Donut;
using Xunit;

namespace Kalei.Tests.Donut;

/// <summary>Ticket 11, criterion 2: a point is over exactly one Slice or over none (Hub, gap, outside the ring).</summary>
public sealed class DonutHitTestTests
{
    private static readonly DonutShape Shape = DonutFaceTests.Shape; // inner 40, outer 100, gap 4

    /// <summary>A point at <paramref name="degrees"/> clockwise from twelve and <paramref name="radius"/> from the centre; y points down, as on the screen.</summary>
    private static (double Dx, double Dy) At(double degrees, double radius)
    {
        var a = degrees * Math.PI / 180;
        return (radius * Math.Sin(a), -radius * Math.Cos(a));
    }

    private static int? Hit(DonutFace face, double degrees, double radius)
    {
        var (dx, dy) = At(degrees, radius);
        return face.HitTest(dx, dy);
    }

    [Fact]
    public void Straight_up_is_the_first_Slice_and_the_Slices_follow_clockwise()
    {
        var face = DonutFace.Layout(DonutFaceTests.Formats(4), Shape);

        Assert.Equal(0, face.HitTest(0, -70)); // twelve o'clock
        Assert.Equal(1, face.HitTest(70, 0)); // three o'clock
        Assert.Equal(2, face.HitTest(0, 70)); // six o'clock
        Assert.Equal(3, face.HitTest(-70, 0)); // nine o'clock
    }

    [Fact]
    public void The_first_Slice_covers_both_sides_of_twelve_o_clock()
    {
        var face = DonutFace.Layout(DonutFaceTests.Formats(8), Shape);

        Assert.Equal(0, Hit(face, 1, 70));
        Assert.Equal(0, Hit(face, 359, 70));
        Assert.Equal(0, Hit(face, 20, 70)); // 22.5 is the middle of the gap to Slice 1; 20 is inside Slice 0
        Assert.Equal(0, Hit(face, -20, 70));
    }

    [Fact]
    public void The_Hub_and_the_outside_are_no_Slice_and_the_radius_limits_are_half_open()
    {
        var face = DonutFace.Layout(DonutFaceTests.Formats(4), Shape);

        Assert.Null(face.HitTest(0, 0)); // the centre
        Assert.Null(face.HitTest(0, -39.9)); // just inside the Hub
        Assert.Equal(0, face.HitTest(0, -40)); // the inner radius belongs to the ring
        Assert.Equal(0, face.HitTest(0, -99.9));
        Assert.Null(face.HitTest(0, -100)); // the outer radius is already outside
        Assert.Null(face.HitTest(0, -1000));
    }

    [Fact]
    public void The_gap_between_two_Slices_is_no_Slice()
    {
        var face = DonutFace.Layout(DonutFaceTests.Formats(4), Shape); // Slices end 2 degrees before 45, 135, 225, 315

        Assert.Null(Hit(face, 45, 70));
        Assert.Null(Hit(face, 44, 70));
        Assert.Null(Hit(face, 46, 70));
        Assert.Equal(0, Hit(face, 42, 70));
        Assert.Equal(1, Hit(face, 48, 70));
    }

    [Fact]
    public void One_Slice_is_a_closed_ring_with_no_gap_anywhere()
    {
        var face = DonutFace.Layout(["webp"], Shape);

        for (var degrees = 0.0; degrees < 360; degrees += 0.5)
        {
            Assert.Equal(0, Hit(face, degrees, 70));
        }

        Assert.Null(face.HitTest(0, 0));
        Assert.Null(face.HitTest(0, -100));
    }

    [Fact]
    public void A_point_that_is_not_a_number_is_over_nothing()
    {
        var face = DonutFace.Layout(DonutFaceTests.Formats(4), Shape);

        Assert.Null(face.HitTest(double.NaN, -70));
        Assert.Null(face.HitTest(0, double.NaN));
        Assert.Null(face.HitTest(double.PositiveInfinity, 0));
        Assert.Null(face.HitTest(0, double.NegativeInfinity));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void A_Donut_that_is_not_Ready_is_over_nothing_whatever_the_point(int targets)
    {
        var face = DonutFace.Layout([.. Enumerable.Range(0, targets).Select(i => "f" + i)], Shape);

        Assert.NotEqual(DonutOutcome.Ready, face.Outcome);
        Assert.Null(face.HitTest(0, -70));
        Assert.Null(face.HitTest(70, 0));
        Assert.Null(face.HitTest(0, 0));
    }

    [Fact]
    public void Property_a_point_inside_a_Slice_hits_that_Slice_and_a_point_in_a_gap_the_Hub_or_outside_hits_none()
    {
        // The expected answer comes from how each point is built (from the Slice's own centre and width), never from HitTest.
        var random = new Random(20261216);
        foreach (var n in Enumerable.Range(1, 8))
        {
            var face = DonutFace.Layout(DonutFaceTests.Formats(n), Shape);
            var step = 360.0 / n;
            var gap = n == 1 ? 0 : Shape.GapDegrees;
            for (var k = 0; k < 10_000; k++)
            {
                var i = random.Next(n);
                var centre = i * step;
                var ringRadius = Shape.InnerRadius + (random.NextDouble() * (Shape.OuterRadius - Shape.InnerRadius - 0.001));

                // Inside: at most 90% of the way from the centre of the Slice to its edge (never on the edge).
                var inside = centre + ((random.NextDouble() * 2 - 1) * 0.9 * (step - gap) / 2);
                Assert.Equal(i, Hit(face, inside, ringRadius));

                // The Hub and the outside, at any angle.
                var any = random.NextDouble() * 360;
                Assert.Null(Hit(face, any, random.NextDouble() * (Shape.InnerRadius - 0.001)));
                Assert.Null(Hit(face, any, Shape.OuterRadius + (random.NextDouble() * 500)));

                // The gap after Slice i: between 10% and 90% of the way across it (with one Slice there is none).
                if (n > 1)
                {
                    var inGap = centre + (step / 2) + ((random.NextDouble() * 2 - 1) * 0.9 * gap / 2);
                    Assert.Null(Hit(face, inGap, ringRadius));
                }
            }
        }
    }

    [Fact]
    public void Property_a_point_on_the_edge_of_two_Slices_with_no_gap_is_over_exactly_one_of_them()
    {
        var shape = new DonutShape(40, 100, 0);
        foreach (var n in Enumerable.Range(2, 7))
        {
            var face = DonutFace.Layout(DonutFaceTests.Formats(n), shape);
            for (var i = 0; i < n; i++)
            {
                var edge = (i + 0.5) * 360.0 / n;
                var hit = Hit(face, edge, 70);

                Assert.NotNull(hit);
                Assert.True(hit == i || hit == (i + 1) % n, $"n={n} edge after Slice {i} hit {hit}");
            }
        }
    }
}
