using System.Runtime.Versioning;
using Kalei.Core.Platform;
using Xunit;

namespace Kalei.Tests.Platform;

/// <summary>Ticket 14a: a Batch starts several Workers at the same moment through one launcher, as the App does.</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class ParallelStartTests(SandboxFixture sandbox)
{
    [Fact]
    public async Task Workers_started_at_the_same_moment_all_start()
    {
        const int Parallel = 4;
        var launcher = sandbox.Launcher(Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe"), "write:result");
        var failures = new List<string>();

        for (var round = 0; round < 25; round++)
        {
            using var together = new Barrier(Parallel);
            await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait(TestContext.Current.CancellationToken);
                try
                {
                    using var worker = launcher.Start(new WorkerStart());
                    worker.Kill();
                }
                catch (SandboxStartException e)
                {
                    lock (failures)
                    {
                        failures.Add($"{e.Failure} 0x{e.OsError:X8}");
                    }
                }
            }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
        }

        Assert.Empty(failures);
    }
}
