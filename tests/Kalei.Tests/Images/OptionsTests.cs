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
}
