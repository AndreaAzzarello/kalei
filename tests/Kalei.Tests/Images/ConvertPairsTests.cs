using System.Runtime.Versioning;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09a, criterion 2: every pair of the images Module gives a valid Output file, read back by an independent decoder.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class ConvertPairsTests : IDisposable
{
    private readonly Platform.TempFolder _root = new();
    private readonly ImageTestKit _kit;

    public ConvertPairsTests(Platform.SandboxFixture sandbox) => _kit = new ImageTestKit(sandbox, _root);

    public void Dispose() => _root.Dispose();

    public static TheoryData<string, string> Pairs()
    {
        var data = new TheoryData<string, string>();
        foreach (var from in ImageTestKit.Sources)
        {
            foreach (var to in ImageTestKit.Targets.Where(t => t != from))
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task Every_pair_of_the_set_gives_a_file_the_independent_decoder_reads_back_with_the_same_picture(string from, string to)
    {
        var source = ImageTestKit.Sample(from);

        var result = await _kit.ConvertAsync(source, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Equal("." + to, Path.GetExtension(result.OutputPath));
        var expected = IndependentDecoder.Decode(source, from);
        var actual = IndependentDecoder.Decode(result.OutputPath!, to);
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        Assert.True(expected.MeanDifference(actual) <= 6, $"mean difference {expected.MeanDifference(actual):F1}");
        Assert.Empty(_kit.Log.Events);
    }

    [Theory]
    [InlineData("jpg", 6.0)]
    [InlineData("webp", 6.0)]
    [InlineData("tiff", 0.0)]
    public async Task A_non_square_gradient_keeps_its_size_orientation_and_colours(string to, double tolerance)
    {
        var source = _kit.Gradient(64, 48);

        var result = await _kit.ConvertAsync(source, to);

        Assert.True(result.Succeeded, result.Error?.ToString());
        var output = IndependentDecoder.Decode(result.OutputPath!, to);
        Assert.Equal((64, 48), (output.Width, output.Height));
        var reference = IndependentDecoder.Decode(source, "png");
        Assert.True(reference.MeanDifference(output) <= tolerance, $"mean difference {reference.MeanDifference(output):F1}");
        var (_, green, red, _) = output.At(63, 0); // top right: full red, no green
        Assert.True(red > 200 && green < 50, $"top right was R{red} G{green}");
    }
}
