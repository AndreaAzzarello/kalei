using System.Runtime.Versioning;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>The limit of two inspection Workers lives in the FileInspector, so the window must keep one for its whole life (ticket 13).</summary>
[SupportedOSPlatform("windows")]
public sealed class LateInspectorTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Every_inspection_goes_through_the_same_FileInspector()
    {
        var path = _root.Combine("a.png");
        await File.WriteAllBytesAsync(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0], TestContext.Current.CancellationToken);
        var created = new List<FileInspector>();
        var inspector = new Kalei.App.App.LateInspector(Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), catalog =>
        {
            var made = new FileInspector(TestLaunchers.For(Transport.InProcess, "Normal"), catalog ?? new Kalei.Core.Modules.ModuleCatalog([]), new BuiltinWorkerTests.NoLog());
            created.Add(made);
            return made;
        });

        await inspector.InspectAsync(path, TestContext.Current.CancellationToken);
        await inspector.InspectAsync(path, TestContext.Current.CancellationToken);
        await inspector.InspectAsync(path, TestContext.Current.CancellationToken);

        Assert.Single(created);
    }
}
