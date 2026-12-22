using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Kalei.App;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 9 on the real window: the start-up work begins after the first frames, never holds the UI thread, and a dropped file waits for it.</summary>
public sealed class StartupOnWindowTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private sealed class CountingInspector : IFileInspector
    {
        public SourceStamp? Stamp(string path) => null;

        public int Calls;

        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new InspectedFile { Name = "a.png", Format = "png", Category = "image", Length = 12 });
        }
    }

    [Fact]
    public Task The_recovery_starts_after_the_frames_runs_off_the_UI_thread_and_a_drop_waits_for_it() => HeadlessApp.RunAsync(async () =>
    {
        var journalFolder = _root.Combine("data", "journal");
        var output = _root.Combine("out");
        Directory.CreateDirectory(journalFolder);
        Directory.CreateDirectory(output);
        var id = Guid.NewGuid();
        File.WriteAllText(Path.Combine(journalFolder, $"{id:N}.entry"), output);
        var orphan = Path.Combine(output, ConversionJournal.TempName(id));
        File.WriteAllText(orphan, "partial");

        using var loaderStarted = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var ready = new TaskCompletionSource<StartupResult>();
        var inspector = new CountingInspector();
        var model = new MainViewModel(inspector, ready.Task, new Localizer("en"));
        AppStartup? startup = null;
        var window = new MainWindow(model, () => false, () =>
        {
            startup = new AppStartup(new ConversionJournal(journalFolder), () =>
            {
                loaderStarted.Set();
                gate.Wait(TimeSpan.FromSeconds(30)); // a broken build must not hang the run
                return WindowFixture.Catalog;
            }, () => true);
            _ = startup.Ready.ContinueWith(t => ready.TrySetResult(t.Result), TaskScheduler.Default);
        }, new Localizer("en"), ready.Task);

        Assert.Null(startup); // nothing started before the window is shown
        window.Show();
        for (var i = 0; i < 1500 && !loaderStarted.IsSet; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(loaderStarted.IsSet, "the start-up work never began after the frames");

        // The work is running and waits for the gate: the UI thread is free, and a drop is held back until it is done.
        var ran = false;
        Dispatcher.UIThread.Post(() => ran = true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(ran);
        var load = model.LoadAsync(Path.Combine(_root.Combine("out"), "a.png"));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(0, inspector.Calls);
        Assert.False(File.Exists(orphan)); // the recovery (first step of the work) is already done, though the UI never waited for it

        gate.Set();
        await startup!.Ready;
        await load;

        Assert.False(File.Exists(orphan));
        Assert.Empty(Directory.GetFiles(journalFolder));
        Assert.Equal(1, inspector.Calls);
        window.Close();
    });
}
