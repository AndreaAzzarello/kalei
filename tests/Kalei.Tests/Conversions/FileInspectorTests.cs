using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 10a, criteria 1 and 2 at Core level: the Format from the header, the notice, Probe and Preview through a Worker.</summary>
[SupportedOSPlatform("windows")]
public sealed class FileInspectorTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private static FileInspector Inspector(string behaviour = "Normal") =>
        new(TestLaunchers.For(Transport.InProcess, behaviour), FakeCatalog.Create(), new BuiltinWorkerTests.NoLog());

    private string Write(string name, byte[] bytes)
    {
        var path = _root.Combine(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public async Task A_picture_gives_its_real_Format_size_and_preview()
    {
        var info = await Inspector().InspectAsync(Write("a.png", Png), TestContext.Current.CancellationToken);

        Assert.Null(info.Error);
        Assert.Equal(("a.png", "png", "image", Png.Length), (info.Name, info.Format, info.Category, (int)info.Length));
        Assert.False(info.ExtensionMismatch);
        Assert.Equal(new PreviewImage(2, 2, new byte[16]), info.Preview, (x, y) => x!.Width == y!.Width && x.Height == y.Height && x.Bgra.Length == y.Bgra.Length);
    }

    [Fact]
    public async Task A_wrong_extension_gives_the_notice_with_the_Format_the_extension_claims()
    {
        var info = await Inspector().InspectAsync(Write("a.jpg", Png), TestContext.Current.CancellationToken);

        Assert.Equal(("png", true, "jpg"), (info.Format, info.ExtensionMismatch, info.ExtensionFormat));
    }

    [Fact]
    public async Task Something_that_is_not_a_picture_is_other_and_starts_no_Worker()
    {
        var launcher = new CountingLauncher();
        var info = await new FileInspector(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog())
            .InspectAsync(Write("a.txt", "hello"u8.ToArray()), TestContext.Current.CancellationToken);

        Assert.Equal((null, "other", 0), (info.Format, info.Category, launcher.Started));
        Assert.Null(info.Preview);
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_E_SIZE_and_starts_no_Worker()
    {
        var launcher = new CountingLauncher();
        var limits = new ConversionLimits { MaxImageBytes = 8 }; // the PNG signature alone is 8 bytes: this file is over it
        var info = await new FileInspector(launcher, FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), limits)
            .InspectAsync(Write("a.png", Png), TestContext.Current.CancellationToken);

        Assert.Equal((ErrorCode.Size, 0), (info.Error, launcher.Started));
    }

    [Fact]
    public async Task A_failed_preview_is_no_preview_and_no_error()
    {
        var info = await Inspector("PreviewLengthMismatch").InspectAsync(Write("a.png", Png), TestContext.Current.CancellationToken);

        Assert.Null(info.Error);
        Assert.Equal("png", info.Format);
        Assert.Null(info.Preview);
    }

    [Fact]
    public async Task A_missing_file_is_E_IO()
    {
        var info = await Inspector().InspectAsync(_root.Combine("gone.png"), TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Io, info.Error);
    }

    private sealed class CountingLauncher : Kalei.Core.Platform.ISandboxLauncher
    {
        public int Started { get; private set; }

        public Kalei.Core.Platform.IWorkerProcess Start(Kalei.Core.Platform.WorkerStart start)
        {
            Started++;
            throw new InvalidOperationException("no Worker expected");
        }
    }
}
