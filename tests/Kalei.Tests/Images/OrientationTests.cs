using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09b, criterion 3 and the decision of Q14: the EXIF orientation is applied to the pixels, so the Output is upright in every Format.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class OrientationTests : IDisposable
{
    private const int Width = 48;
    private const int Height = 32;

    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public OrientationTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    public static TheoryData<int, bool> EveryOrientationInBothByteOrders()
    {
        TheoryData<int, bool> data = [];
        for (var orientation = 1; orientation <= 8; orientation++)
        {
            data.Add(orientation, false);
            data.Add(orientation, true);
        }

        return data;
    }

    /// <summary>Stored as the camera wrote it: red top left, green top right, blue bottom left, yellow bottom right.</summary>
    private static readonly (double U, double V, (int R, int G, int B) Colour)[] s_quadrants =
    [
        (0.25, 0.25, (255, 0, 0)), (0.75, 0.25, (0, 255, 0)), (0.25, 0.75, (0, 0, 255)), (0.75, 0.75, (255, 255, 0)),
    ];

    private string MarkerPng() => PngEncoder.Write(_root.Combine("marker.png"), Width, Height, (x, y) =>
        (x < Width / 2, y < Height / 2) switch { (true, true) => (255, 0, 0, 255), (false, true) => (0, 255, 0, 255), (true, false) => (0, 0, 255, 255), _ => (255, 255, 0, 255) });

    /// <summary>Where a point of the stored picture ends up once the picture is shown upright (EXIF 2.32, table of Orientation values), as fractions of the width and height.</summary>
    private static (double U, double V) Upright(int orientation, double u, double v) => orientation switch
    {
        1 => (u, v),
        2 => (1 - u, v),
        3 => (1 - u, 1 - v),
        4 => (u, 1 - v),
        5 => (v, u),
        6 => (1 - v, u),
        7 => (1 - v, 1 - u),
        _ => (v, 1 - u),
    };

    private static void AssertUpright(DecodedImage image, int orientation)
    {
        var swapped = orientation >= 5;
        Assert.Equal(swapped ? (Height, Width) : (Width, Height), (image.Width, image.Height));
        foreach (var (u, v, expected) in s_quadrants)
        {
            var (du, dv) = Upright(orientation, u, v);
            var (b, g, r, _) = image.At((int)(du * image.Width), (int)(dv * image.Height));
            Assert.True(Math.Abs(r - expected.R) < 70 && Math.Abs(g - expected.G) < 70 && Math.Abs(b - expected.B) < 70,
                $"orientation {orientation}: the corner stored at ({u}, {v}) should be {expected} but is ({r}, {g}, {b})");
        }
    }

    [Theory]
    [MemberData(nameof(EveryOrientationInBothByteOrders))]
    public async Task A_JPEG_with_any_EXIF_orientation_converts_upright(int orientation, bool bigEndian)
    {
        var jpeg = ExifSamples.SpliceIntoJpeg(_kit.As(MarkerPng(), "jpg"), _root.Combine("turned.jpg"), new ExifSpec(bigEndian, orientation));

        var result = await _kit.ConvertAsync(jpeg, "png");

        Assert.True(result.Succeeded, result.Error?.ToString());
        AssertUpright(IndependentDecoder.Decode(result.OutputPath!, "png"), orientation);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    [InlineData("tiff")]
    public async Task Every_target_Format_gets_the_upright_picture_even_the_ones_that_ignore_EXIF(string to)
    {
        var jpeg = ExifSamples.SpliceIntoJpeg(_kit.As(MarkerPng(), "jpg"), _root.Combine("turned.jpg"), new ExifSpec(false, 6));

        var result = await _kit.ConvertAsync(jpeg, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        AssertUpright(IndependentDecoder.Decode(result.OutputPath!, to), 6);
    }

    [Fact]
    public async Task A_PNG_with_an_eXIf_orientation_converts_upright_and_the_JPEG_Output_carries_no_orientation_tag()
    {
        var png = ExifSamples.SpliceIntoPng(MarkerPng(), _root.Combine("turned.png"), new ExifSpec(false, 8));

        var result = await _kit.ConvertAsync(png, "jpg");

        Assert.True(result.Succeeded, result.Error?.ToString());
        AssertUpright(IndependentDecoder.Decode(result.OutputPath!, "jpg"), 8);
        Assert.True(ExifSamples.OrientationOfJpeg(File.ReadAllBytes(result.OutputPath!)) is null or 1);
    }

    [Fact]
    public async Task A_picture_with_orientation_1_or_none_is_left_as_it_is()
    {
        var upright = await _kit.ConvertAsync(_kit.As(MarkerPng(), "jpg"), "png");

        Assert.True(upright.Succeeded, upright.Error?.ToString());
        AssertUpright(IndependentDecoder.Decode(upright.OutputPath!, "png"), 1);
    }
}
