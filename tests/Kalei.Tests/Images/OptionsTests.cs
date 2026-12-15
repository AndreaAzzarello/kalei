using System.Runtime.Versioning;
using Kalei.Core.Ipc;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09b, criterion 2: the Options of the images Module, from the Core API in the real sandbox.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class OptionsTests : IDisposable
{
    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public OptionsTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData("jpg", "quality", 0)]
    [InlineData("jpg", "quality", 101)]
    [InlineData("webp", "quality", 1000)]
    [InlineData("png", "pngCompression", 10)]
    [InlineData("png", "pngCompression", -1)]
    [InlineData("tiff", "tiffCompression", "jpeg")]
    [InlineData("png", "maxSize", 15)]
    [InlineData("png", "maxSize", 16385)]
    [InlineData("png", "stripMetadata", "yes")]
    [InlineData("png", "quality", 80)] // a real Option, but not offered for PNG
    [InlineData("jpg", "lossless", true)] // WebP only
    [InlineData("jpg", "sharpen", 1)]
    public async Task A_value_out_of_range_or_not_offered_for_the_pair_is_refused_before_anything_is_opened(string to, string key, object value)
    {
        var source = to == "png" ? ImageTestKit.Sample("jpg") : ImageTestKit.Sample("png");

        var result = await _kit.ConvertAsync(source, to, (key, value));

        Assert.Equal(ErrorCode.UnsupportedOption, result.Error);
        Assert.Null(result.OutputPath);
        Assert.False(Directory.Exists(_kit.OutputFolder) && Directory.GetFileSystemEntries(_kit.OutputFolder).Length > 0);
    }

    private async Task<string> ConvertOkAsync(string source, string to, params (string Key, object Value)[] options)
    {
        var result = await _kit.ConvertAsync(source, to, options);
        Assert.True(result.Succeeded, result.Error?.ToString());
        return result.OutputPath!;
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("webp")]
    public async Task Quality_changes_the_size_of_the_Output(string to)
    {
        var source = _kit.Noise("png");

        var low = new FileInfo(await ConvertOkAsync(source, to, ("quality", 10))).Length;
        File.Delete(Directory.GetFiles(_kit.OutputFolder).Single());
        var high = new FileInfo(await ConvertOkAsync(source, to, ("quality", 95))).Length;

        Assert.True(low < high, $"quality 10 gave {low} bytes, 95 gave {high}");
    }

    [Fact]
    public async Task Lossless_WebP_gives_back_the_pixels_exactly_and_the_default_does_not()
    {
        var source = _kit.Noise("png");
        var original = IndependentDecoder.Decode(source, "png");

        var lossless = IndependentDecoder.Decode(await ConvertOkAsync(source, "webp", ("lossless", true)), "webp");
        File.Delete(Directory.GetFiles(_kit.OutputFolder).Single());
        var lossy = IndependentDecoder.Decode(await ConvertOkAsync(source, "webp"), "webp");

        Assert.Equal(0, original.MeanDifference(lossless));
        Assert.True(original.MeanDifference(lossy) > 0);
    }

    [Fact]
    public async Task PNG_compression_level_changes_the_size_and_never_the_pixels()
    {
        var source = _kit.As(_kit.Gradient(256, 256), "tiff");

        var none = await ConvertOkAsync(source, "png", ("pngCompression", 0));
        var noneBytes = new FileInfo(none).Length;
        var noneImage = IndependentDecoder.Decode(none, "png");
        File.Delete(none);
        var best = await ConvertOkAsync(source, "png", ("pngCompression", 9));

        Assert.True(new FileInfo(best).Length < noneBytes);
        Assert.Equal(0, noneImage.MeanDifference(IndependentDecoder.Decode(best, "png")));
    }

    [Fact]
    public async Task TIFF_compression_is_chosen_by_the_Option()
    {
        var source = _kit.Gradient(256, 256);
        var sizes = new Dictionary<string, long>();
        foreach (var mode in new[] { "none", "lzw", "deflate" })
        {
            var output = await ConvertOkAsync(source, "tiff", ("tiffCompression", mode));
            sizes[mode] = new FileInfo(output).Length;
            File.Delete(output);
        }

        Assert.True(sizes["none"] > sizes["lzw"] && sizes["none"] > sizes["deflate"], string.Join(", ", sizes));
    }

    [Fact]
    public async Task MaxSize_scales_the_longer_side_down_keeping_the_proportions()
    {
        var output = await ConvertOkAsync(_kit.As(_kit.Gradient(400, 200), "tiff"), "png", ("maxSize", 100));

        var image = IndependentDecoder.Decode(output, "png");
        Assert.Equal((100, 50), (image.Width, image.Height));
    }

    [Fact]
    public async Task MaxSize_never_enlarges_a_picture_and_no_value_means_no_resizing()
    {
        var small = _kit.Gradient(50, 40, "small.png");

        var same = IndependentDecoder.Decode(await ConvertOkAsync(small, "jpg", ("maxSize", 1000)), "jpg");
        File.Delete(Directory.GetFiles(_kit.OutputFolder).Single());
        var none = IndependentDecoder.Decode(await ConvertOkAsync(_kit.Gradient(400, 200), "jpg"), "jpg");

        Assert.Equal((50, 40), (same.Width, same.Height));
        Assert.Equal((400, 200), (none.Width, none.Height));
    }

    [Fact]
    public async Task The_limit_of_the_target_Format_is_checked_on_the_resized_picture()
    {
        var wide = PngEncoder.Write(_root.Combine("wide.png"), 20_000, 10, (_, _) => (10, 20, 30, 255)); // above the 16,383 px of WebP

        var refused = await _kit.ConvertAsync(wide, "webp");
        var resized = await _kit.ConvertAsync(wide, "webp", ("maxSize", 4000));

        Assert.Equal(ErrorCode.Pixels, refused.Error);
        Assert.True(resized.Succeeded, resized.Error?.ToString());
        var image = IndependentDecoder.Decode(resized.OutputPath!, "webp");
        Assert.Equal(4000, image.Width);
    }
}
