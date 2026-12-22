using System.Runtime.Versioning;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Platform;
using Kalei.Tests.Broker;
using Kalei.Tests.Platform;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 13, criterion 5 with the real Windows sandbox and a scripted Worker: a burst of drops reads the last file, and no Worker is left alive.</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class InspectionBurstTests(SandboxFixture sandbox) : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(90);

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private sealed class RecordingLauncher(ISandboxLauncher inner) : ISandboxLauncher
    {
        public List<IWorkerProcess> Started { get; } = [];

        public IWorkerProcess Start(WorkerStart start)
        {
            var process = inner.Start(start);
            lock (Started)
            {
                Started.Add(process);
            }

            return process;
        }
    }

    [Fact]
    public async Task A_burst_of_three_drops_shows_the_last_file_and_leaves_no_Worker_alive()
    {
        var launcher = new RecordingLauncher(sandbox.Launcher(Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe"), "Normal"));
        var catalog = FakeWorker.FakeCatalog.Create();
        var clock = new FakeTimeProvider();
        using var model = new MainViewModel(new FileInspector(launcher, catalog, new Ipc.BuiltinWorkerTests.NoLog()),
            Task.FromResult(new StartupResult(catalog, true, 0)), new Localizer("en"), clock: clock);

        var a = model.LoadAsync(PngFile.Make(_root.Path, "a.png"));
        var b = model.LoadAsync(PngFile.Make(_root.Path, "b.png"));
        var c = model.LoadAsync(PngFile.Make(_root.Path, "c.png"));
        clock.Advance(MainViewModel.Debounce);
        await Task.WhenAll(a, b, c).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(("c.png", MainState.TargetChosen), (model.FileName, model.State));
        Assert.True(model.HasPreview);
        lock (launcher.Started)
        {
            Assert.InRange(launcher.Started.Count, 2, 3); // the Probe and the Preview of c, and perhaps the Probe of a that started before b arrived; none for b
        }

        foreach (var process in launcher.Started.ToArray())
        {
            await process.WaitForExitAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        }
    }
}
