using System.Runtime.Versioning;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Platform;
using Kalei.Tests.Broker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 14a end to end: scan, run and <see cref="ConversionRunner"/> with the real Windows sandbox and scripted Workers, several at once.</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class BatchSandboxTests(SandboxFixture sandbox) : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(120);

    private readonly TempFolder _root = new();

    private static string FakeWorkerExe => Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe");

    private string JournalFolder => _root.Combine("data", "journal");

    private string Chosen => _root.Combine("out");

    public void Dispose() => _root.Dispose();

    /// <summary>Starts the behaviour <paramref name="kind"/> gives for the n-th Worker (from 1) and remembers every process.</summary>
    private sealed class ScriptedLauncher(SandboxFixture sandbox, Func<int, string> kind) : ISandboxLauncher
    {
        private int _starts;

        public List<IWorkerProcess> Started { get; } = [];

        public IWorkerProcess Start(WorkerStart start)
        {
            var process = sandbox.Launcher(FakeWorkerExe, "write:" + kind(Interlocked.Increment(ref _starts))).Start(start);
            lock (Started)
            {
                Started.Add(process);
            }

            return process;
        }
    }

    /// <summary>Cancel all from an event: both Workers that succeed have finished, everything else hangs.</summary>
    private sealed class CancelAfterTwoDone(CancellationTokenSource cancel) : IProgress<BatchUpdate>
    {
        private int _done;

        public void Report(BatchUpdate value)
        {
            if (value.Outcome.Status == BatchStatus.Done && Interlocked.Increment(ref _done) == 2)
            {
                cancel.Cancel();
            }
        }
    }

    private BatchRunner Runner(ISandboxLauncher launcher)
    {
        Directory.CreateDirectory(JournalFolder);
        var converter = new ConversionRunner(launcher, FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), new ConversionLimits());
        return new BatchRunner(converter, 2);
    }

    private static IReadOnlyList<BatchItem> Scan(params string[] paths) =>
        BatchScanner.Scan(paths, FakeWorker.FakeCatalog.Create(), new ConversionLimits(), TestContext.Current.CancellationToken).Items;

    // Four PNGs in a folder "photos", one of them a level down.
    private string Photos(string parent)
    {
        var photos = _root.Combine(parent, "photos");
        Directory.CreateDirectory(Path.Combine(photos, "sub"));
        foreach (var name in new[] { "a.png", "b.png", "c.png", Path.Combine("sub", "d.png") })
        {
            PngFile.Make(photos, name, 100_000);
        }

        return photos;
    }

    private static string[] Files(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal)];

    private async Task AssertNothingLeftBehind(ScriptedLauncher launcher)
    {
        Assert.Empty(Directory.GetFiles(JournalFolder));
        Assert.Empty(Directory.GetFiles(_root.Path, "*.tmp", SearchOption.AllDirectories));
        foreach (var process in launcher.Started)
        {
            await process.WaitForExitAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Apply_to_all_covers_the_parallel_Conversions_of_one_Batch_and_two_folders_of_one_name_share_the_tree()
    {
        var items = Scan(Photos("one"), Photos("two"));
        Directory.CreateDirectory(Path.Combine(Chosen, "photos"));
        File.WriteAllText(Path.Combine(Chosen, "photos", "a.webp"), "already here");
        var asked = 0;
        var launcher = new ScriptedLauncher(sandbox, _ => "result");

        var outcomes = await Runner(launcher).RunAsync(items, "webp", Chosen, (_, _) =>
        {
            Interlocked.Increment(ref asked);
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, ApplyToAll: true));
        }, null, TestContext.Current.CancellationToken).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.All(outcomes, o => Assert.Equal(BatchStatus.Done, o.Status));
        Assert.Equal(1, asked);
        Assert.Equal("already here", File.ReadAllText(Path.Combine(Chosen, "photos", "a.webp")));
        Assert.Equal(9, Files(Chosen).Length); // eight Outputs and the file that was there: nothing replaced
        Assert.Equal(2, Files(Chosen).Count(f => f.StartsWith(Path.Combine("photos", "sub"), StringComparison.Ordinal)));
        await AssertNothingLeftBehind(launcher);
    }

    [Fact]
    public async Task One_failing_Worker_leaves_the_other_files_converted()
    {
        var items = Scan(Photos("one"));
        var launcher = new ScriptedLauncher(sandbox, n => n == 2 ? "crash" : "result");

        var outcomes = await Runner(launcher).RunAsync(items, "webp", null, null, null, TestContext.Current.CancellationToken).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(3, outcomes.Count(o => o.Status == BatchStatus.Done));
        Assert.Equal(ErrorCode.Crash, Assert.Single(outcomes, o => o.Status == BatchStatus.Failed).Error);
        await AssertNothingLeftBehind(launcher);
    }

    [Fact]
    public async Task Cancel_halfway_leaves_no_temporary_file_journal_entry_or_Worker_and_Retry_finishes()
    {
        var items = Scan(Photos("one"), Photos("two"));
        using var cancel = new CancellationTokenSource();
        var launcher = new ScriptedLauncher(sandbox, n => n <= 2 ? "result" : "hang");
        var cancelAfterTwo = new CancelAfterTwoDone(cancel);

        var first = await Runner(launcher).RunAsync(items, "webp", null, null, cancelAfterTwo, cancel.Token).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(2, first.Count(o => o.Status == BatchStatus.Done));
        Assert.Equal(6, first.Count(o => o.Status == BatchStatus.Cancelled));
        Assert.Equal(2, Directory.GetFiles(_root.Path, "*.webp", SearchOption.AllDirectories).Length);
        await AssertNothingLeftBehind(launcher);

        var again = new ScriptedLauncher(sandbox, _ => "result");
        var second = await Runner(again).RunAsync(items, "webp", null, null, null, TestContext.Current.CancellationToken, first).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.All(second, o => Assert.Equal(BatchStatus.Done, o.Status));
        Assert.Equal(6, again.Started.Count);
        Assert.Equal(8, Directory.GetFiles(_root.Path, "*.webp", SearchOption.AllDirectories).Length);
    }

    /// <summary>Ticket 14b: the window closes while Workers hang. <c>StopAsync</c> returns only when nothing is left behind.</summary>
    [Fact]
    public async Task Closing_the_window_during_a_Batch_leaves_no_temporary_file_journal_entry_or_Worker()
    {
        Directory.CreateDirectory(JournalFolder);
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launcher = new ScriptedLauncher(sandbox, n =>
        {
            if (n == 2)
            {
                running.TrySetResult();
            }

            return "hang";
        });
        var converter = new ConversionRunner(launcher, FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), new ConversionLimits());
        var model = new Kalei.App.MainViewModel(null!, Task.FromResult(new Kalei.App.StartupResult(FakeWorker.FakeCatalog.Create(), true, 0)), new Kalei.App.Localizer("en"), converter);
        await model.LoadBatchAsync([Photos("one")]);
        var run = model.ConvertAsync();
        await running.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        await model.StopAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.False(model.IsWorking);
        await AssertNothingLeftBehind(launcher);
        Assert.Empty(Directory.GetFiles(_root.Path, "*.webp", SearchOption.AllDirectories));
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
    }
}
