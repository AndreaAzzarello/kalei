using System.Runtime.Versioning;
using Kalei.Core.Ipc;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>The images engine inside the real sandbox: libvips must load and read from an inherited handle (ticket 09a, smoke test).</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class ImagesWorkerSandboxTests(SandboxFixture sandbox) : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Probe_in_the_real_sandbox_reads_the_size_of_a_PNG_with_libvips()
    {
        var png = PngEncoder.Write(_root.Combine("a.png"), 5, 3);
        using var source = File.OpenHandle(png, FileMode.Open, FileAccess.Read, FileShare.Read);
        var session = new WorkerSession(sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), new BuiltinWorkerTests.BuiltinCatalog(),
            new BuiltinWorkerTests.NoLog(), WatchdogTimes.Default);

        var outcome = await session.RunAsync(
            new ProbeMessage { Source = (int)source.DangerousGetHandle(), Candidate = "png" },
            new RequestOptions { Timeout = TimeSpan.FromSeconds(30), Handles = [source] },
            null,
            TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded, $"{outcome.Error} {outcome.Reason}");
        var result = Assert.IsType<ProbeResultMessage>(outcome.Answer);
        Assert.Equal("png", result.Format);
        Assert.Equal(5, result.Properties.Width);
        Assert.Equal(3, result.Properties.Height);
    }
}
