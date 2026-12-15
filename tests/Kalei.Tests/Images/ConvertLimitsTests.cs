using System.Diagnostics;
using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09a, criteria 3 and 5 and the memory ceiling postponed by ticket 07b: the Worker's limits hold with libvips' own (native) allocations.</summary>
[SupportedOSPlatform("windows")]
[Collection(Platform.SandboxTests.Name)]
public sealed class ConvertLimitsTests : IDisposable
{
    private readonly Platform.TempFolder _root = new();
    private readonly Platform.SandboxFixture _sandbox;
    private readonly ImageTestKit _kit;

    public ConvertLimitsTests(Platform.SandboxFixture sandbox)
    {
        _sandbox = sandbox;
        _kit = new ImageTestKit(sandbox, _root);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task A_picture_that_does_not_fit_in_the_memory_of_the_Worker_ends_with_E_MEM_never_a_crash_and_the_next_Conversion_works()
    {
        // 64 MP: WebP holds the whole picture while it encodes (about 256 MB of pixels), the Worker may have 200 MB in all.
        var big = PngEncoder.Write(_root.Combine("big.png"), 8000, 8000, (_, _) => (10, 20, 30, 255));
        var small = new ConversionLimits { WorkerMemoryBytes = 200L * 1024 * 1024 };

        var result = await _kit.ConvertAsync(big, "webp", small);

        Assert.Equal(ErrorCode.Mem, result.Error); // 64 MP is under the pixel limit: the memory is what ran out
        Assert.Null(result.Reason); // not a protocol event
        _kit.AssertNothingLeftBehind();
        Assert.True((await _kit.ConvertAsync(ImageTestKit.Sample("png"), "webp")).Succeeded); // the App is alive and the sandbox usable
    }

    /// <summary>The largest square that fits the 250 MP default (249,987,721 pixels): the pair that is hardest for each target Format.</summary>
    private const int Side250Mp = 15_811;

    [Theory]
    [InlineData("png", "webp")] // the pair that needs the most memory: WebP holds the whole picture
    [InlineData("png", "jpg")]
    [InlineData("png", "tiff")]
    [InlineData("tiff", "png")]
    public async Task A_picture_at_the_pixel_limit_converts_within_the_memory_and_time_of_the_Limits_table(string from, string to)
    {
        var source = await MakeLimitPictureAsync(from);
        var clock = Stopwatch.StartNew();

        var result = await _kit.ConvertAsync(source, to);

        var seconds = clock.Elapsed.TotalSeconds;
        Assert.True(result.Succeeded, $"{result.Error} {result.Reason} after {seconds:F1} s");
        Assert.True(clock.Elapsed < new ConversionLimits().TimeoutFor(new FileInfo(source).Length));
        Record($"250 MP (15811 x 15811) {from} to {to}: {seconds:F1} s with {new ConversionLimits().WorkerMemoryBytes / (1024 * 1024)} MB; "
            + $"source {new FileInfo(source).Length / 1024} KB, output {new FileInfo(result.OutputPath!).Length / 1024} KB");
    }

    [Fact]
    public async Task Probe_and_Preview_of_a_picture_at_the_pixel_limit_answer_well_within_their_timeouts()
    {
        var source = await MakeLimitPictureAsync("png");
        using var handle = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var session = new WorkerSession(_sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), Core.Modules.ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules),
            _kit.Log, WatchdogTimes.Default);
        var options = new RequestOptions { Timeout = TimeSpan.FromSeconds(60), Handles = [handle] };
        var token = (int)handle.DangerousGetHandle();

        var clock = Stopwatch.StartNew();
        var probe = await session.RunAsync(new ProbeMessage { Source = token, Candidate = "png" }, options, null, TestContext.Current.CancellationToken);
        var probeSeconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        var preview = await session.RunAsync(new PreviewMessage { Source = token, MaxSize = 512 }, options, null, TestContext.Current.CancellationToken);
        var previewSeconds = clock.Elapsed.TotalSeconds;

