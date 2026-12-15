using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using NetVips;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09a, criteria 2 to 4 and the S2 limits: bad files, limits and Format details, through the Core API in the real sandbox.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class ConvertFailureTests : IDisposable
{
    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public ConvertFailureTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    public static TheoryData<string> AllSources() => [.. ImageTestKit.Sources];

    [Theory]
    [MemberData(nameof(AllSources))]
    public async Task A_file_cut_in_the_middle_is_E_CORRUPT_and_leaves_no_partial_Output(string format)
    {
        var source = _kit.Truncated(_kit.Noise(format == "gif" ? "gif" : format), 0.5, "cut." + format);
        var target = format == "png" ? "webp" : "png";

        var result = await _kit.ConvertAsync(source, target);

        Assert.Equal(ErrorCode.Corrupt, result.Error);
        Assert.Null(result.OutputPath);
        _kit.AssertNothingLeftBehind();
    }

    [Fact]
    public async Task A_PNG_with_damaged_data_is_E_CORRUPT()
    {
        var source = _kit.Copy(_kit.Noise("png"), "damaged.png");
        var bytes = File.ReadAllBytes(source);
        for (var i = 2000; i < 2100; i++)
        {
            bytes[i] ^= 0xFF;
        }

        File.WriteAllBytes(source, bytes);

        var result = await _kit.ConvertAsync(source, "jpg");

        Assert.Equal(ErrorCode.Corrupt, result.Error);
        _kit.AssertNothingLeftBehind();
    }

    [Theory]
    [MemberData(nameof(AllSources))]
    public async Task A_sample_with_only_the_start_of_a_signature_is_not_recognised(string format)
    {
        var result = await _kit.ConvertAsync(ImageTestKit.Sample(format, "truncated"), "png");

        Assert.Equal(ErrorCode.Format, result.Error);
        _kit.AssertNothingLeftBehind();
    }

    [Theory]
    [InlineData("gif", "gif-named-png.png")]
    [InlineData("jpg", "jpg-named-png.png")]
    [InlineData("png", "png-named-jpg.jpg")]
    [InlineData("tiff", "tiff-named-png.png")]
    [InlineData("webp", "webp-named-jpg.jpg")]
    public async Task A_wrong_extension_converts_by_content_with_the_MISMATCH_notice(string format, string sample)
    {
        var source = Directory.GetFiles(Path.Combine(ImageTestKit.RepositoryRoot(), "tests", "samples", format), sample).Single();
        var target = format == "tiff" ? "webp" : "tiff";

        var result = await _kit.ConvertAsync(source, target);

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Contains(ConversionNotice.Mismatch, result.Notices);
        Assert.Equal((2, 2), (IndependentDecoder.Decode(result.OutputPath!, target).Width, IndependentDecoder.Decode(result.OutputPath!, target).Height));
    }

    [Fact]
    public async Task Pixels_above_the_limit_are_E_PIXELS_from_the_header_and_the_limit_itself_passes()
    {
        var limits = new ConversionLimits { MaxPixels = 1_000_000 };

        var over = await _kit.ConvertAsync(_kit.Gradient(1001, 1000, "over.png"), "jpg", limits);
        var exactly = await _kit.ConvertAsync(_kit.Gradient(1000, 1000, "exact.png"), "jpg", limits);

        Assert.Equal(ErrorCode.Pixels, over.Error);
        Assert.True(exactly.Succeeded, exactly.Error?.ToString());
        Assert.Single(Directory.GetFiles(_kit.OutputFolder)); // only the one that passed
    }

    [Theory]
    [InlineData("webp", 16_383, true)]
    [InlineData("webp", 16_384, false)]
    [InlineData("jpg", 65_500, true)] // the libjpeg limit (the format itself allows 65,535)
    [InlineData("jpg", 65_501, false)]
    public async Task A_picture_too_wide_for_its_target_Format_is_E_PIXELS_and_one_that_fits_converts(string to, int width, bool fits)
    {
        var result = await _kit.ConvertAsync(_kit.Gradient(width, 1, $"wide{width}.png"), to);

        if (fits)
        {
            Assert.True(result.Succeeded, result.Error?.ToString());
            Assert.Equal(width, IndependentDecoder.Decode(result.OutputPath!, to).Width);
        }
        else
        {
            Assert.Equal(ErrorCode.Pixels, result.Error);
            _kit.AssertNothingLeftBehind();
        }
    }

    [Theory]
    [InlineData("tiff")]
    [InlineData("gif")]
    public async Task Only_the_first_page_is_converted_the_limit_is_checked_on_it_and_the_notice_is_given(string format)
    {
        var source = _kit.Pages(format, 100, 100, (255, 0, 0), (0, 0, 255));

        // 10,000 pixels a page, 20,000 in the file: a limit of 15,000 only passes if the page is what is measured
        var result = await _kit.ConvertAsync(source, "png", new ConversionLimits { MaxPixels = 15_000 });

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Contains(ConversionNotice.FirstFrameOnly, result.Notices);
        var output = IndependentDecoder.Decode(result.OutputPath!, "png");
        Assert.Equal((100, 100), (output.Width, output.Height));
        var (b, _, r, _) = output.At(50, 50);
        Assert.True(r > 200 && b < 50, $"first page should be red, was R{r} B{b}");
    }

    [Fact]
    public async Task A_single_page_file_has_no_notice()
    {
        var result = await _kit.ConvertAsync(ImageTestKit.Sample("tiff"), "png");

        Assert.DoesNotContain(ConversionNotice.FirstFrameOnly, result.Notices);
    }

    [Fact]
    public async Task Transparency_going_to_JPG_lands_on_white()
    {
        var source = PngEncoder.Write(_root.Combine("clear.png"), 8, 8, (_, _) => (255, 0, 0, 0)); // fully transparent

        var result = await _kit.ConvertAsync(source, "jpg");

        Assert.True(result.Succeeded, result.Error?.ToString());
        var (b, g, r, _) = IndependentDecoder.Decode(result.OutputPath!, "jpg").At(4, 4);
        Assert.True(b > 240 && g > 240 && r > 240, $"expected white, was R{r} G{g} B{b}");
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    [InlineData("tiff")]
    public async Task No_metadata_leaves_the_Worker_not_even_GPS_until_ticket_09b_decides_what_to_keep(string to)
    {
        var source = _kit.Copy(WithGpsExif(ImageTestKit.Sample("jpg")), "gps.jpg");
        using (var original = Image.NewFromFile(source))
        {
            Assert.Contains(original.GetFields(), f => f.Contains("GPS", StringComparison.Ordinal)); // the test file really has GPS
        }

        var result = await _kit.ConvertAsync(source, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        using var output = Image.NewFromFile(result.OutputPath!);
        Assert.DoesNotContain(output.GetFields(), f => f.StartsWith("exif", StringComparison.Ordinal) || f.StartsWith("xmp", StringComparison.Ordinal)
            || f.StartsWith("iptc", StringComparison.Ordinal) || f.Contains("GPS", StringComparison.Ordinal));
    }

    /// <summary>The JPEG with an Exif segment holding a GPS IFD (latitude reference "N"), put right after the start-of-image marker.</summary>
    private string WithGpsExif(string jpeg)
    {
        byte[] exif =
        [
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0, // TIFF header, IFD0 at 8
            1, 0, 0x25, 0x88, 4, 0, 1, 0, 0, 0, 26, 0, 0, 0, 0, 0, 0, 0, // IFD0: GPSInfo pointer to 26, no next IFD
            1, 0, 1, 0, 2, 0, 2, 0, 0, 0, (byte)'N', 0, 0, 0, 0, 0, 0, 0, // GPS IFD: GPSLatitudeRef = "N"
        ];
        var bytes = File.ReadAllBytes(jpeg);
        var length = exif.Length + 2;
        byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif];
        var path = _root.Combine("gps-source.jpg");
        File.WriteAllBytes(path, [.. bytes.AsSpan(0, 2), .. segment, .. bytes.AsSpan(2)]);
        return path;
    }
}
