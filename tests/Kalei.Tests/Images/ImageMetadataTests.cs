using System.Runtime.Versioning;
using Kalei.Worker.Builtin.Images;
using NetVips;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>The date check of the metadata whitelist, without a Worker: only ASCII digits make a date.</summary>
[SupportedOSPlatform("windows")]
public sealed class ImageMetadataTests : IDisposable
{
    private readonly Platform.TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private bool KeepsADate(string text)
    {
        using var image = Image.NewFromFile(PngEncoder.Write(_root.Combine("m.png"), 8, 8));
        using var tagged = image.Mutate(m => m.Set(GValue.GStrType, "exif-ifd0-DateTime", text));
        using var clean = ImageMetadata.Whitelisted(tagged);
        return clean.Contains("exif-data");
    }

    [Fact]
    public void An_ASCII_date_is_kept()
    {
        Assert.True(KeepsADate("2024:05:17 10:20:30"));
    }

    [Theory]
    [InlineData("٢٠٢٤:٠٥:١٧ ١٠:٢٠:٣٠")] // Arabic-Indic digits
    [InlineData("２０２４:０５:１７ １０:２０:３０")] // full-width digits
    [InlineData("2024:05:17 10:20:3x")]
    public void A_text_that_is_not_an_ASCII_date_is_dropped(string text)
    {
        Assert.False(KeepsADate(text));
    }
}
