using System.Runtime.Versioning;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using NetVips;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>
/// S3 and ticket 09a, criterion 3: "untrusted loaders are blocked". The Core's header detection would never hand these files to a
/// Worker, so the Worker is asked directly (a handle and a claimed Format), the way a compromised Core or a detection bug could.
/// </summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class LoaderWhitelistTests(SandboxFixture sandbox) : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private async Task<RequestOutcome> AskAsync(string path, string from, string to = "webp")
    {
        using var source = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var output = File.OpenHandle(_root.Combine("raw.out"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        var session = new WorkerSession(sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules),
            new BuiltinWorkerTests.NoLog(), WatchdogTimes.Default);
        return await session.RunAsync(
            new ConvertMessage
            {
                From = from,
                To = to,
                Source = (int)source.DangerousGetHandle(),
                Output = (int)output.DangerousGetHandle(),
                Options = [],
                Limits = new ConvertLimits { Pixels = 250_000_000, Depth = 64, YamlAliases = 100, ExpansionRatio = 100, UncompressedBytes = 1_073_741_824 },
            },
            new RequestOptions { Timeout = TimeSpan.FromSeconds(30), Handles = [source, output] },
            null,
            TestContext.Current.CancellationToken);
    }

    private string Write(string name, string text) => Write(name, System.Text.Encoding.ASCII.GetBytes(text));

    private string Write(string name, byte[] bytes)
    {
        var path = _root.Combine(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public static TheoryData<string> OtherFormats() => ["svg", "ppm", "hdr", "matrix", "vips", "fits", "analyze"];

    [Theory]
    [MemberData(nameof(OtherFormats))]
    public async Task A_valid_file_of_a_loader_that_is_not_on_the_list_is_refused(string kind)
    {
        var path = kind switch
        {
            "svg" => Write("a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg>"),
            "ppm" => Write("a.ppm", [.. "P6\n2 2\n255\n"u8.ToArray(), .. new byte[12]]),
            "hdr" => Write("a.hdr", [.. "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 2 +X 2\n"u8.ToArray(), .. new byte[16]]),
            "matrix" => Write("a.mat", "2 2\n1 2\n3 4\n"),
            "vips" => MakeNative("a.v"),
            "fits" => Write("a.fits", "SIMPLE  =                    T / conforms to FITS standard".PadRight(2880)),
            _ => Write("a.hdr2", "<svg"), // not even a picture
        };

        var outcome = await AskAsync(path, "png");

        Assert.False(outcome.Succeeded, "a loader outside the list read the file");

        // E_CORRUPT means libvips found no loader at all. E_FORMAT would mean a loader outside the list ran and only the check after
        // loading (is this the Format the Core detected?) stopped it: for an SVG that is a parser of untrusted XML that already ran.
        Assert.Equal(ErrorCode.Corrupt, outcome.Error);
        Assert.Null(outcome.Reason); // the Worker answered honestly: it did not crash
        Assert.Equal(0, new FileInfo(_root.Combine("raw.out")).Length);
    }

    private string MakeNative(string name)
    {
        var path = _root.Combine(name);
        using var image = Image.NewFromFile(ImageTestKit.Sample("png"));
        image.Vipssave(path);
        return path;
    }

    [Fact]
    public async Task A_PNG_claimed_as_JPG_is_E_FORMAT()
    {
        var outcome = await AskAsync(ImageTestKit.Sample("png"), "jpg", "webp");

        Assert.Equal(ErrorCode.Format, outcome.Error);
        Assert.Equal(0, new FileInfo(_root.Combine("raw.out")).Length);
    }

    [Fact]
    public async Task The_same_Worker_still_reads_a_file_of_the_list()
    {
        var outcome = await AskAsync(ImageTestKit.Sample("png"), "png", "webp");

        Assert.True(outcome.Succeeded, outcome.Error?.ToString());
    }
}
