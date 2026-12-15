using System.Runtime.Versioning;
using System.Text;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>
/// Ticket 09b, criterion 3 (owner decision, 2026-12-15: a whitelist). An Output keeps the EXIF dates and the colour profile and nothing else:
/// GPS never leaves, not by EXIF, XMP, maker data or PNG text. "Strip all metadata" leaves no metadata at all. The samples are built here, not by libvips.
/// </summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class MetadataTests : IDisposable
{
    private static readonly string[] s_pngChunksAllowed = ["IHDR", "PLTE", "tRNS", "IDAT", "IEND", "eXIf", "iCCP", "sRGB", "gAMA", "cHRM", "pHYs"];

    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public MetadataTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    public static TheoryData<string, string, bool> EverySourceAndTarget()
    {
        TheoryData<string, string, bool> data = [];
        foreach (var source in new[] { "jpg-ii", "jpg-mm", "png", "webp", "tiff" })
        {
            foreach (var to in ImageTestKit.Targets.Where(t => t != (source.StartsWith("jpg", StringComparison.Ordinal) ? "jpg" : source)))
            {
                data.Add(source, to, false);
                data.Add(source, to, true);
            }
        }

        return data;
    }

    private static ExifSpec Everything(bool bigEndian = false, string? dateValue = null) =>
        new(bigEndian, Orientation: 6, Date: true, Make: true, Gps: true, DateValue: dateValue);

    private string MarkerPng() => PngEncoder.Write(_root.Combine("marker.png"), 48, 32, (x, _) => x < 24 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255));

    /// <summary>A Source with GPS, a camera make, dates, an orientation and XMP, in the way its Format carries them.</summary>
    private string Source(string kind, string? dateValue = null) => kind switch
    {
        "jpg-ii" => ExifSamples.SpliceIntoJpeg(_kit.As(MarkerPng(), "jpg"), _root.Combine("gps.jpg"), Everything(false, dateValue), xmp: true),
        "jpg-mm" => ExifSamples.SpliceIntoJpeg(_kit.As(MarkerPng(), "jpg"), _root.Combine("gps.jpg"), Everything(true, dateValue), xmp: true),
        "png" => ExifSamples.SpliceEveryPngWay(MarkerPng(), _root.Combine("gps.png"), Everything(false, dateValue)),
        "webp" => ExifSamples.WrapWebp(_kit.As(MarkerPng(), "webp"), _root.Combine("gps.webp"), Everything(false, dateValue), 48, 32),
        _ => WriteTiff(dateValue),
    };

    private string WriteTiff(string? dateValue)
    {
        var path = _root.Combine("gps.tiff");
        File.WriteAllBytes(path, ExifSamples.Build(Everything(false, dateValue) with { Tiff = (16, 8) }));
        return path;
    }

    private static bool Contains(byte[] bytes, byte[] pattern) => bytes.AsSpan().IndexOf(pattern) >= 0;

    private static bool Contains(byte[] bytes, string text) => Contains(bytes, Encoding.ASCII.GetBytes(text));

    [Fact]
    public void The_samples_really_carry_what_the_tests_look_for()
    {
        foreach (var kind in new[] { "jpg-ii", "jpg-mm", "png", "webp", "tiff" })
        {
            var bytes = File.ReadAllBytes(Source(kind));
            Assert.True(ExifSamples.GpsPatterns().Take(4).Any(p => Contains(bytes, p)) || kind == "png", $"{kind}: no GPS bytes in the sample"); // PNG holds them in eXIf, plain too
            Assert.True(Contains(bytes, ExifSamples.MakeText), kind);
        }
    }

    [Theory]
    [MemberData(nameof(EverySourceAndTarget))]
    public async Task The_GPS_never_leaves_and_nothing_but_the_dates_is_kept(string kind, string to, bool strip)
    {
        var result = strip ? await _kit.ConvertAsync(Source(kind), to, ("stripMetadata", true)) : await _kit.ConvertAsync(Source(kind), to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        var bytes = File.ReadAllBytes(result.OutputPath!);
        foreach (var pattern in ExifSamples.GpsPatterns())
        {
            Assert.False(Contains(bytes, pattern), $"{kind} to {to}: GPS in the Output");
        }

        Assert.False(Contains(bytes, ExifSamples.XmpSecret), "XMP in the Output");
        Assert.False(Contains(bytes, ExifSamples.MakeText), "camera make in the Output");
        Assert.False(Contains(bytes, "ns.adobe.com/xap"), "XMP packet in the Output");
        if (to == "png")
        {
            Assert.All(ExifSamples.PngChunks(bytes), c => Assert.Contains(c, s_pngChunksAllowed)); // no tEXt, zTXt or iTXt
        }

        // A TIFF Output cannot hold the EXIF dates (libvips writes no EXIF IFD) and a TIFF Source gives none (libvips shows no EXIF fields for it): both said in the matrix.
        Assert.Equal(!strip && to != "tiff" && kind != "tiff", Contains(bytes, ExifSamples.DateText));
        if (strip)
        {
            Assert.DoesNotContain("eXIf", to == "png" ? ExifSamples.PngChunks(bytes) : []);
            Assert.DoesNotContain("EXIF", to == "webp" ? ExifSamples.WebpChunks(bytes) : []);
            Assert.False(Contains(bytes, "Exif\0\0"), "an EXIF block after \"strip all\"");
        }
        else if (to != "tiff")
        {
            Assert.True(ExifSamples.OrientationOf(result.OutputPath!) is null or 1, "the orientation tag would turn the picture a second time");
        }
    }

    [Theory]
    [InlineData("44,7.40736N 11,22.64609E (not a date at all)")]
    [InlineData("2024:05:17 10:20:30 44,7.40736N 11,22.64609E")]
    public async Task A_date_tag_cannot_carry_anything_but_a_date_out(string hostile)
    {
        var result = await _kit.ConvertAsync(Source("jpg-ii", hostile), "png");

        Assert.True(result.Succeeded, result.Error?.ToString());
        var bytes = File.ReadAllBytes(result.OutputPath!);
        Assert.All(ExifSamples.GpsPatterns(), p => Assert.False(Contains(bytes, p)));
        Assert.False(Contains(bytes, "not a date"));
        Assert.Equal(hostile.StartsWith("2024", StringComparison.Ordinal), Contains(bytes, ExifSamples.DateText)); // the valid first 19 characters, or nothing
    }

    [Fact]
    public async Task A_picture_with_no_metadata_at_all_converts_and_gets_none()
    {
        var result = await _kit.ConvertAsync(ImageTestKit.Sample("jpg"), "png");

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.DoesNotContain("eXIf", ExifSamples.PngChunks(File.ReadAllBytes(result.OutputPath!)));
    }
}
