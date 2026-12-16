using Kalei.Donut;
using Xunit;

namespace Kalei.Tests.Donut;

/// <summary>Ticket 11, criteria 1 and 3: where the Slices are, for 1 to 8 targets, and what happens with none or more than 8.</summary>
public sealed class DonutFaceTests
{
    internal static readonly DonutShape Shape = new(40, 100, 4);

    private static readonly string[] All = ["webp", "png", "jpg", "avif", "gif", "tiff", "bmp", "ico"];

    internal static string[] Formats(int n) => [.. All.Take(n)];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void From_one_to_eight_targets_the_Slices_are_equal_and_the_first_is_centred_at_twelve(int n)
    {
        var face = DonutFace.Layout(Formats(n), Shape);

        Assert.Equal(DonutOutcome.Ready, face.Outcome);
        Assert.Equal(n, face.Slices.Count);
        var step = 360.0 / n;
        var gap = n == 1 ? 0 : Shape.GapDegrees;
        for (var i = 0; i < n; i++)
        {
            var s = face.Slices[i];
            Assert.Equal(i, s.Index);
            Assert.Equal(Formats(n)[i], s.Format);
            Assert.Equal(step - gap, s.SweepDegrees, 9);
            Assert.Equal(i * step, s.StartDegrees + (s.SweepDegrees / 2), 9); // the middle of Slice i is at i * step, clockwise from twelve
        }
    }

    [Fact]
    public void With_one_target_the_ring_is_closed_with_no_gap()
    {
        var s = Assert.Single(DonutFace.Layout(["webp"], Shape).Slices);

        Assert.Equal(360, s.SweepDegrees, 9);
    }

    [Fact]
    public void With_two_or_more_targets_the_gap_is_left_between_Slices()
    {
        var s = DonutFace.Layout(Formats(4), Shape).Slices;

        Assert.Equal(90 - 4, s[0].SweepDegrees, 9);
        Assert.Equal(4, s[1].StartDegrees - (s[0].StartDegrees + s[0].SweepDegrees), 9);
    }

    [Fact]
    public void The_order_of_the_formats_is_the_order_of_the_Slices_clockwise()
    {
        var face = DonutFace.Layout(["b", "a", "c"], Shape);

        Assert.Equal(["b", "a", "c"], face.Slices.Select(s => s.Format));
    }

    [Fact]
    public void No_targets_is_an_outcome_with_no_Slice()
    {
        var face = DonutFace.Layout([], Shape);

        Assert.Equal(DonutOutcome.NoTargets, face.Outcome);
        Assert.Empty(face.Slices);
    }

    [Fact]
    public void More_than_eight_targets_are_not_laid_out_and_the_case_is_reported()
    {
        var face = DonutFace.Layout([.. Enumerable.Range(0, DonutFace.MaxSlices + 1).Select(i => "f" + i)], Shape);

        Assert.Equal(DonutOutcome.TooManyTargets, face.Outcome);
        Assert.Empty(face.Slices);
    }

    [Fact]
    public void Exactly_eight_targets_are_laid_out()
    {
        Assert.Equal(DonutOutcome.Ready, DonutFace.Layout(Formats(DonutFace.MaxSlices), Shape).Outcome);
    }

    [Fact]
    public void A_repeated_format_is_a_mistake_of_the_caller()
    {
        Assert.Throws<ArgumentException>(() => DonutFace.Layout(["png", "webp", "png"], Shape));
    }

    [Fact]
    public void Formats_are_compared_as_they_come_so_PNG_and_png_are_two_formats()
    {
        var face = DonutFace.Layout(["png", "PNG"], Shape);

        Assert.Equal(2, face.Slices.Count);
    }

    [Fact]
    public void A_missing_list_or_an_empty_format_id_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => DonutFace.Layout(null!, Shape));
        Assert.Throws<ArgumentNullException>(() => DonutFace.Layout(["png"], null!));
        Assert.Throws<ArgumentException>(() => DonutFace.Layout(["png", ""], Shape));
    }

    [Theory]
    [InlineData(0, 100, 4)]
    [InlineData(-1, 100, 4)]
    [InlineData(100, 100, 4)]
    [InlineData(120, 100, 4)]
    [InlineData(40, 100, -0.1)]
    [InlineData(40, 100, 45)]
    [InlineData(40, 100, 90)]
    [InlineData(double.NaN, 100, 4)]
    [InlineData(40, double.PositiveInfinity, 4)]
    [InlineData(40, 100, double.NaN)]
    public void A_shape_that_cannot_be_drawn_is_refused(double inner, double outer, double gap)
    {
        Assert.Throws<ArgumentException>(() => new DonutShape(inner, outer, gap));
    }

    [Theory]
    [InlineData(40, 100, 0)]
    [InlineData(40, 100, 44.9)]
    public void The_limits_of_a_valid_shape_are_accepted(double inner, double outer, double gap)
    {
        var shape = new DonutShape(inner, outer, gap);

        Assert.Equal(gap, shape.GapDegrees);
    }
}
