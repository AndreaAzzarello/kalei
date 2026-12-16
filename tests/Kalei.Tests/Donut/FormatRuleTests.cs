using Kalei.Core.Conversions;
using Kalei.Core.Modules;
using Kalei.Donut;
using Kalei.Tests.Modules;
using Xunit;

namespace Kalei.Tests.Donut;

/// <summary>Ticket 11, criteria 1 and 4: the Formats valid for a mix of files, the files skipped as "already in this format", and "split the Batch".</summary>
public sealed class FormatRuleTests
{
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);
    private static readonly string[] Order = TargetFormats.FaceOrder;

    private static FileFormats Real(string source) => new(source, TargetFormats.For(Catalog, source));

    private static readonly FileFormats Txt = new("txt", ["txt"]);
    private static readonly FileFormats Md = new("md", ["txt", "html"]);
    private static readonly FileFormats Csv = new("csv", ["xlsx", "json"]);

    [Fact]
    public void One_file_is_offered_the_targets_of_its_Format_with_the_Source_left_out()
    {
        var expected = Catalog.Manifests.SelectMany(m => m.Pairs).Where(p => p.From == "png").Select(p => p.To).Distinct().ToList();

        var offer = FormatRule.For([Real("png")], Order);

        Assert.DoesNotContain("png", offer.Formats);
        Assert.Equal(expected.Count, offer.Formats.Count);
        Assert.All(expected, e => Assert.Contains(e, offer.Formats));
        Assert.False(offer.SplitBatch);
        // The Donut of that file has one Slice per target, none for the Source.
        var face = DonutFace.Layout(offer.Formats, DonutFaceTests.Shape);
        Assert.Equal(expected.Count, face.Slices.Count);
        Assert.DoesNotContain(face.Slices, s => s.Format == "png");
    }

    [Fact]
    public void The_offer_follows_the_order_of_the_faces_and_the_rest_goes_last_in_ordinal_order()
    {
        var file = new FileFormats("x", ["zz", "png", "aa", "webp"]);

        Assert.Equal(["webp", "png", "aa", "zz"], FormatRule.For([file], Order).Formats);
    }

    [Fact]
    public void Two_Formats_are_offered_what_both_can_become_and_what_each_already_is()
    {
        var files = new[] { Real("png"), Real("jpg") };

        var offer = FormatRule.For(files, Order);

        Assert.Contains("webp", offer.Formats);
        Assert.Contains("png", offer.Formats); // the JPG converts to it, the PNG is skipped
        Assert.Contains("jpg", offer.Formats);
        Assert.Equal([0], FormatRule.Skipped(files, "png"));
        Assert.Equal([1], FormatRule.Skipped(files, "jpg"));
        Assert.Empty(FormatRule.Skipped(files, "webp"));
    }

    [Fact]
    public void Files_already_in_the_chosen_Format_are_skipped_by_their_position()
    {
        var files = new[] { Real("png"), Real("jpg"), Real("png") };

        Assert.Equal([0, 2], FormatRule.Skipped(files, "png"));
    }

    [Fact]
    public void A_Format_that_would_leave_nothing_to_convert_is_not_offered()
    {
        var offer = FormatRule.For([Real("png"), Real("png")], Order);

        Assert.DoesNotContain("png", offer.Formats);
        Assert.Contains("webp", offer.Formats);
    }

    [Fact]
    public void Files_with_no_Format_in_common_give_the_split_the_Batch_result()
    {
        var offer = FormatRule.For([Real("png"), Csv], Order);

        Assert.True(offer.SplitBatch);
        Assert.Empty(offer.Formats);
    }

    [Fact]
    public void Where_the_manifest_has_the_pair_TXT_to_TXT_is_offered_and_converts()
    {
        var offer = FormatRule.For([Txt, Txt], Order);

        Assert.Equal(["txt"], offer.Formats);
        Assert.Empty(FormatRule.Skipped([Txt, Txt], "txt")); // converts: it is a real pair
        Assert.Equal(["txt"], FormatRule.For([Txt, Md], Order).Formats); // html is not valid for the TXT file
    }

    [Fact]
    public void Files_that_are_each_others_target_offer_both_and_files_with_nothing_in_common_split()
    {
        var onlyPng = new FileFormats("png", ["webp"]);
        var onlyWebp = new FileFormats("webp", ["png"]);

        // png: the first is already png, the second converts; webp: the first converts, the second is already webp.
        Assert.Equal(["webp", "png"], FormatRule.For([onlyPng, onlyWebp], Order).Formats);
        Assert.True(FormatRule.For([new FileFormats("a", ["b"]), new FileFormats("c", ["d"])], Order).SplitBatch);
    }

    [Fact]
    public void A_Format_not_offered_cannot_be_chosen_to_skip_files()
    {
        Assert.Throws<ArgumentException>(() => FormatRule.Skipped([Real("png"), Csv], "webp"));
        Assert.Throws<ArgumentException>(() => FormatRule.Skipped([Real("png"), Real("png")], "png"));
    }

    [Fact]
    public void Format_ids_are_compared_as_they_come_so_PNG_and_png_are_not_mixed_up()
    {
        var upper = new FileFormats("jpg", ["PNG"]);
        var lower = new FileFormats("gif", ["png"]);

        Assert.True(FormatRule.For([upper, lower], Order).SplitBatch);
        Assert.Equal(["PNG"], FormatRule.For([upper], Order).Formats);
    }

    [Fact]
    public void No_files_is_a_mistake_of_the_caller_and_so_are_repeats_and_empty_ids()
    {
        Assert.Throws<ArgumentException>(() => FormatRule.For([], Order));
        Assert.Throws<ArgumentException>(() => FormatRule.For([new FileFormats("png", ["webp", "webp"])], Order));
        Assert.Throws<ArgumentException>(() => FormatRule.For([Real("png")], ["webp", "png", "webp"]));
        Assert.Throws<ArgumentException>(() => FormatRule.For([new FileFormats("", ["webp"])], Order));
        Assert.Throws<ArgumentException>(() => FormatRule.For([new FileFormats("png", ["webp", ""])], Order));
        Assert.Throws<ArgumentNullException>(() => FormatRule.For(null!, Order));
        Assert.Throws<ArgumentNullException>(() => FormatRule.For([Real("png")], null!));
        Assert.Throws<ArgumentNullException>(() => FormatRule.Skipped(null!, "png"));
    }

    [Fact]
    public void Ten_thousand_files_are_answered_in_one_pass()
    {
        FileFormats[] kinds = [Real("png"), Real("jpg")];
        var files = new List<FileFormats>();
        for (var i = 0; i < 10_000; i++)
        {
            files.Add(kinds[i % 2]);
        }

        var offer = FormatRule.For(files, Order);

        Assert.Contains("webp", offer.Formats);
        Assert.Equal(5_000, FormatRule.Skipped(files, "png").Count);
    }
}
