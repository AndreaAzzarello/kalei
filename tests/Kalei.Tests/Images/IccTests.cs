using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using NetVips;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09b, criterion 4: the colour profile is kept as it is, or, with "strip all metadata", the pixels are converted to sRGB and the profile dropped.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class IccTests : IDisposable
{
    private static readonly byte[] s_profile = IccSamples.AdobeLike();

    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public IccTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    /// <summary>A solid (200, 120, 80) picture tagged with the profile, as a JPEG or a PNG.</summary>
    private string Tagged(string format)
    {
        var png = PngEncoder.Write(_root.Combine("solid.png"), 32, 32, (_, _) => (200, 120, 80, 255));
        return format == "png"
            ? IccSamples.SpliceIntoPng(png, _root.Combine("tagged.png"), s_profile)
            : IccSamples.SpliceIntoJpeg(_kit.As(png, "jpg"), _root.Combine("tagged.jpg"), s_profile);
    }

    private static bool Holds(byte[] bytes, byte[] pattern) => bytes.AsSpan().IndexOf(pattern) >= 0;

    private static bool Near((byte B, byte G, byte R, byte A) pixel, (int R, int G, int B) expected, int tolerance) =>
        Math.Abs(pixel.R - expected.R) <= tolerance && Math.Abs(pixel.G - expected.G) <= tolerance && Math.Abs(pixel.B - expected.B) <= tolerance;

    [Fact]
    public void The_expected_conversion_really_differs_from_the_raw_colour()
    {
        var (r, g, b) = IccSamples.ToSrgb(200, 120, 80);

        Assert.True(Math.Abs(r - 200) > 15, $"({r}, {g}, {b}): the test colour must move for the tests to mean anything");
    }

    [Theory]
    [InlineData("jpg", "png")]
    [InlineData("jpg", "webp")]
    [InlineData("jpg", "tiff")]
    [InlineData("png", "jpg")]
    [InlineData("png", "webp")]
    [InlineData("png", "tiff")]
    public async Task The_profile_is_kept_byte_for_byte_and_the_pixel_numbers_do_not_move(string from, string to)
    {
        var source = Tagged(from);

        var result = await _kit.ConvertAsync(source, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        var bytes = File.ReadAllBytes(result.OutputPath!);
        if (to == "png")
        {
            Assert.Equal(s_profile, IccSamples.ProfileOfPng(bytes));
        }
        else
        {
            Assert.True(Holds(bytes, s_profile), "the profile is not in the Output");
        }

        Assert.True(Near(IndependentDecoder.Decode(result.OutputPath!, to).At(16, 16), (200, 120, 80), 8), "the numbers of the pixels must not be touched"); // the viewer applies the profile
    }

    [Theory]
    [InlineData("jpg", "png")]
    [InlineData("jpg", "webp")]
    [InlineData("jpg", "tiff")]
    [InlineData("png", "jpg")]
    public async Task Strip_all_converts_the_pixels_to_sRGB_and_leaves_no_profile(string from, string to)
    {
        var source = Tagged(from);

        var result = await _kit.ConvertAsync(source, to, ("stripMetadata", true));

        Assert.True(result.Succeeded, result.Error?.ToString());
        var bytes = File.ReadAllBytes(result.OutputPath!);
        Assert.False(Holds(bytes, s_profile[..64]), "the profile is still in the Output");
        Assert.True(to != "png" || IccSamples.ProfileOfPng(bytes) is null);
        Assert.DoesNotContain("iCCP", to == "png" ? ExifSamples.PngChunks(bytes) : []);
        Assert.DoesNotContain("ICCP", to == "webp" ? ExifSamples.WebpChunks(bytes) : []);
        var pixel = IndependentDecoder.Decode(result.OutputPath!, to).At(16, 16);
        Assert.True(Near(pixel, IccSamples.ToSrgb(200, 120, 80), 8), $"expected about {IccSamples.ToSrgb(200, 120, 80)}, was R{pixel.R} G{pixel.G} B{pixel.B}");
    }

    [Fact]
    public async Task Strip_all_on_a_picture_with_no_profile_changes_no_colour()
    {
        var png = PngEncoder.Write(_root.Combine("plain.png"), 32, 32, (_, _) => (200, 120, 80, 255));

        var result = await _kit.ConvertAsync(png, "webp", ("stripMetadata", true));

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.True(Near(IndependentDecoder.Decode(result.OutputPath!, "webp").At(16, 16), (200, 120, 80), 8));
    }

    [Fact]
    public async Task A_damaged_profile_does_not_stop_a_Conversion_and_does_not_leave_out_the_picture()
    {
        var damaged = IccSamples.AdobeLike();
        damaged[36] = (byte)'x'; // the "acsp" signature
        var png = PngEncoder.Write(_root.Combine("solid.png"), 32, 32, (_, _) => (200, 120, 80, 255));
        var source = IccSamples.SpliceIntoJpeg(_kit.As(png, "jpg"), _root.Combine("damaged.jpg"), damaged);

        var kept = await _kit.ConvertAsync(source, "png");
        File.Delete(kept.OutputPath ?? string.Empty);
        var stripped = await _kit.ConvertAsync(source, "png", ("stripMetadata", true));

        Assert.True(kept.Succeeded, kept.Error?.ToString());
        Assert.True(stripped.Succeeded, stripped.Error?.ToString()); // E_CORRUPT would be wrong: the picture is fine, only the profile is not
    }

    [Fact]
    public async Task A_CMYK_JPEG_converts_with_the_right_colours_to_a_Format_that_has_no_CMYK()
    {
        var cmyk = _root.Combine("cmyk.jpg");
        using (var ink = Image.Black(32, 32, bands: 4).NewFromImage([255.0, 0.0, 0.0, 0.0]).Copy(interpretation: Enums.Interpretation.Cmyk)) // full cyan ink, nothing else
        {
            ink.Jpegsave(cmyk, keep: Enums.ForeignKeep.None);
        }

        var result = await _kit.ConvertAsync(cmyk, "png");

        Assert.True(result.Succeeded, result.Error?.ToString());
        var pixel = IndependentDecoder.Decode(result.OutputPath!, "png").At(16, 16);
        Assert.True(pixel.R < 90 && pixel.G > 120 && pixel.B > 180, $"cyan expected, was R{pixel.R} G{pixel.G} B{pixel.B}");
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    public async Task A_CMYK_JPEG_with_its_profile_does_not_carry_that_profile_into_an_RGB_Output(string to)
    {
        var cmyk = _root.Combine("profiled.jpg");
        using (var rgb = Image.NewFromFile(PngEncoder.Write(_root.Combine("c.png"), 32, 32, (_, _) => (0, 174, 239, 255))))
        using (var inks = rgb.ExtractBand(0, 3).IccTransform("cmyk"))
        {
            Assert.True(inks.Contains("icc-profile-data"));
            inks.Jpegsave(cmyk, keep: Enums.ForeignKeep.Icc);
        }

        var result = await _kit.ConvertAsync(cmyk, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        var bytes = File.ReadAllBytes(result.OutputPath!);
        if (to == "png" ? IccSamples.ProfileOfPng(bytes) is { } profile : false)
        {
            Assert.Equal("RGB ", System.Text.Encoding.ASCII.GetString(profile, 16, 4)); // a CMYK profile on RGB pixels would make every viewer show wrong colours
        }

        using var back = Image.NewFromFile(result.OutputPath!);
        Assert.True(!back.Contains("icc-profile-data") || System.Text.Encoding.ASCII.GetString((byte[])back.Get("icc-profile-data"), 16, 4) == "RGB ");
        var pixel = IndependentDecoder.Decode(result.OutputPath!, to).At(16, 16);
        Assert.True(pixel.R < 90 && pixel.B > 180, $"cyan expected, was R{pixel.R} G{pixel.G} B{pixel.B}");
    }

    [Fact]
    public async Task MaxSize_does_not_darken_the_edges_of_transparency()
    {
        // 64 x 64 stripes: opaque red, then fully transparent black; halved, the blended column must still be red at half alpha, not dark red.
        var stripes = PngEncoder.Write(_root.Combine("stripes.png"), 64, 64, (x, _) => x % 2 == 0 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)0));

        var result = await _kit.ConvertAsync(_kit.As(stripes, "tiff"), "png", ("maxSize", 32));

        Assert.True(result.Succeeded, result.Error?.ToString());
        var pixel = IndependentDecoder.Decode(result.OutputPath!, "png").At(16, 16);
        Assert.True(pixel.R > 200 && pixel.A is > 90 and < 170, $"expected red at about half alpha, was R{pixel.R} A{pixel.A}");
    }
}
