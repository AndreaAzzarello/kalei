using System.Runtime.Versioning;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>A drop that is replaced or removed while the Worker is still answering must end quietly: the window never sees an exception (the handlers are async void).</summary>
[SupportedOSPlatform("windows")]
public sealed class CancelledLoadTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private string Png(string name = "a.png")
    {
        var path = _root.Combine(name);
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]);
        return path;
    }

    /// <summary>Tells the test when a Worker has been started, so it cancels while that Worker is running and not after a pause it hopes is long enough.</summary>
    private sealed class SignallingLauncher(ITestLauncher inner) : Kalei.Core.Platform.ISandboxLauncher
    {
        private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;

        public bool LastWorkerEnded => inner.LastWorkerEnded;

        public Task FirstStarted => _first.Task;

        public Task SecondStarted => _second.Task;

        public Kalei.Core.Platform.IWorkerProcess Start(Kalei.Core.Platform.WorkerStart start)
        {
            var worker = inner.Start(start);
            (Interlocked.Increment(ref _started) == 1 ? _first : _second).TrySetResult();
            return worker;
        }
    }

    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60); // only for a broken build; nothing waits for it

    [Fact]
    public async Task Removing_the_file_while_the_Worker_is_silent_ends_the_load_without_an_exception_and_ends_the_Worker()
    {
        var launcher = new SignallingLauncher(TestLaunchers.For(Transport.InProcess, "StallAfterHello"));
        var inspector = new FileInspector(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog());
        using var model = new MainViewModel(inspector, Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), new Localizer("en"));

        var load = model.LoadAsync(Png());
        await launcher.FirstStarted.WaitAsync(Watchdog, TestContext.Current.CancellationToken); // the Probe has started and waits for the Worker (the cancel must come while it waits)
        model.Remove();
        await load.WaitAsync(Watchdog, TestContext.Current.CancellationToken); // must not throw

        Assert.Equal(MainState.Empty, model.State);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Fact]
    public async Task A_second_drop_while_the_first_is_silent_ends_the_first_without_an_exception()
    {
        var launcher = new SignallingLauncher(TestLaunchers.For(Transport.InProcess, "StallAfterHello"));
        var inspector = new FileInspector(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog());
        var clock = new FakeTimeProvider();
        using var model = new MainViewModel(inspector, Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), new Localizer("en"), clock: clock);

        var first = model.LoadAsync(Png());
        await launcher.FirstStarted.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        var second = model.LoadAsync(Png("b.png"));
        clock.Advance(MainViewModel.Debounce); // the second drop waits for the debounce, then reads its own file
        await launcher.SecondStarted.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        model.Remove();

        await first.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        await second.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.True(launcher.LastWorkerEnded);
    }
}
