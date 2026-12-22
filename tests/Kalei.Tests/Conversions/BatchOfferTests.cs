using Kalei.Core.Conversions;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 14a: the targets of a Batch follow the Format rule of the Donut library (ticket 11).</summary>
public sealed class BatchOfferTests
{
    private static BatchItem Item(string format, params string[] targets) => new() { Path = "x." + format, Format = format, Targets = targets };

    [Fact]
    public void A_Format_is_offered_when_every_file_converts_to_it_or_already_is_it() =>
        Assert.Equal(["webp"], BatchRunner.Offer([Item("png", "webp", "jpg"), Item("webp", "png", "jpg"), Item("tiff", "webp")]));

    [Fact]
    public void The_offer_is_in_the_order_of_the_Donut_faces() =>
        Assert.Equal(["webp", "jpg"], BatchRunner.Offer([Item("png", "jpg", "webp"), Item("tiff", "jpg", "webp")]));

    [Fact]
    public void Skipped_rows_do_not_count() =>
        Assert.Equal(["webp"], BatchRunner.Offer([Item("png", "webp"), Item("jpg", "png") with { Skip = SkipReason.OverLimit }]));

    [Fact]
    public void With_no_format_in_common_or_no_file_at_all_nothing_is_offered()
    {
        Assert.Empty(BatchRunner.Offer([Item("png", "webp"), Item("csv", "xlsx")]));
        Assert.Empty(BatchRunner.Offer([new BatchItem { Path = "a", Skip = SkipReason.Unsupported }]));
        Assert.Empty(BatchRunner.Offer([]));
    }
}
