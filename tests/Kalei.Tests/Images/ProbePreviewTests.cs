using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09a, criterion 4: Probe answers from the header, Preview from a bounded decode, both in the real sandbox and as IPC v1 says.</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class ProbePreviewTests : IDisposable
{
    private readonly TempFolder _root = new();
    private readonly SandboxFixture _sandbox;
    private readonly ImageTestKit _kit;

    public ProbePreviewTests(SandboxFixture sandbox)
    {
        _sandbox = sandbox;
        _kit = new ImageTestKit(sandbox, _root);
    }

    public void Dispose() => _root.Dispose();

    private async Task<RequestOutcome> AskAsync(string path, Func<int, IpcMessage> request)
    {
        using var source = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var session = new WorkerSession(_sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules),
            _kit.Log, WatchdogTimes.Default);
        return await session.RunAsync(request((int)source.DangerousGetHandle()), new RequestOptions { Timeout = TimeSpan.FromSeconds(30), Handles = [source] }, null,
            TestContext.Current.CancellationToken);
    }

    private Task<RequestOutcome> ProbeAsync(string path, string? candidate = null) => AskAsync(path, h => new ProbeMessage { Source = h, Candidate = candidate });

    private Task<RequestOutcome> PreviewAsync(string path, int maxSize) => AskAsync(path, h => new PreviewMessage { Source = h, MaxSize = maxSize });

    public static TheoryData<string> AllSources() => [.. ImageTestKit.Sources];

    [Theory]
    [MemberData(nameof(AllSources))]
    public async Task Probe_gives_the_Format_and_the_size_from_the_header(string format)
    {
        var outcome = await ProbeAsync(ImageTestKit.Sample(format), format);

        Assert.True(outcome.Succeeded, outcome.Error?.ToString());
        var result = Assert.IsType<ProbeResultMessage>(outcome.Answer);
        Assert.Equal(format, result.Format);
        Assert.Equal(Confidence.Likely, result.Confidence); // the header was read, not every pixel
        Assert.Equal((2, 2, 1), (result.Properties.Width, result.Properties.Height, result.Properties.Frames));
    }

    [Fact]
    public async Task Probe_reports_alpha_and_the_number_of_pages()
    {
        var clear = await ProbeAsync(PngEncoder.Write(_root.Combine("a.png"), 4, 4, (_, _) => (1, 2, 3, 128)), "png");
        var opaque = await ProbeAsync(ImageTestKit.Sample("jpg"), "jpg");
        var pages = await ProbeAsync(_kit.Pages("tiff", 20, 10, (255, 0, 0), (0, 255, 0), (0, 0, 255)), "tiff");

        Assert.True(((ProbeResultMessage)clear.Answer!).Properties.HasAlpha);
        Assert.False(((ProbeResultMessage)opaque.Answer!).Properties.HasAlpha);
        var p = ((ProbeResultMessage)pages.Answer!).Properties;
        Assert.Equal((20, 10, 3), (p.Width, p.Height, p.Frames));
    }

    [Fact]
    public async Task Probe_does_not_decode_the_picture()
    {
        // The header says 128 x 128 but half of the data is gone: only a decoder that looks at the pixels notices.
        var cut = _kit.Truncated(_kit.Noise("png"), 0.5, "cut.png");

        var outcome = await ProbeAsync(cut, "png");

        Assert.True(outcome.Succeeded, outcome.Error?.ToString());
        Assert.Equal(128, ((ProbeResultMessage)outcome.Answer!).Properties.Width);
    }

    [Fact]
    public async Task Probe_of_something_that_is_not_a_picture_is_E_CORRUPT()
    {
        var path = _root.Combine("text.png");
        File.WriteAllText(path, "this is not a picture");

        var outcome = await ProbeAsync(path, "png");

        Assert.Equal(ErrorCode.Corrupt, outcome.Error);
    }

    [Theory]
    [MemberData(nameof(AllSources))]
    public async Task Preview_of_a_small_picture_is_the_picture_itself_as_BGRA(string format)
    {
        var source = ImageTestKit.Sample(format);

        var outcome = await PreviewAsync(source, 64);

        Assert.True(outcome.Succeeded, outcome.Error?.ToString());
        var header = Assert.IsType<PreviewDataMessage>(outcome.Answer);
        Assert.Equal((2, 2, 16), (header.Width, header.Height, header.Length));
        Assert.Equal(16, outcome.Pixels!.Length);
        var expected = IndependentDecoder.Decode(source, format);
        Assert.True(new DecodedImage(2, 2, outcome.Pixels).MeanDifference(expected) <= 6);
    }

    [Fact]
    public async Task Preview_of_a_large_picture_fits_the_size_asked_and_keeps_its_orientation_and_proportions()
    {
        var outcome = await PreviewAsync(_kit.Gradient(640, 480), 256);

        var header = Assert.IsType<PreviewDataMessage>(outcome.Answer);
        Assert.Equal((256, 192), (header.Width, header.Height));
        var image = new DecodedImage(header.Width, header.Height, outcome.Pixels!);
        var (_, topRightGreen, topRightRed, _) = image.At(255, 0);
        var (_, bottomLeftGreen, bottomLeftRed, _) = image.At(0, 191);
        Assert.True(topRightRed > 230 && topRightGreen < 25, $"top right R{topRightRed} G{topRightGreen}");
        Assert.True(bottomLeftRed < 25 && bottomLeftGreen > 230, $"bottom left R{bottomLeftRed} G{bottomLeftGreen}");
    }

    [Fact]
    public async Task Preview_pixels_are_not_premultiplied_and_keep_their_alpha()
    {
        var outcome = await PreviewAsync(PngEncoder.Write(_root.Combine("half.png"), 4, 4, (_, _) => (200, 100, 50, 128)), 64);

        var (b, g, r, a) = new DecodedImage(4, 4, outcome.Pixels!).At(1, 1);
        Assert.Equal((50, 100, 200, 128), (b, g, r, a));
    }

    [Fact]
    public async Task Preview_of_a_damaged_file_is_E_CORRUPT_and_the_Core_checks_the_frame()
    {
        var path = _root.Combine("bad.png");
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);

        var outcome = await PreviewAsync(path, 64);

        Assert.Equal(ErrorCode.Corrupt, outcome.Error);
        Assert.Null(outcome.Reason);
    }

    [Fact]
    public async Task A_picture_stored_on_its_side_is_probed_and_previewed_upright_like_its_Output()
    {
        var marker = PngEncoder.Write(_root.Combine("marker.png"), 48, 32, (x, y) => x < 24 && y < 16 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255)); // red top left
        var jpeg = ExifSamples.SpliceIntoJpeg(_kit.As(marker, "jpg"), _root.Combine("turned.jpg"), new ExifSpec(false, 6)); // 90 degrees clockwise

        var probe = Assert.IsType<ProbeResultMessage>((await ProbeAsync(jpeg, "jpg")).Answer);
        var preview = await PreviewAsync(jpeg, 512);
        var converted = await _kit.ConvertAsync(jpeg, "png");

        Assert.Equal((32, 48), (probe.Properties.Width, probe.Properties.Height));
        var header = Assert.IsType<PreviewDataMessage>(preview.Answer);
        Assert.Equal((32, 48), (header.Width, header.Height));
        var (_, _, red, _) = new DecodedImage(header.Width, header.Height, preview.Pixels!).At(31, 0);
        Assert.True(red > 200, $"the red corner should be top right in the Preview, R{red}");
        var output = IndependentDecoder.Decode(converted.OutputPath!, "png");
        Assert.Equal((32, 48), (output.Width, output.Height));
        Assert.True(output.At(31, 0).R > 200);
    }

    [Fact]
    public async Task Preview_shows_the_colours_a_viewer_would_show_for_a_picture_with_a_profile()
    {
        var solid = PngEncoder.Write(_root.Combine("solid.png"), 32, 32, (_, _) => (200, 120, 80, 255));
        var tagged = IccSamples.SpliceIntoJpeg(_kit.As(solid, "jpg"), _root.Combine("tagged.jpg"), IccSamples.AdobeLike());

        var preview = await PreviewAsync(tagged, 512);

        var (b, g, r, _) = new DecodedImage(32, 32, preview.Pixels!).At(16, 16);
        var (expectedR, expectedG, expectedB) = IccSamples.ToSrgb(200, 120, 80);
        Assert.True(Math.Abs(r - expectedR) <= 8 && Math.Abs(g - expectedG) <= 8 && Math.Abs(b - expectedB) <= 8, $"expected about ({expectedR}, {expectedG}, {expectedB}), was ({r}, {g}, {b})");
    }
}
