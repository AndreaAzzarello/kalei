using Kalei.Core.Conversions;
using Kalei.Core.Modules;
using Kalei.Tests.Modules;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 10a, criterion 3: the target list comes from the manifests, the Source Format is excluded, the preselection follows the spec.</summary>
public sealed class TargetFormatsTests
{
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    [Theory]
    [InlineData("png")]
    [InlineData("jpg")]
    [InlineData("gif")]
    [InlineData("tiff")]
    [InlineData("webp")]
    public void The_Source_Format_is_never_offered(string from)
    {
        var targets = TargetFormats.For(Catalog, from);

        Assert.NotEmpty(targets);
        Assert.DoesNotContain(from, targets);
    }

    [Fact]
    public void Targets_follow_the_order_of_the_Donut_face()
    {
        var targets = TargetFormats.For(Catalog, "png");

        Assert.Equal(targets.OrderBy(t => Array.IndexOf(TargetFormats.FaceOrder, t)).ToList(), targets);
    }

    [Theory]
    [InlineData("png", "webp")]
    [InlineData("jpg", "webp")]
    [InlineData("gif", "webp")]
    [InlineData("tiff", "webp")]
    [InlineData("webp", "png")]
    public void The_preselected_target_is_the_most_common_one(string from, string expected) =>
        Assert.Equal(expected, TargetFormats.Preselected(Catalog, from));

    [Fact]
    public void A_Format_with_no_pair_has_no_targets_and_no_preselection()
    {
        Assert.Empty(TargetFormats.For(Catalog, "mp3"));
        Assert.Null(TargetFormats.Preselected(Catalog, "mp3"));
    }
}
