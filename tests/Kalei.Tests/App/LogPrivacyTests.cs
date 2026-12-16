using System.Runtime.Versioning;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Logging;
using Kalei.FakeWorker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, S10: a path and a file name sent through the window's flow never reach a log.</summary>
[SupportedOSPlatform("windows")]
public sealed class LogPrivacyTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private sealed class ListLog : IKaleiLog
    {
        public List<LogEvent> Events { get; } = [];

        public void Write(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Theory]
    [InlineData("ExitBeforeFinal")]
    [InlineData("Normal")]
    [InlineData("PreviewLengthMismatch")]
    public async Task A_dropped_path_and_name_are_in_no_log_line(string behaviour)
    {
        var folder = _root.Combine("SecretClientFolder");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "private-holiday-photo.png");
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]);
        var log = new ListLog();
        var inspector = new FileInspector(TestLaunchers.For(Transport.InProcess, behaviour), FakeCatalog.Create(), log);
        using var model = new MainViewModel(inspector, Task.FromResult(new StartupResult(FakeCatalog.Create(), true, 0)), new Localizer("en"));

        await model.LoadAsync(path);

        Assert.Equal("private-holiday-photo.png", model.FileName); // the card shows the name: that is the window, not a log
        var text = string.Join("\n", log.Events.Select(e => e.ToString()));
        foreach (var secret in new[] { "SecretClientFolder", "private-holiday-photo", _root.Path, "kalei-tests" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_failed_Worker_does_log_something_so_that_the_scan_above_looks_at_real_lines()
    {
        var path = _root.Combine("x.png");
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]);
        var log = new ListLog();

        await new FileInspector(TestLaunchers.For(Transport.InProcess, "ExitBeforeFinal"), FakeCatalog.Create(), log).InspectAsync(path, TestContext.Current.CancellationToken);

        Assert.NotEmpty(log.Events);
    }
}
