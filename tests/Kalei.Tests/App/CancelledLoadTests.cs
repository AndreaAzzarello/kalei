using System.Runtime.Versioning;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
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

    [Fact]
    public async Task Removing_the_file_while_the_Worker_is_silent_ends_the_load_without_an_exception_and_ends_the_Worker()
    {
        var launcher = TestLaunchers.For(Transport.InProcess, "StallAfterHello");
        var inspector = new FileInspector(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog());
        using var model = new MainViewModel(inspector, Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), new Localizer("en"));

        var load = model.LoadAsync(Png());
        await Task.Delay(300, TestContext.Current.CancellationToken); // the Probe has started and waits for the Worker (the cancel must come while it waits)
        model.Remove();
        await load; // must not throw

        Assert.Equal(MainState.Empty, model.State);
        Assert.True(launcher.LastWorkerEnded);
    }

    [Fact]
    public async Task A_second_drop_while_the_first_is_silent_ends_the_first_without_an_exception()
    {
        var inspector = new FileInspector(TestLaunchers.For(Transport.InProcess, "StallAfterHello"), FakeCatalog.Create(), new BuiltinWorkerTests.NoLog());
        using var model = new MainViewModel(inspector, Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), new Localizer("en"));

        var first = model.LoadAsync(Png());
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var second = model.LoadAsync(Png("b.png"));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        model.Remove();

        await first;
        await second;
    }
}
