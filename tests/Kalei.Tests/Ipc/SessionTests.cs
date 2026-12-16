using Kalei.Core.Ipc;
using Kalei.Core.Logging;
using Kalei.Core.Platform;
using Xunit;

namespace Kalei.Tests.Ipc;

/// <summary>
/// The Core's session against scripted Workers: the success paths, and cases 9 to 15 of the table in docs/ipc-spec.md (cases 1 to 8
/// and 12 are also run here end to end, through real frames). Every test runs on both transports.
/// </summary>
public sealed class SessionTests
{
    private sealed class ListLog : IKaleiLog
    {
        public List<LogEvent> Events { get; } = [];

        public void Write(LogEvent logEvent) => Events.Add(logEvent);
    }

    private static readonly ProbeMessage s_probe = new() { Source = 1 };
    private static readonly PreviewMessage s_preview = new() { Source = 1, MaxSize = 256 };
    private static readonly PreviewMessage s_smallPreview = new() { Source = 1, MaxSize = 16 };
    private static readonly CanaryMessage s_canary = new() { LocalPort = 50000 };

    // A test that does not prove time keeps the watchdog out of the way: on a loaded runner a Worker may need longer than the short
    // in-process times to write its first frame, and the verdict of the test must not depend on how fast the machine is.
    private static readonly TimeSpan s_far = TimeSpan.FromSeconds(60);

    private static readonly WatchdogTimes s_noWatchdog = new() { Hello = s_far, Heartbeat = s_far, CancelGrace = s_far, FinalGrace = s_far };

    // A test that proves one watchdog shortens only that one; the others stay far, so the verdict cannot come from the wrong timer.
    private static WatchdogTimes OnlyShort(Transport transport, ProtocolReason reason)
    {
        var shortTimes = TestLaunchers.Times(transport);
        return reason switch
        {
            ProtocolReason.HelloTimeout => s_noWatchdog with { Hello = shortTimes.Hello },
            ProtocolReason.Heartbeat => s_noWatchdog with { Heartbeat = shortTimes.Heartbeat },
            _ => s_noWatchdog, // the request's own timeout is the short one
        };
    }

    public static TheoryData<Transport> Both() => new() { Transport.InProcess, Transport.Process };

    private static async Task<(RequestOutcome Outcome, ListLog Log, ITestLauncher Launcher)> RunAsync(
        Transport transport, string behaviour, IpcMessage request, long? sourceSize = null, TimeSpan? timeout = null,
        IProgress<ProgressMessage>? progress = null, CancellationTokenSource? cancelSource = null, WatchdogTimes? times = null)
    {
        var launcher = TestLaunchers.For(transport, behaviour);
        var log = new ListLog();
        var session = new WorkerSession(launcher, Kalei.FakeWorker.FakeCatalog.Create(), log, times ?? s_noWatchdog);
        var options = new RequestOptions { Timeout = timeout ?? TimeSpan.FromSeconds(30), SourceSize = sourceSize };
        var outcome = await session.RunAsync(request, options, progress, cancelSource?.Token ?? TestContext.Current.CancellationToken);
        return (outcome, log, launcher);
    }

