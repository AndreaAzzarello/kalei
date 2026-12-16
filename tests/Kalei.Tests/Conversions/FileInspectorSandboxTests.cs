using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Modules;
using Kalei.Tests.Images;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 10a, criterion 2: with the real Worker in the real sandbox, a multi-page picture says "first frame only" and a picture has a preview.</summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class FileInspectorSandboxTests(SandboxFixture sandbox) : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private FileInspector Inspector() =>
        new(sandbox.Launcher(BuiltinWorkerTests.BuiltinExe), ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules), new BuiltinWorkerTests.NoLog());

    [Fact]
    public async Task Several_pages_give_the_first_frame_note_and_a_real_preview()
    {
        var path = new ImageTestKit(sandbox, _root).Pages("tiff", 20, 10, (255, 0, 0), (0, 255, 0), (0, 0, 255));

        var info = await Inspector().InspectAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(("tiff", true), (info.Format, info.FirstFrameOnly));
        Assert.Equal((20, 10, 20 * 10 * 4), (info.Preview!.Width, info.Preview.Height, info.Preview.Bgra.Length));
    }

    [Fact]
    public async Task A_single_picture_has_no_note()
    {
        var info = await Inspector().InspectAsync(ImageTestKit.Sample("png"), TestContext.Current.CancellationToken);

        Assert.False(info.FirstFrameOnly);
        Assert.NotNull(info.Preview);
    }
}
