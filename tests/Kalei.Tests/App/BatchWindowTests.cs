using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Tests.Platform;
#pragma warning disable CS0618 // the encoder options overload is not needed for a plain PNG
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 14b on the real window: the list, the edge, the focus, the words for a screen reader, closing.</summary>
public sealed class BatchWindowTests : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60);

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private string[] Pictures(int count)
    {
        var bytes = File.ReadAllBytes(Samples.Path("png/valid.png"));
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            var path = _root.Combine($"{i:00000}.png");
            File.WriteAllBytes(path, bytes);
            return path;
        })];
    }

    private static Color Edge(Window window) => ((ISolidColorBrush)Named<Border>(window, "EdgeBorder").BorderBrush!).Color;

    private static Color Brush(string key) => ((SolidColorBrush)Application.Current!.Resources[key]!).Color;

    private static BatchViewModelTests.Converter FailsOn(string name) => new((path, _) => Task.FromResult(Path.GetFileName(path) == name
        ? new ConversionResult { Error = ErrorCode.Corrupt }
        : new ConversionResult { OutputPath = path + ".webp" }));

    [Fact]
    public Task Ten_thousand_rows_make_only_the_controls_on_screen() => HeadlessApp.RunAsync(async () =>
    {
        _ = Pictures(10_000);
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null);
        await model.LoadBatchAsync([_root.Path]);
        HeadlessApp.Settle(window);
        var list = Named<ListBox>(window, "BatchList");

        Assert.Equal(10_000, list.ItemCount);
        Assert.InRange(list.GetVisualDescendants().OfType<ListBoxItem>().Count(), 1, 40);

        list.ScrollIntoView(9_999);
        HeadlessApp.Settle(window);
        Assert.InRange(list.GetVisualDescendants().OfType<ListBoxItem>().Count(), 1, 40);
        window.Close();
    });

    [Fact]
    public Task A_screen_reader_hears_each_row_with_its_status_and_reason_and_the_summary_once() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null, converter: FailsOn("00001.png"));
        await model.LoadBatchAsync(Pictures(2));
        HeadlessApp.Settle(window);
        var announcer = Named<TextBlock>(window, "PoliteAnnouncer");
        Assert.Equal("Files: 2", announcer.Text);

        await model.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        HeadlessApp.Settle(window);

        var names = Named<ListBox>(window, "BatchList").GetVisualDescendants().OfType<ListBoxItem>()
            .Select(i => ControlAutomationPeer.CreatePeerForElement(i).GetName()).Order().ToArray();
        Assert.Equal(["00000.png, Converted", "00001.png, Failed, The file is damaged. Try another copy. Error code E_CORRUPT"], names);
        Assert.Equal("Converted: 1. 1 failed", Named<TextBlock>(window, "AssertiveAnnouncer").Text);
        Assert.Equal("", announcer.Text ?? "");
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_end_of_a_run_shows_the_edge_the_icon_and_the_count_and_the_focus_is_on_the_next_thing(bool fails) => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null, converter: FailsOn(fails ? "00001.png" : "none"));
        await model.LoadBatchAsync(Pictures(2));
        HeadlessApp.Settle(window);
        Assert.True(Named<ListBox>(window, "TargetList").IsKeyboardFocusWithin);
        Assert.Equal(Colors.Transparent, Edge(window));

        await model.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        HeadlessApp.Settle(window);

        Assert.Equal(Brush(fails ? "ErrorBrush" : "AccentBrush"), Edge(window));
        Assert.Equal(fails, Named<Avalonia.Controls.Shapes.Path>(window, "FailedGlyph").IsEffectivelyVisible);
        Assert.Equal(!fails, Named<Avalonia.Controls.Shapes.Path>(window, "SuccessGlyph").IsEffectivelyVisible);
        Assert.Contains(fails ? "1 failed" : "Converted: 2", Named<TextBlock>(window, "SummaryLine").Text);
        Assert.True(Named<Button>(window, fails ? "RetryBatchButton" : "ShowOutputsButton").IsFocused);

        // The next action clears it: Remove, back to the Drop zone.
        Named<Button>(window, "BatchClearButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        HeadlessApp.Settle(window);
        Assert.Equal((MainState.Empty, Colors.Transparent), (model.State, Edge(window)));
        Assert.True(Named<Button>(window, "ChooseButton").IsFocused);
        Assert.True(Named<Button>(window, "ChooseBatchFolderButton").IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task The_list_is_walked_with_the_arrows_and_the_chosen_row_shows_its_whole_reason() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(480, 440, "en", null, converter: FailsOn("00001.png"));
        await model.LoadBatchAsync(Pictures(3));
        await model.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        HeadlessApp.Settle(window);
        var list = Named<ListBox>(window, "BatchList");
        // With the focus and no selection (Tab into the list), the row already shows its whole reason.
        list.ContainerFromIndex(1)!.Focus(NavigationMethod.Tab);
        HeadlessApp.Settle(window);
        Assert.Null(list.SelectedItem);
        Assert.Equal(TextWrapping.Wrap, list.ContainerFromIndex(1)!.GetVisualDescendants().OfType<TextBlock>().Last().TextWrapping);

        list.SelectedIndex = 0;
        list.ContainerFromIndex(0)!.Focus();

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        HeadlessApp.Settle(window);

        Assert.Equal(1, list.SelectedIndex);
        var reason = list.ContainerFromIndex(1)!.GetVisualDescendants().OfType<TextBlock>().Last();
        Assert.Equal(TextWrapping.Wrap, reason.TextWrapping);
        var icon = list.ContainerFromIndex(1)!.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First();
        Assert.Equal(Brush("ErrorBrush"), ((ISolidColorBrush)icon.Stroke!).Color);
        window.Close();
    });

    [Fact]
    public Task Closing_during_a_run_hides_the_window_and_closes_it_only_when_the_Conversions_have_ended() => HeadlessApp.RunAsync(async () =>
    {
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var converter = new BatchViewModelTests.Converter(async (_, _) =>
        {
            called.TrySetResult();
            await release.Task;
            return new ConversionResult { Error = ErrorCode.Cancelled };
        });
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null, converter: converter);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        await model.LoadBatchAsync(Pictures(2));
        var run = model.ConvertAsync();
        await called.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);
        Assert.False(closed.Task.IsCompleted);

        release.SetResult();
        await closed.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.False(model.IsWorking);
    });

    [Fact]
    public Task Closing_while_the_files_are_looked_for_ends_the_search_and_adds_no_row() => HeadlessApp.RunAsync(async () =>
    {
        _ = Pictures(2_000);
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        var loading = model.LoadBatchAsync([_root.Path]); // the search is on a pool thread: it cannot come back before the window is closed
        window.Close();
        Assert.True(closed);

        await loading.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.Empty(model.Rows);
    });

    [Fact]
    public Task Closing_while_a_name_clash_is_asked_closes_the_question_and_the_window() => HeadlessApp.RunAsync(async () =>
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", null, converter: new Asking(asked));
        model.AskOnClash = true;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        await model.LoadBatchAsync(Pictures(2));
        var run = model.ConvertAsync();
        await asked.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        for (var i = 0; i < 100 && window.OwnedWindows.Count == 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Single(window.OwnedWindows);

        window.Close();

        // Under the 10 seconds after which the window would give up on the Core: the question was cancelled, not waited out.
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.False(model.IsWorking);
    });

    private sealed class Asking(TaskCompletionSource asked) : IFileConverter
    {
        public async Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress,
            CancellationToken cancellationToken, ClashRule? clash = null)
        {
            asked.TrySetResult();
            try
            {
                await clash!.DecideAsync("taken.webp", outputFolder, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return new ConversionResult { Error = ErrorCode.Cancelled };
            }

            return new ConversionResult { Skipped = true };
        }
    }

    [Fact]
    public Task The_probe_writes_the_worst_gap_of_each_step_and_no_name() => HeadlessApp.RunAsync(() =>
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var file = _root.Combine("marks.jsonl");
        var probe = new GapProbe(file, clock);
        clock.Advance(TimeSpan.FromMilliseconds(16));
        probe.Tick();
        clock.Advance(TimeSpan.FromMilliseconds(240)); // blocked, and not yet ticked again
        probe.Write("loaded", 3);
        clock.Advance(TimeSpan.FromMilliseconds(16));
        probe.Write("closing", 3);

        Assert.Equal(["{\"step\":\"loaded\",\"rows\":3,\"maxGapMs\":240}", "{\"step\":\"closing\",\"rows\":3,\"maxGapMs\":16}"], File.ReadAllLines(file));
        Assert.Equal("f", StartupMarks.BatchFileFrom(["--ask-on-conflict", "--batch-marks", "f"]));
        Assert.Null(StartupMarks.BatchFileFrom(["--batch-marks"]));
        return Task.CompletedTask;
    });

    // --batch-marks on a file the user may not create (C:\ for a normal user) ended the App at the first drag or choice.
    [Fact]
    public Task A_probe_that_cannot_write_does_not_throw() => HeadlessApp.RunAsync(() =>
    {
        new GapProbe(_root.Path).Write("enter", 0);
        return Task.CompletedTask;
    });

    /// <summary>Screenshots for the owner, only when <c>KALEI_SHOTS</c> names a folder.</summary>
    [Fact]
    public Task Batch_shots() => HeadlessApp.RunAsync(async () =>
    {
        if (Environment.GetEnvironmentVariable("KALEI_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var source = _root.Combine("photos");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        foreach (var name in (string[])["beach.png", "city.png", "forest.png", Path.Combine("sub", "lake.png")])
        {
            File.Copy(Samples.Path("png/valid.png"), Path.Combine(source, name));
        }

        File.WriteAllText(Path.Combine(source, "notes.txt"), "text");
        foreach (var dark in (bool[])[false, true])
        {
            foreach (var (language, width, height) in ((string, double, double)[])[("en", 560, 640), ("it", 480, 440)])
            {
                var shots = FailsOn("city.png");
                var (window, model) = await WindowFixture.OpenAsync(width, height, language, null, dark, converter: shots);
                var prefix = Path.Combine(folder, $"14b-{(dark ? "dark" : "light")}-{language}-{width}x{height}");

                void Save(string state)
                {
                    HeadlessApp.Settle(window);
                    var target = new RenderTargetBitmap(new PixelSize((int)width, (int)height), new Vector(96, 96));
                    target.Render(window);
                    target.Save($"{prefix}-{state}.png");
                }

                Save("empty");
                await model.LoadBatchAsync([source]);
                await Task.Delay(400); // the accent fades
                Save("loaded");
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var answer = shots.Run!;
                shots.Run = async (path, token) =>
                {
                    await gate.Task;
                    return await answer(path, token);
                };
                var run = model.ConvertAsync();
                await Task.Delay(400);
                Save("converting");
                gate.SetResult();
                await run;
                Save("finished");
                window.Close();
            }
        }
    });
}
