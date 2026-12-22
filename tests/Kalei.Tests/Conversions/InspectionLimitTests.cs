using System.Diagnostics;
using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Platform;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 13, criterion 5: at most two inspection Workers (Probe and Preview) run at once; the others wait, and a request that is cancelled while it waits starts none.</summary>
[SupportedOSPlatform("windows")]
public sealed class InspectionLimitTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60); // only for a broken build; nothing waits for it

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private string File(string name)
    {
        var path = _root.Combine(name);
        System.IO.File.WriteAllBytes(path, Png);
        return path;
    }

    /// <summary>Every Worker says Hello and then stays silent, so a request holds its slot until it is cancelled. Counts the Workers alive each time one starts.</summary>
    private sealed class SlotLauncher(string behaviour = "StallAfterHello") : ISandboxLauncher
    {
        private readonly Lock _gate = new();
        private readonly List<IEnded> _workers = [];
        private readonly Dictionary<int, TaskCompletionSource> _opened = [];
        private int _openCount;
        private readonly Dictionary<int, TaskCompletionSource> _signals = [];

        public int Started { get; private set; }

        /// <summary>The most Workers alive at the same time, counted at each start.</summary>
        public int MaxLive { get; private set; }

        public bool AllEnded
        {
            get
            {
                lock (_gate)
                {
                    return _workers.TrueForAll(w => w.Ended);
                }
            }
        }

        /// <summary>Completes when the Core has written the Hello and the request to the n-th Worker to get there (1-based): its session is then past the Hello, so a Cancel goes through the grace.</summary>
        public Task OpenOf(int n)
        {
            lock (_gate)
            {
                return Opened(n).Task;
            }
        }

        /// <summary>Completes when the n-th Worker (1-based) has been started.</summary>
        public Task StartOf(int n)
        {
            lock (_gate)
            {
                return Signal(n).Task;
            }
        }

        public IWorkerProcess Start(WorkerStart start)
        {
            lock (_gate)
            {
                MaxLive = Math.Max(MaxLive, _workers.Count(w => !w.Ended) + 1);
                var worker = new TappedWorker(new InProcessWorker(behaviour), () =>
                {
                    lock (_gate)
                    {
                        Opened(++_openCount).TrySetResult();
                    }
                });
                _workers.Add(worker);
                Started++;
                Signal(Started).TrySetResult();
                return worker;
            }
        }

        private TaskCompletionSource Opened(int n) =>
            _opened.TryGetValue(n, out var signal) ? signal : _opened[n] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        private TaskCompletionSource Signal(int n) =>
            _signals.TryGetValue(n, out var signal) ? signal : _signals[n] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Tells when the Core has written its second frame (the Hello reply, then the request): from then on the session is Open.</summary>
    private sealed class TappedWorker : IWorkerProcess, IEnded
    {
        private readonly InProcessWorker _inner;
        private int _flushes;

        public TappedWorker(InProcessWorker inner, Action requestWritten)
        {
            _inner = inner;
            ToWorker = new TapStream(inner.ToWorker, () =>
            {
                if (Interlocked.Increment(ref _flushes) == 2)
                {
                    requestWritten();
                }
            });
        }

        public bool Ended => _inner.Ended;

        public Stream ToWorker { get; }

        public Stream FromWorker => _inner.FromWorker;

        public WorkerEndCause EndCause => _inner.EndCause;

        public Task WaitForExitAsync() => _inner.WaitForExitAsync();

        public void Kill() => _inner.Kill();

        public void Dispose() => _inner.Dispose();
    }

    private sealed class TapStream(Stream inner, Action onFlush) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            await inner.FlushAsync(cancellationToken);
            onFlush();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => inner.WriteAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static FileInspector Inspector(ISandboxLauncher launcher, WatchdogTimes? times = null) =>
        new(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), times: times);

    [Fact]
    public async Task A_third_request_waits_until_a_slot_is_free_and_never_more_than_two_Workers_run()
    {
        var launcher = new SlotLauncher();
        var inspector = Inspector(launcher);
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        using var third = new CancellationTokenSource();

        var runs = new List<Task<InspectedFile>>
        {
            inspector.InspectAsync(File("a.png"), first.Token),
            inspector.InspectAsync(File("b.png"), second.Token),
        };
        await launcher.StartOf(2).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        runs.Add(inspector.InspectAsync(File("c.png"), third.Token));

        await first.CancelAsync(); // its Worker ends, its slot is free: only now may the third request start one
        await launcher.StartOf(3).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.Equal(2, launcher.MaxLive);

        await second.CancelAsync();
        await third.CancelAsync();
        await Task.WhenAll(runs).WaitAsync(Watchdog, TestContext.Current.CancellationToken); // none of them throws
        Assert.Equal(3, launcher.Started); // the cancelled requests did not go on to start a Preview Worker
        Assert.True(launcher.AllEnded);
    }

    [Fact]
    public async Task A_request_cancelled_while_it_waits_for_a_slot_starts_no_Worker_and_does_not_throw()
    {
        var launcher = new SlotLauncher();
        var inspector = Inspector(launcher);
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var holders = new[] { inspector.InspectAsync(File("a.png"), first.Token), inspector.InspectAsync(File("b.png"), second.Token) };
        await launcher.StartOf(2).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        var info = await inspector.InspectAsync(File("c.png"), new CancellationToken(canceled: true)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(("png", null), (info.Format, info.Preview));
        Assert.Equal(2, launcher.Started);

        await first.CancelAsync();
        await second.CancelAsync();
        await Task.WhenAll(holders).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.True(launcher.AllEnded);
    }

    [Fact]
    public async Task A_cancelled_Probe_does_not_go_on_to_start_a_Preview_Worker()
    {
        var launcher = new SlotLauncher();
        var inspector = Inspector(launcher);
        using var cancel = new CancellationTokenSource();
        var run = inspector.InspectAsync(File("a.png"), cancel.Token);
        await launcher.StartOf(1).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        await cancel.CancelAsync();
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(1, launcher.Started);
        Assert.True(launcher.AllEnded);
    }

    [Fact]
    public async Task A_superseded_inspection_is_over_well_before_the_three_seconds_of_a_Conversion_even_if_the_Worker_ignores_Cancel()
    {
        var launcher = new SlotLauncher("Heartbeats"); // answers with heartbeats for ever and never the Cancel
        var inspector = Inspector(launcher); // the times the App uses
        using var cancel = new CancellationTokenSource();
        var run = inspector.InspectAsync(File("a.png"), cancel.Token);
        await launcher.OpenOf(1).WaitAsync(Watchdog, TestContext.Current.CancellationToken); // past the Hello: the Cancel now goes through the grace

        var clock = Stopwatch.StartNew();
        await cancel.CancelAsync();
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        var took = clock.Elapsed;

        TestContext.Current.SendDiagnosticMessage($"Cancel of a silent inspection Worker took {took.TotalMilliseconds:F0} ms (grace {FileInspector.CancelGrace.TotalMilliseconds:F0} ms)");
        Assert.True(launcher.AllEnded);
        Assert.True(took < WatchdogTimes.Default.CancelGrace, $"took {took}"); // the grace of a Conversion is 3 s; a read-only request needs less
    }

    /// <summary>Starts n inspections of Workers that ignore Cancel, waits until all are past their Hello, then cancels them all and asks for one more; returns how long that one waits for its Worker.</summary>
    private async Task<TimeSpan> WaitOfNewestAsync(int older)
    {
        var launcher = new SlotLauncher("Heartbeats");
        var inspector = Inspector(launcher);
        var tokens = Enumerable.Range(0, older + 1).Select(_ => new CancellationTokenSource()).ToArray();
        try
        {
            var runs = new List<Task<InspectedFile>>();
            for (var i = 0; i < older; i++)
            {
                runs.Add(inspector.InspectAsync(File($"{older}-{i}.png"), tokens[i].Token));
                await launcher.OpenOf(i + 1).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
            }

            foreach (var token in tokens.Take(older))
            {
                await token.CancelAsync();
            }

            var clock = Stopwatch.StartNew();
            runs.Add(inspector.InspectAsync(File($"{older}-new.png"), tokens[older].Token));
            await launcher.StartOf(older + 1).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
            var waited = clock.Elapsed;

            await launcher.OpenOf(older + 1).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
            await tokens[older].CancelAsync();
            await Task.WhenAll(runs).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
            Assert.True(launcher.MaxLive <= 2);
            return waited;
        }
        finally
        {
            foreach (var token in tokens)
            {
                token.Dispose();
            }
        }
    }

    [Fact]
    public async Task The_newest_file_waits_at_most_the_grace_for_a_Worker_even_if_the_older_ones_ignore_Cancel()
    {
        var typical = await WaitOfNewestAsync(older: 1); // one slot is still free
        var worst = await WaitOfNewestAsync(older: 2); // both slots are held by Workers in their grace

        TestContext.Current.SendDiagnosticMessage($"Newest file waits for a Worker: {typical.TotalMilliseconds:F0} ms with one older inspection in its grace, {worst.TotalMilliseconds:F0} ms with two (grace {FileInspector.CancelGrace.TotalMilliseconds:F0} ms)");
        Assert.True(worst < WatchdogTimes.Default.CancelGrace, $"waited {worst}"); // not the 3 s of a Conversion
    }
}
