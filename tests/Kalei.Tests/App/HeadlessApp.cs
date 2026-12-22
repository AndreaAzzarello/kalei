using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>The App of ticket 10a on Avalonia's headless platform with the real renderer (Skia), so layout is the real layout and a frame can be captured.</summary>
public static class HeadlessApp
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Kalei.App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Runs <paramref name="work"/> on the UI thread of the headless session.</summary>
    public static Task<T> RunAsync<T>(Func<Task<T>> work) => Session.Value.Dispatch(work, TestContext.Current.CancellationToken);

    public static Task RunAsync(Func<Task> work) => Session.Value.Dispatch(async () =>
    {
        await work();
        return 0;
    }, TestContext.Current.CancellationToken);

    /// <summary>
    /// Lets the window settle: dispatcher jobs, layout and a rendered frame, until nothing is left to do. Call it before any DIRECT hit test
    /// (<c>InputHitTest</c>, <c>GetVisualAt</c>): they read what the compositor drew in the last frame, not the layout, so after a change of layout
    /// (a scroll, the focus bringing a control into view) they answer for the old positions until a frame has been rendered. How soon a frame comes
    /// depends on the machine, which made the ring click test fail on a loaded CI runner (#79). The input helpers (<c>MouseDown</c>, <c>DragDrop</c>)
    /// already do this by themselves. Fails if the window does not settle in 10 rounds (something keeps invalidating it).
    /// </summary>
    public static void Settle(Window window)
    {
        for (var round = 0; round < 10; round++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (!Dispatcher.UIThread.HasJobsWithPriority(DispatcherPriority.Background))
            {
                return;
            }
        }

        Assert.Fail("The window did not settle in 10 rounds of jobs, layout and rendering.");
    }
}