        Assert.True(probe.Succeeded, probe.Error?.ToString());
        Assert.True(preview.Succeeded, preview.Error?.ToString());
        Assert.True(probeSeconds < IpcLimits.ProbeTimeout.TotalSeconds, $"Probe took {probeSeconds:F1} s");
        Assert.True(previewSeconds < IpcLimits.PreviewTimeout.TotalSeconds, $"Preview took {previewSeconds:F1} s");
        Record($"250 MP PNG: Probe {probeSeconds:F1} s (timeout {IpcLimits.ProbeTimeout.TotalSeconds:F0} s), Preview 512 px {previewSeconds:F1} s (timeout {IpcLimits.PreviewTimeout.TotalSeconds:F0} s)");
    }

    [Fact]
    public async Task A_truncated_picture_at_the_pixel_limit_is_corrupt_not_a_lack_of_memory()
    {
        // a conversion that needs 1 to 1.5 GB of the 2 GB cap crosses the 70% line the sandbox uses to say "the cap ended it": a corrupt file must not read as E_MEM
        var source = _kit.Truncated(await MakeLimitPictureAsync("png"), 0.95, "limit-cut.png");

        var result = await _kit.ConvertAsync(source, "webp");

        Record($"250 MP PNG cut at 95% to webp: {result.Error}");
        Assert.Equal(ErrorCode.Corrupt, result.Error);
    }

    /// <summary>S7: the Worker creates no file, not even a spill of libvips, while it converts, probes or previews the largest picture it accepts.</summary>
    [Fact]
    public async Task The_Worker_creates_no_file_during_Convert_Probe_and_Preview()
    {
        var source = await MakeLimitPictureAsync("png");
        var container = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", _sandbox.Setup.ProfileName);
        string[] Snapshot() => [.. new[] { container, _root.Path }.Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
            .Where(f => !f.StartsWith(_root.Combine("data") + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal)).Order(StringComparer.Ordinal)]; // the journal of the Core is the Core's, and is checked by AssertNothingLeftBehind
        var before = Snapshot();

        var convert = await _kit.ConvertAsync(source, "webp");
        Assert.True(convert.Succeeded, convert.Error?.ToString());
        var afterConvert = Snapshot();
        Assert.Equal(before.Append(convert.OutputPath!).Order(StringComparer.Ordinal), afterConvert); // the Output file and nothing else (the journal entry is gone after Commit)

        using var handle = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var session = new WorkerSession(_sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), Core.Modules.ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules),
            _kit.Log, WatchdogTimes.Default);
        var options = new RequestOptions { Timeout = TimeSpan.FromSeconds(60), Handles = [handle] };
        var token = (int)handle.DangerousGetHandle();
        Assert.True((await session.RunAsync(new ProbeMessage { Source = token, Candidate = "png" }, options, null, TestContext.Current.CancellationToken)).Succeeded);
        Assert.True((await session.RunAsync(new PreviewMessage { Source = token, MaxSize = 512 }, options, null, TestContext.Current.CancellationToken)).Succeeded);

        Assert.Equal(afterConvert, Snapshot());
    }

    /// <summary>A JPEG at the pixel limit that says "turn me 90 degrees": turning needs the whole picture in memory.</summary>
    private async Task<string> MakeRotatedLimitJpegAsync(int side = Side250Mp)
    {
        var png = PngEncoder.Write(_root.Combine("limit.png"), side, side);
        var made = await _kit.ConvertAsync(png, "jpg", new ConversionLimits { MaxPixels = 300_000_000 }); // made with room to spare, tried with the real limit
        Assert.True(made.Succeeded, made.Error?.ToString());
        File.Delete(png);
        var rotated = ExifSamples.SpliceIntoJpeg(made.OutputPath!, _root.Combine("rotated.jpg"), new ExifSpec(false, 6));
        File.Delete(made.OutputPath!);
        return rotated;
    }

    /// <summary>Ticket 09b: a turn holds the picture in memory. At the pixel limit it either fits or ends with E_MEM; it never crashes, never says E_CORRUPT, never writes a temporary file (S7).</summary>
    [Theory]
    [InlineData("webp", 2048)] // the Limits table: 2 GB
    [InlineData("png", 2048)]
    [InlineData("webp", 400)] // far too little for 250 MP: E_MEM, always
    public async Task A_rotated_picture_at_the_pixel_limit_converts_or_ends_with_E_MEM_never_a_crash_or_E_CORRUPT(string to, int megabytes)
    {
        var source = await MakeRotatedLimitJpegAsync();
        var container = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", _sandbox.Setup.ProfileName);
        string[] Snapshot() => [.. new[] { container }.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)).Order(StringComparer.Ordinal)];
        var before = Snapshot();
        var clock = Stopwatch.StartNew();

        var result = await _kit.ConvertAsync(source, to, new ConversionLimits { WorkerMemoryBytes = megabytes * 1024L * 1024 });

        Record($"250 MP jpeg turned 90 degrees to {to} with {megabytes} MB: {(result.Succeeded ? "done" : result.Error)} in {clock.Elapsed.TotalSeconds:F1} s");
        Assert.True(result.Succeeded || result.Error == ErrorCode.Mem, $"{result.Error} {result.Reason}");
        Assert.Null(result.Reason); // not a protocol event: the Worker answered, or the sandbox said why it ended
        if (megabytes == 400)
        {
            Assert.Equal(ErrorCode.Mem, result.Error);
        }

        Assert.Equal(before, Snapshot()); // the Worker spilled nothing
        if (!result.Succeeded)
        {
            _kit.AssertNothingLeftBehind();
        }

        Assert.True((await _kit.ConvertAsync(ImageTestKit.Sample("png"), "webp")).Succeeded); // the sandbox is usable after
    }

    [Fact]
    public async Task A_rotated_picture_over_the_pixel_limit_is_E_PIXELS_before_anything_is_held_in_memory()
    {
        var source = await MakeRotatedLimitJpegAsync(side: 15_900); // 252.8 MP, over the 250 MP default

        var result = await _kit.ConvertAsync(source, "png");

        Assert.Equal(ErrorCode.Pixels, result.Error);
        _kit.AssertNothingLeftBehind();
    }

    /// <summary>A solid picture of 249,987,721 pixels (the largest square under the 250 MP default) in the given Format, a few MB on disk.</summary>
    private async Task<string> MakeLimitPictureAsync(string format)
    {
        var png = PngEncoder.Write(_root.Combine("limit.png"), Side250Mp, Side250Mp);
        if (format == "png")
        {
            return png;
        }

        var made = await _kit.ConvertAsync(png, format);
        Assert.True(made.Succeeded, made.Error?.ToString());
        var path = _root.Combine("limit." + format);
        File.Move(made.OutputPath!, path);
        return path;
    }

    private static void Record(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "limits-250mp.txt"), line + Environment.NewLine);
    }
}