    // --- success -----------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Probe_Normal_ReturnsTheProbeResult(Transport transport)
    {
        var (outcome, log, launcher) = await RunAsync(transport, "Normal", s_probe);

        Assert.True(outcome.Succeeded);
        var answer = Assert.IsType<ProbeResultMessage>(outcome.Answer);
        Assert.Equal("png", answer.Format);
        Assert.Empty(log.Events);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Preview_Normal_ReturnsThePixels(Transport transport)
    {
        var (outcome, _, launcher) = await RunAsync(transport, "Normal", s_preview);

        Assert.True(outcome.Succeeded);
        Assert.Equal(16, outcome.Pixels!.Length);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Convert_Normal_ReturnsTheResultAndReportsProgress(Transport transport)
    {
        var seen = new System.Collections.Concurrent.ConcurrentQueue<ProgressMessage>();
        var (outcome, _, launcher) = await RunAsync(transport, "Normal", FrameTests.ConvertSample(), progress: new Progress<ProgressMessage>(seen.Enqueue));

        Assert.True(outcome.Succeeded);
        var result = Assert.IsType<ResultMessage>(outcome.Answer);
        Assert.Equal(10, result.OutputBytes);
        Assert.Equal([Notice.FirstFrameOnly], result.Warnings);
        // Progress<T> posts to the thread pool: wait for the event, with a generous bound, never for a fixed time.
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!seen.ToArray().Any(p => p.Fraction == 0.5) && !bound.IsCancellationRequested)
        {
            await Task.Yield();
        }

        Assert.Contains(seen.ToArray(), p => p.Fraction == 0.5);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Canary_Normal_ReturnsTheCanaryResult(Transport transport)
    {
        var (outcome, _, _) = await RunAsync(transport, "Normal", s_canary);

        Assert.True(outcome.Succeeded);
        Assert.IsType<CanaryResultMessage>(outcome.Answer);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task WorkerError_IsThatCode_WithNoReasonAndNoLogEvent(Transport transport)
    {
        var (outcome, log, _) = await RunAsync(transport, "WorkerError", s_probe);

        Assert.Equal(ErrorCode.Corrupt, outcome.Error);
        Assert.Null(outcome.Reason);
        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task NonZeroExitCodeAfterAValidResult_IsIgnored_CaseFifteen()
    {
        var (outcome, _, launcher) = await RunAsync(Transport.Process, "NonZeroExitAfterResult", FrameTests.ConvertSample());

        Assert.True(outcome.Succeeded);
        Assert.True(launcher.LastWorkerEnded);
    }

    // --- the table: every way a Worker can go wrong ------------------------------------------------------------------

    public static TheoryData<string, string, ErrorCode, ProtocolReason> Failures()
    {
        var data = new TheoryData<string, string, ErrorCode, ProtocolReason>();
        void Add(string behaviour, string request, ErrorCode code, ProtocolReason reason) => data.Add(behaviour, request, code, reason);

        // Case 1 to 8: the frame itself.
        Add("HugeLength", "probe", ErrorCode.Protocol, ProtocolReason.FrameTooLarge);
        Add("NegativeLength", "probe", ErrorCode.Protocol, ProtocolReason.FrameTooLarge);
        Add("ZeroLength", "probe", ErrorCode.Protocol, ProtocolReason.BadLength);
        Add("TooLargeForType", "probe", ErrorCode.Protocol, ProtocolReason.FrameTooLargeForType);
        Add("BadJsonPrefix", "probe", ErrorCode.Protocol, ProtocolReason.BadJson);
        Add("InvalidJson", "probe", ErrorCode.Protocol, ProtocolReason.BadJson);
        Add("DuplicateKey", "probe", ErrorCode.Protocol, ProtocolReason.BadJson);
        Add("NullValue", "probe", ErrorCode.Protocol, ProtocolReason.BadJson);
        Add("TrailingBytes", "probe", ErrorCode.Protocol, ProtocolReason.BadJson);
        Add("UnknownType", "probe", ErrorCode.Protocol, ProtocolReason.UnknownType);
        Add("UnknownField", "probe", ErrorCode.Protocol, ProtocolReason.UnknownField);
        Add("MissingField", "convert", ErrorCode.Protocol, ProtocolReason.MissingField);
        Add("BadValue", "probe", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("ForbiddenErrorCode", "probe", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("ProgressBothFields", "probe", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("ProgressDecreasing", "convert", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("ProgressBytesOverSource", "convert", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("PreviewLengthMismatch", "preview", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("PreviewTooBig", "smallpreview", ErrorCode.Protocol, ProtocolReason.BadValue);
        Add("HelloBadModule", "probe", ErrorCode.Protocol, ProtocolReason.BadValue);

        // Case 9: sequence.
        Add("FirstFrameIsProgress", "probe", ErrorCode.Protocol, ProtocolReason.OutOfSequence);
        Add("AlwaysProbeResult", "convert", ErrorCode.Protocol, ProtocolReason.OutOfSequence);
        Add("TwoFinals", "convert", ErrorCode.Protocol, ProtocolReason.OutOfSequence);
        Add("FrameAfterFinal", "convert", ErrorCode.Protocol, ProtocolReason.OutOfSequence);
        Add("HelloInOpen", "probe", ErrorCode.Protocol, ProtocolReason.OutOfSequence);

        // Case 10, 11: version, rate.
        Add("BadVersion", "probe", ErrorCode.Protocol, ProtocolReason.BadVersion);
        Add("Flood", "probe", ErrorCode.Protocol, ProtocolReason.FrameRate);

        // Case 12: the pipe closes.
        Add("CloseMidFrame", "probe", ErrorCode.Crash, ProtocolReason.PipeClosed);
        Add("ExitBeforeFinal", "probe", ErrorCode.Crash, ProtocolReason.PipeClosed);

        // Case 13: time.
        Add("Silent", "probe", ErrorCode.Time, ProtocolReason.HelloTimeout);
        Add("StallAfterHello", "probe", ErrorCode.Time, ProtocolReason.Heartbeat);
        Add("Heartbeats", "timeout", ErrorCode.Time, ProtocolReason.Timeout);
        return data;
    }

    private static IpcMessage RequestFor(string kind) => kind switch
    {
        "probe" => s_probe,
        "preview" => s_preview,
        "smallpreview" => s_smallPreview,
        "convert" or "timeout" => FrameTests.ConvertSample(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task InProcess_Violation_EndsTheWorkerWithTheCodeAndTheReason(string behaviour, string request, ErrorCode code, ProtocolReason reason)
    {
        // Only the three timing cases depend on a timer, and each shortens only its own (OnlyShort); every other verdict comes from a frame.
        var (outcome, log, launcher) = await RunAsync(Transport.InProcess, behaviour, RequestFor(request),
            sourceSize: 1000, timeout: request == "timeout" ? TimeSpan.FromMilliseconds(400) : null,
            times: OnlyShort(Transport.InProcess, reason));

        Assert.Equal(code, outcome.Error);
        Assert.Equal(reason, outcome.Reason);
        Assert.Null(outcome.Answer);
        var logged = Assert.Single(log.Events);
        Assert.Equal((LogEventCode.IpcEnd, code, reason), (logged.Code, logged.Error, logged.Reason));
        Assert.True(launcher.LastWorkerEnded, "the Worker must always be ended");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Process_Violation_EndsTheWorkerWithTheCodeAndTheReason(string behaviour, string request, ErrorCode code, ProtocolReason reason)
    {
        var (outcome, log, launcher) = await RunAsync(Transport.Process, behaviour, RequestFor(request),
            sourceSize: 1000, timeout: request == "timeout" ? TimeSpan.FromMilliseconds(1500) : null,
            times: OnlyShort(Transport.Process, reason));

        Assert.Equal(code, outcome.Error);
        Assert.Equal(reason, outcome.Reason);
        Assert.Single(log.Events);
        Assert.True(launcher.LastWorkerEnded, "the Worker must always be ended");
    }

    // --- case 14: Cancel ---------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Cancel_ToAWorkerThatObeys_EndsAsCancelled(Transport transport)
    {
        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(TimeSpan.FromMilliseconds(400));

        var (outcome, log, launcher) = await RunAsync(transport, "CancelRespect", FrameTests.ConvertSample(), cancelSource: cancel);

        Assert.Equal(ErrorCode.Cancelled, outcome.Error);
        Assert.Null(outcome.Reason);
        Assert.Empty(log.Events);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Cancel_ToAWorkerThatIgnoresIt_IsKilledAfterTheGrace_AndStaysCancelled(Transport transport)
    {
        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(TimeSpan.FromMilliseconds(400));
        var started = System.Diagnostics.Stopwatch.StartNew();

        var (outcome, _, launcher) = await RunAsync(transport, "Heartbeats", FrameTests.ConvertSample(), cancelSource: cancel, times: s_noWatchdog with { CancelGrace = TestLaunchers.Times(transport).CancelGrace });

        Assert.Equal(ErrorCode.Cancelled, outcome.Error);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
        Assert.True(launcher.LastWorkerEnded);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Cancel_BeforeTheHello_KillsTheWorker(Transport transport)
    {
        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(TimeSpan.FromMilliseconds(100));

        var (outcome, _, launcher) = await RunAsync(transport, "Silent", s_probe, cancelSource: cancel);

        Assert.Equal(ErrorCode.Cancelled, outcome.Error);
        Assert.True(launcher.LastWorkerEnded);
    }

    // --- E_SANDBOX ---------------------------------------------------------------------------------------------------

    private sealed class RefusingLauncher : ISandboxLauncher
    {
        public IWorkerProcess Start(WorkerStart start) => throw new InvalidOperationException("no sandbox");
    }

    // --- Limits of the sandbox: the channel closes, the sandbox says why ------------------------------------------------

    /// <summary>A Worker the sandbox ended: both pipes are already closed and the launcher knows the cause.</summary>
    private sealed class EndedByLauncher(WorkerEndCause cause) : ISandboxLauncher
    {
        public WorkerStart? Received { get; private set; }

        public IWorkerProcess Start(WorkerStart start)
        {
            Received = start;
            return new EndedWorker(cause);
        }

        private sealed class EndedWorker(WorkerEndCause cause) : IWorkerProcess
        {
            public Stream ToWorker => Stream.Null;

            public Stream FromWorker => Stream.Null;

            public WorkerEndCause EndCause => cause;

            public Task WaitForExitAsync() => Task.CompletedTask;

            public void Kill()
            {
            }

            public void Dispose()
            {
            }
        }
    }

    [Theory]
    [InlineData(WorkerEndCause.MemoryLimit, ErrorCode.Mem)]
    [InlineData(WorkerEndCause.MemoryPeak, ErrorCode.Mem)]
    [InlineData(WorkerEndCause.TimeLimit, ErrorCode.Time)]
    [InlineData(WorkerEndCause.None, ErrorCode.Crash)]
    public async Task ChannelClosedBySandboxLimit_IsEMemOrETime_OtherwiseECrash(WorkerEndCause cause, ErrorCode expected)
    {
        var session = new WorkerSession(new EndedByLauncher(cause), Kalei.FakeWorker.FakeCatalog.Create(), new ListLog(), WatchdogTimes.Default);

        var outcome = await session.RunAsync(s_probe, new RequestOptions { Timeout = TimeSpan.FromSeconds(1) }, null, TestContext.Current.CancellationToken);

        Assert.Equal(expected, outcome.Error);
    }

    /// <summary>A launcher whose Workers report the given end cause, whatever they did (what the sandbox says after the process has ended).</summary>
    private sealed class CausedLauncher(ISandboxLauncher inner, WorkerEndCause cause) : ISandboxLauncher
    {
        public IWorkerProcess Start(WorkerStart start) => new Caused(inner.Start(start), cause);

        private sealed class Caused(IWorkerProcess worker, WorkerEndCause cause) : IWorkerProcess
        {
            public Stream ToWorker => worker.ToWorker;

            public Stream FromWorker => worker.FromWorker;

            public WorkerEndCause EndCause => cause;

            public Task WaitForExitAsync() => worker.WaitForExitAsync();

            public void Kill() => worker.Kill();

            public void Dispose() => worker.Dispose();
        }
    }

    [Theory]
    [InlineData("WorkerError", WorkerEndCause.MemoryLimit, ErrorCode.Mem)] // libvips ran out of memory at the cap and said "corrupt": the Job knows better
    [InlineData("WorkerError", WorkerEndCause.MemoryPeak, ErrorCode.Corrupt)] // a peak near the cap is an inference: a large corrupt file stays E_CORRUPT
    [InlineData("WorkerError", WorkerEndCause.None, ErrorCode.Corrupt)]
    [InlineData("WorkerError", WorkerEndCause.TimeLimit, ErrorCode.Corrupt)] // only memory is blamed on an honest error
    [InlineData("Normal", WorkerEndCause.MemoryLimit, null)] // a success stays a success
    public async Task AnHonestErrorOfAWorkerThatHitTheMemoryCapIsEMem(string behaviour, WorkerEndCause cause, ErrorCode? expected)
    {
        var session = new WorkerSession(new CausedLauncher(TestLaunchers.For(Transport.InProcess, behaviour), cause), Kalei.FakeWorker.FakeCatalog.Create(),
            new ListLog(), s_noWatchdog);

        var outcome = await session.RunAsync(s_probe, new RequestOptions { Timeout = TimeSpan.FromSeconds(5) }, null, TestContext.Current.CancellationToken);

        Assert.Equal(expected, outcome.Error);
        Assert.Null(outcome.Reason);
    }

    [Fact]
    public async Task TheLimitsOfTheRequestReachTheLauncher()
    {
        var launcher = new EndedByLauncher(WorkerEndCause.None);
        var session = new WorkerSession(launcher, Kalei.FakeWorker.FakeCatalog.Create(), new ListLog(), WatchdogTimes.Default);
        using var handle = File.OpenHandle(typeof(SessionTests).Assembly.Location);
        var options = new RequestOptions { Timeout = TimeSpan.FromSeconds(30), MemoryLimitBytes = 123_456_789, Handles = [handle] };

        await session.RunAsync(s_probe, options, null, TestContext.Current.CancellationToken);

        Assert.Equal(123_456_789, launcher.Received!.MemoryLimitBytes);
        Assert.Same(handle, Assert.Single(launcher.Received.InheritedHandles));
        Assert.Equal(TimeSpan.FromSeconds(30) * Environment.ProcessorCount, launcher.Received.CpuTimeLimit);
    }

    [Fact]
    public async Task LauncherThatCannotStart_IsESandbox_AndNothingRuns()
    {
        var session = new WorkerSession(new RefusingLauncher(), Kalei.FakeWorker.FakeCatalog.Create(), new ListLog(), WatchdogTimes.Default);

        var outcome = await session.RunAsync(s_probe, new RequestOptions { Timeout = TimeSpan.FromSeconds(1) }, null, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Sandbox, outcome.Error);
        Assert.Null(outcome.Answer);
    }

    private sealed class FailingLauncher(Exception error) : ISandboxLauncher
    {
        public IWorkerProcess Start(WorkerStart start) => throw error;
    }

    [Fact]
    public async Task LauncherThatCannotStart_IsLoggedWithTheFailureAndTheOsCode_AndNothingElse()
    {
        var log = new ListLog();
        var session = new WorkerSession(new FailingLauncher(new SandboxStartException(SandboxFailure.Job, 5)), Kalei.FakeWorker.FakeCatalog.Create(), log, WatchdogTimes.Default);

        await session.RunAsync(s_probe, new RequestOptions { Timeout = TimeSpan.FromSeconds(1) }, null, TestContext.Current.CancellationToken);

        var logged = Assert.Single(log.Events);
        Assert.Equal(LogEventCode.SandboxStart, logged.Code);
        Assert.Equal(ErrorCode.Sandbox, logged.Error);
        Assert.Equal(SandboxFailure.Job, logged.Sandbox);
        Assert.Equal(5, logged.OsError);
    }

    [Fact]
    public async Task LauncherThatThrowsAnythingElse_IsESandboxWithFailureOther()
    {
        var log = new ListLog();
        var session = new WorkerSession(new FailingLauncher(new InvalidOperationException("a message that names a path")), Kalei.FakeWorker.FakeCatalog.Create(), log, WatchdogTimes.Default);

        var outcome = await session.RunAsync(s_probe, new RequestOptions { Timeout = TimeSpan.FromSeconds(1) }, null, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Sandbox, outcome.Error);
        Assert.Equal(SandboxFailure.Other, Assert.Single(log.Events).Sandbox);
    }

    [Fact]
    public async Task ARequestThatIsNotARequest_IsRefused()
    {
        var session = new WorkerSession(TestLaunchers.For(Transport.InProcess, "Normal"), Kalei.FakeWorker.FakeCatalog.Create(), new ListLog(), WatchdogTimes.Default);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            session.RunAsync(new CancelMessage(), new RequestOptions { Timeout = TimeSpan.FromSeconds(1) }, null, TestContext.Current.CancellationToken));
    }
}
