using System.Runtime.Versioning;
using System.Security.Cryptography;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Platform;
using Kalei.Tests.Broker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>
/// Ticket 10b: the Conversion the window starts, end to end through <see cref="ConversionRunner"/> with the real Windows sandbox and a scripted
/// Worker. Cancel is raised from the first Progress frame (an event), never after a fixed time; every test has one generous watchdog (#76).
/// </summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class ConversionRunnerTests(SandboxFixture sandbox) : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(90);

    private readonly TempFolder _root = new();

    private static string FakeWorkerExe => Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe");

    private string OutputFolder => _root.Path;

    private string JournalFolder => _root.Combine("data", "journal");

    public void Dispose() => _root.Dispose();

    /// <summary>Remembers each Worker the runner started, to prove none is left alive.</summary>
    private sealed class RecordingLauncher(ISandboxLauncher inner) : ISandboxLauncher
    {
        public List<IWorkerProcess> Started { get; } = [];

        public IWorkerProcess Start(WorkerStart start)
        {
            var process = inner.Start(start);
            Started.Add(process);
            return process;
        }
    }

    /// <summary>Synchronous, unlike <see cref="Progress{T}"/>: the test sees the frames in order.</summary>
    private sealed class Collector(Action<ProgressMessage>? onFrame = null) : IProgress<ProgressMessage>
    {
        public List<ProgressMessage> Frames { get; } = [];

        public void Report(ProgressMessage value)
        {
            lock (Frames)
            {
                Frames.Add(value);
            }

            onFrame?.Invoke(value);
        }
    }

    private async Task<(ConversionResult Result, RecordingLauncher Launcher, string Source)> ConvertAsync(string kind, Collector? progress = null, CancellationTokenSource? cancel = null, string? existing = null)
    {
        Directory.CreateDirectory(JournalFolder);
        var source = PngFile.Make(_root.Path);
        if (existing is not null)
        {
            File.WriteAllText(Path.Combine(OutputFolder, existing), "already here");
        }

        var launcher = new RecordingLauncher(sandbox.Launcher(FakeWorkerExe, $"write:{kind}"));
        var runner = new ConversionRunner(launcher, FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), new ConversionLimits());
        var result = await runner.ConvertAsync(source, OutputFolder, "webp", progress, (cancel ?? new CancellationTokenSource()).Token).WaitAsync(Watchdog);
        return (result, launcher, source);
    }

    private void AssertNothingLeftBehind(params string[] expectedFiles)
    {
        Assert.Equal(expectedFiles.Order(), Directory.GetFiles(OutputFolder).Select(Path.GetFileName).Order());
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    private static async Task AssertWorkersGone(RecordingLauncher launcher)
    {
        Assert.NotEmpty(launcher.Started);
        foreach (var process in launcher.Started)
        {
            await process.WaitForExitAsync().WaitAsync(Watchdog);
        }
    }

    [Fact]
    public async Task A_successful_Conversion_gives_the_named_Output_and_leaves_the_Source_untouched()
    {
        Directory.CreateDirectory(_root.Combine("ref"));
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(PngFile.Make(_root.Combine("ref"))))); // the same bytes the test source gets

        var (result, launcher, source) = await ConvertAsync("result");

        Assert.True(result.Succeeded);
        Assert.Equal(Path.Combine(OutputFolder, "photo.webp"), result.OutputPath);
        Assert.Equal(10_000, new FileInfo(result.OutputPath!).Length);
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
        AssertNothingLeftBehind("photo.png", "photo.webp");
        await AssertWorkersGone(launcher);
    }

    [Fact]
    public async Task The_progress_frames_of_the_Worker_reach_the_caller_in_order()
    {
        var progress = new Collector();

        var (result, _, _) = await ConvertAsync("progress", progress);

        Assert.True(result.Succeeded);
        Assert.Equal([0.25, 0.5, 0.75], progress.Frames.Where(f => f.Fraction is not null).Select(f => f.Fraction!.Value).ToArray());
    }

    [Fact]
    public async Task An_output_name_that_exists_gets_a_number_and_the_existing_file_is_kept()
    {
        var (result, _, _) = await ConvertAsync("result", existing: "photo.webp");

        Assert.Equal(Path.Combine(OutputFolder, "photo (1).webp"), result.OutputPath);
        Assert.Equal("already here", File.ReadAllText(Path.Combine(OutputFolder, "photo.webp")));
        AssertNothingLeftBehind("photo (1).webp", "photo.png", "photo.webp");
    }

    [Fact]
    public async Task A_Worker_that_says_E_IO_for_a_full_disk_leaves_no_partial_Output()
    {
        var (result, launcher, _) = await ConvertAsync("ioerror");

        Assert.Equal(ErrorCode.Io, result.Error);
        Assert.Null(result.OutputPath);
        AssertNothingLeftBehind("photo.png");
        await AssertWorkersGone(launcher);
    }

    [Fact]
    public async Task A_Worker_that_crashes_is_E_CRASH_with_no_partial_Output()
    {
        var (result, launcher, _) = await ConvertAsync("crash");

        Assert.Equal(ErrorCode.Crash, result.Error);
        AssertNothingLeftBehind("photo.png");
        await AssertWorkersGone(launcher);
    }

    [Fact]
    public async Task Cancel_that_the_Worker_obeys_ends_as_cancelled_with_nothing_left()
    {
        using var cancel = new CancellationTokenSource();
        var progress = new Collector(_ => cancel.Cancel());

        var (result, launcher, _) = await ConvertAsync("cancellable", progress, cancel);

        Assert.Equal(ErrorCode.Cancelled, result.Error);
        Assert.Null(result.OutputPath);
        AssertNothingLeftBehind("photo.png");
        await AssertWorkersGone(launcher);
    }

    [Fact]
    public async Task Cancel_that_the_Worker_ignores_is_killed_after_the_grace_and_still_ends_as_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        var progress = new Collector(_ => cancel.Cancel());

        var (result, launcher, _) = await ConvertAsync("hang", progress, cancel);

        Assert.Equal(ErrorCode.Cancelled, result.Error);
        AssertNothingLeftBehind("photo.png");
        await AssertWorkersGone(launcher);
    }
}
