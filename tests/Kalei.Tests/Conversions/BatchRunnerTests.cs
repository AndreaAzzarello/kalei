using System.Collections.Concurrent;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Tests.Broker;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>
/// Ticket 14a: scheduling, results, cancel, retry and the Output folders, with a scripted converter. Waits are on events, never on a delay;
/// the real sandbox is in <see cref="BatchSandboxTests"/>.
/// </summary>
public sealed class BatchRunnerTests : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60);

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private sealed record Call(string Path, string Folder, string Target, ClashRule? Clash, CancellationToken Token);

    private sealed class Converter(Func<Call, Task<ConversionResult>>? run = null) : IFileConverter
    {
        public ConcurrentQueue<Call> Calls { get; } = new();

        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            var call = new Call(sourcePath, outputFolder, targetFormat, clash, cancellationToken);
            Calls.Enqueue(call);
            return run is null ? Task.FromResult(Ok(call)) : run(call);
        }
    }

    private static ConversionResult Ok(Call call) => new() { OutputPath = Path.Combine(call.Folder, Path.GetFileNameWithoutExtension(call.Path) + "." + call.Target) };

    private static BatchItem Item(string path, string subfolder = "") => new() { Path = path, Subfolder = subfolder, Format = "png", Targets = ["webp"] };

    private BatchItem[] Items(int count) => [.. Enumerable.Range(0, count).Select(i => Item(_root.Combine($"{i}.png")))];

    private static Task<IReadOnlyList<BatchOutcome>> RunAsync(IFileConverter converter, IReadOnlyList<BatchItem> items, int parallel = 2, string? folder = null,
        Func<ClashQuestion, CancellationToken, Task<ClashReply>>? ask = null, IReadOnlyList<BatchOutcome>? previous = null, IProgress<BatchUpdate>? progress = null,
        CancellationTokenSource? cancel = null) =>
        new BatchRunner(converter, parallel).RunAsync(items, "webp", folder, ask, progress, cancel?.Token ?? TestContext.Current.CancellationToken, previous).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

    private sealed class Updates : IProgress<BatchUpdate>
    {
        public ConcurrentQueue<BatchUpdate> All { get; } = new();

        public void Report(BatchUpdate value) => All.Enqueue(value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task No_more_Conversions_run_at_once_than_the_limit(int parallel)
    {
        using var entered = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var running = 0;
        var most = 0;
        var converter = new Converter(async call =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            entered.Release();
            await release.WaitAsync(TestContext.Current.CancellationToken);
            Interlocked.Decrement(ref running);
            return Ok(call);
        });

        var run = RunAsync(converter, Items(10), parallel);
        for (var i = 0; i < parallel; i++)
        {
            Assert.True(await entered.WaitAsync(Watchdog, TestContext.Current.CancellationToken));
        }

        for (var i = 0; i < 10; i++)
        {
            release.Release();
        }

        var outcomes = await run;
        Assert.Equal(parallel, most);
        Assert.All(outcomes, o => Assert.Equal(BatchStatus.Done, o.Status));

        static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
            {
            }
        }
    }

    [Fact]
    public async Task A_failure_or_an_exception_on_one_file_never_stops_the_others()
    {
        var converter = new Converter(call => Path.GetFileName(call.Path) switch
        {
            "1.png" => Task.FromResult(new ConversionResult { Error = ErrorCode.Corrupt }),
            "2.png" => throw new IOException("boom"),
            "3.png" => Task.FromException<ConversionResult>(new InvalidOperationException("boom")),
            _ => Task.FromResult(Ok(call)),
        });

        var outcomes = await RunAsync(converter, Items(6), parallel: 1);

        Assert.Equal(
            [(BatchStatus.Done, null), (BatchStatus.Failed, ErrorCode.Corrupt), (BatchStatus.Failed, ErrorCode.Io), (BatchStatus.Failed, ErrorCode.Crash), (BatchStatus.Done, null), (BatchStatus.Done, null)],
            outcomes.Select(o => (o.Status, o.Error)));
    }

    [Fact]
    public async Task Skipped_rows_keep_their_reason_and_a_file_already_in_the_target_is_not_converted()
    {
        BatchItem[] items =
        [
            Item(_root.Combine("a.png")),
            new() { Path = _root.Combine("b.webp"), Format = "webp", Targets = ["png"] },
            new() { Path = _root.Combine("c.bin"), Skip = SkipReason.Unsupported },
        ];
        var converter = new Converter();
        var updates = new Updates();

        var outcomes = await RunAsync(converter, items, progress: updates);

        Assert.Equal([(BatchStatus.Done, null), (BatchStatus.Skipped, SkipReason.AlreadyInFormat), (BatchStatus.Skipped, SkipReason.Unsupported)], outcomes.Select(o => (o.Status, o.Skip)));
        Assert.Single(converter.Calls);
        Assert.Equal([BatchStatus.Queued, BatchStatus.Converting, BatchStatus.Done], updates.All.Where(u => u.Index == 0).Select(u => u.Outcome.Status));
        Assert.Equal(BatchStatus.Skipped, Assert.Single(updates.All, u => u.Index == 1).Outcome.Status);
    }

    [Fact]
    public async Task A_target_that_is_not_offered_is_a_bug_of_the_caller() =>
        await Assert.ThrowsAsync<ArgumentException>(() => new BatchRunner(new Converter(), 1).RunAsync(Items(1), "avif", null, null, null, TestContext.Current.CancellationToken));

    [Fact]
    public async Task A_declined_clash_is_a_skip_with_its_reason()
    {
        var outcomes = await RunAsync(new Converter(_ => Task.FromResult(new ConversionResult { Skipped = true })), Items(1));

        Assert.Equal((BatchStatus.Skipped, SkipReason.ClashDeclined), (outcomes[0].Status, outcomes[0].Skip));
    }

    [Fact]
    public async Task Cancel_all_ends_the_running_files_and_the_waiting_ones_as_cancelled_and_keeps_the_done_ones()
    {
        using var cancel = new CancellationTokenSource();
        var converter = new Converter(async call =>
        {
            if (Path.GetFileName(call.Path) != "0.png")
            {
                await cancel.CancelAsync();
                return new ConversionResult { Error = ErrorCode.Cancelled };
            }

            return Ok(call);
        });

        var outcomes = await RunAsync(converter, Items(5), parallel: 1, cancel: cancel);

        Assert.Equal(BatchStatus.Done, outcomes[0].Status);
        Assert.All(outcomes.Skip(1), o => Assert.Equal((BatchStatus.Cancelled, ErrorCode.Cancelled), (o.Status, o.Error!.Value)));
        Assert.Equal(2, converter.Calls.Count);
    }

    [Fact]
    public async Task Retry_runs_the_failed_and_cancelled_files_again_and_nothing_else_with_a_new_rule()
    {
        BatchItem[] items = [.. Items(4), new() { Path = _root.Combine("c.bin"), Skip = SkipReason.Unsupported }];
        BatchOutcome[] previous =
        [
            new(BatchStatus.Done) { OutputPath = "kept" },
            new(BatchStatus.Failed) { Error = ErrorCode.Io },
            new(BatchStatus.Cancelled) { Error = ErrorCode.Cancelled },
            new(BatchStatus.Skipped) { Skip = SkipReason.ClashDeclined },
            new(BatchStatus.Skipped) { Skip = SkipReason.Unsupported },
        ];
        var converter = new Converter();

        var outcomes = await RunAsync(converter, items, parallel: 1, previous: previous);

        Assert.Equal(["1.png", "2.png"], converter.Calls.Select(c => Path.GetFileName(c.Path)));
        Assert.Equal([BatchStatus.Done, BatchStatus.Done, BatchStatus.Done, BatchStatus.Skipped, BatchStatus.Skipped], outcomes.Select(o => o.Status));
        Assert.Equal("kept", outcomes[0].OutputPath);
    }

    [Fact]
    public async Task One_rule_per_run_so_Apply_to_all_is_not_inherited_by_a_retry()
    {
        var asked = 0;
        Task<ClashReply> Ask(ClashQuestion q, CancellationToken t)
        {
            asked++;
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, ApplyToAll: true));
        }

        var converter = new Converter(async call =>
        {
            await call.Clash!.DecideAsync("a.webp", call.Folder, call.Token);
            return new ConversionResult { Error = ErrorCode.Io };
        });

        var first = await RunAsync(converter, Items(3), parallel: 1, ask: Ask);
        Assert.Equal(1, asked);

        await RunAsync(converter, Items(3), parallel: 1, ask: Ask, previous: first);
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task Without_a_prompt_there_is_no_rule()
    {
        var converter = new Converter();

        await RunAsync(converter, Items(1));

        Assert.Null(Assert.Single(converter.Calls).Clash);
    }

    [Fact]
    public async Task Apply_to_all_is_offered_to_two_clashes_at_once_on_the_last_files_and_not_to_the_last_one_alone()
    {
        var more = new ConcurrentQueue<bool>();
        Task<ClashReply> Ask(ClashQuestion q, CancellationToken t)
        {
            more.Enqueue(q.MoreFiles);
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, ApplyToAll: false));
        }

        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inside = 0;
        var converter = new Converter(async call =>
        {
            if (Interlocked.Increment(ref inside) == 2)
            {
                both.TrySetResult();
            }

            await both.Task; // both are running and nothing waits in the queue
            await call.Clash!.DecideAsync("a.webp", call.Folder, call.Token);
            return Ok(call);
        });

        await RunAsync(converter, Items(2), parallel: 2, ask: Ask);
        Assert.True(more.First());

        more.Clear();
        await RunAsync(converter, Items(1), ask: Ask);
        Assert.False(Assert.Single(more));
    }

    [Fact]
    public async Task With_no_chosen_folder_each_Output_goes_beside_its_Source()
    {
        var converter = new Converter();
        BatchItem[] items = [Item(_root.Combine("a.png")), Item(_root.Combine("top", "sub", "b.png"), Path.Combine("top", "sub"))];

        await RunAsync(converter, items, parallel: 1);

        Assert.Equal([_root.Path, _root.Combine("top", "sub")], converter.Calls.Select(c => c.Folder));
    }

    [Fact]
    public async Task With_a_chosen_folder_the_dropped_tree_is_recreated_under_it_just_before_each_file()
    {
        var chosen = _root.Combine("out");
        Directory.CreateDirectory(chosen);
        var deep = Path.Combine("top", "2026", "may");
        var converter = new Converter(call =>
        {
            Assert.True(Directory.Exists(call.Folder));
            return Task.FromResult(Ok(call));
        });

        await RunAsync(converter, [Item("a.png"), Item("b.png", "top"), Item("c.png", deep)], parallel: 1, folder: chosen);

        Assert.Equal([chosen, Path.Combine(chosen, "top"), Path.Combine(chosen, deep)], converter.Calls.Select(c => c.Folder));
    }

    [Fact]
    public async Task A_chosen_folder_that_is_gone_is_not_created_again()
    {
        var chosen = _root.Combine("gone");
        var converter = new Converter();

        var outcomes = await RunAsync(converter, [Item("b.png", "top")], folder: chosen);

        Assert.Equal((BatchStatus.Failed, ErrorCode.Io), (outcomes[0].Status, outcomes[0].Error!.Value));
        Assert.False(Directory.Exists(chosen));
        Assert.Empty(converter.Calls);
    }

    [Fact]
    public async Task A_junction_or_a_file_in_the_way_of_the_tree_is_E_IO_and_nothing_goes_through_it()
    {
        var chosen = _root.Combine("out");
        var elsewhere = _root.Combine("elsewhere");
        Directory.CreateDirectory(chosen);
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(chosen, "file"), "");
        var junction = Path.Combine(chosen, "top");
        Assert.SkipUnless(ReparsePoints.TryJunction(junction, elsewhere), "junctions are not available");
        var converter = new Converter();

        var outcomes = await RunAsync(converter, [Item("a.png", Path.Combine("top", "sub")), Item("b.png", "file"), Item("c.png", "other")], folder: chosen);

        Assert.Equal([BatchStatus.Failed, BatchStatus.Failed, BatchStatus.Done], outcomes.Select(o => o.Status));
        Assert.Equal([ErrorCode.Io, ErrorCode.Io], outcomes.Take(2).Select(o => o.Error!.Value));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
        Directory.Delete(junction);
    }
}
