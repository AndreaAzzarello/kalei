using Avalonia;
using Avalonia.Headless;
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
}
