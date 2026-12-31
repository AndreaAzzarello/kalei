using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Donut;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 12b on the real window (headless, real layout, the platform's own drag events): the Donut at the cursor, the edge, the release, the refusals, the ring.</summary>
public sealed class DragWindowTests
{
    private const DragDropEffects Offered = DragDropEffects.Copy | DragDropEffects.Move;
    private static readonly Point Centre = new(280, 320);

    private static string Png(string name = "holiday.png")
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-dragwin-").FullName, name);
        File.Copy(Samples.Path("png/valid.png"), path);
        return path;
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static DonutView? Donut(Window window) => window.GetVisualDescendants().OfType<DonutView>().FirstOrDefault();

    private static Color Accent() => ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color;

    private static Color Edge(Window window) => ((ISolidColorBrush)Named<Border>(window, "EdgeBorder").BorderBrush!).Color;

    private static bool OverlayShown(Window window) => Named<Canvas>(window, "DragOverlay").IsVisible;

    private static void Send(Window window, RawDragEventType type, Point at, IDataTransfer data, DragDropEffects offered = Offered)
    {
        window.DragDrop(at, type, data, offered, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    /// <summary>Opens the window, runs the body, and puts the shared accent back as it was (it is static state).</summary>
    private static async Task WithWindowAsync(Func<MainWindow, MainViewModel, WindowFixture.ManualConverter, Task> body, InspectedFile? file = null, bool animations = false,
        Task<StartupResult>? ready = null, string language = "en", bool dark = false, Task? inspectGate = null, TimeProvider? clock = null)
    {
        var accent = Accent();
        var converter = new WindowFixture.ManualConverter();
        var (window, model) = await WindowFixture.OpenAsync(560, 640, language, null, dark, animations, converter, null, ready, file ?? WindowFixture.Plain(), null, inspectGate, clock);
        try
        {
            await body(window, model, converter);
        }
        finally
        {
            converter.Answer.TrySetResult(new ConversionResult { Error = ErrorCode.Cancelled });
            window.Close();
            ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = accent;
        }
    }

    private static async Task<IDataTransfer> OneFileAsync(Window window, string path) => FakeStorage.Drag(await FakeStorage.FileAsync(window, path));

    /// <summary>Drags the file in and waits until the header is read and the Slices are in.</summary>
    private static async Task<(IDataTransfer Data, DonutView Donut)> EnterAsync(MainWindow window, string? path = null, Point? at = null)
    {
        var data = await OneFileAsync(window, path ?? Png());
        Send(window, RawDragEventType.DragEnter, at ?? Centre, data);
        await window.Reading;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (data, Donut(window)!);
    }

    /// <summary>Waits for the state the window is meant to reach, by its own change event; the 60 s is only the watchdog of a broken build.</summary>
    private static async Task StateAsync(MainViewModel model, Func<MainState, bool> wanted)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? _, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.State) && wanted(model.State))
            {
                reached.TrySetResult();
            }
        }

        model.PropertyChanged += Check;
        try
        {
            if (wanted(model.State))
            {
                return;
            }

            await reached.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        finally
        {
            model.PropertyChanged -= Check;
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static IReadOnlyList<DonutSlice> Slices(DonutView view) => [.. view.Children.OfType<DonutSlice>()];

    private static IReadOnlyList<string?> Names(DonutView view) => [.. Slices(view).Select(AutomationProperties.GetName)];

    private static Point Over(Window window, DonutView view, int slice) =>
        view.TranslatePoint(DonutViewTests.Middle(view.Face!, slice, (DonutView.Shape.InnerRadius + DonutView.Shape.OuterRadius) / 2), window)!.Value;

    private static int IndexOf(DonutView view, string name) => Slices(view).ToList().FindIndex(s => AutomationProperties.GetName(s) == "Convert to " + name);

    // ---- the opening ----

    [Fact]
    public Task The_Donut_does_not_exist_before_the_first_drag() => HeadlessApp.RunAsync(() => WithWindowAsync((window, _, _) =>
    {
        Assert.Null(Donut(window));
        Assert.False(OverlayShown(window));
        return Task.CompletedTask;
    }));

    [Fact]
    public Task Over_the_window_the_Donut_opens_at_the_cursor_with_the_Hub_alone_while_Kalei_is_not_ready_then_fills_in() => HeadlessApp.RunAsync(() =>
    {
        var ready = new TaskCompletionSource<StartupResult>();
        return WithWindowAsync(async (window, model, _) =>
        {
            Send(window, RawDragEventType.DragEnter, Centre, await OneFileAsync(window, Png()));

            var donut = Donut(window)!;
            Assert.True(OverlayShown(window));
            Assert.Empty(Slices(donut));
            Assert.Equal("Analysing…", Named<TextBlock>(window, "DragNoteText").Text);
            var middle = donut.TranslatePoint(new Point(donut.Bounds.Width / 2, donut.Bounds.Height / 2), window)!.Value;
            Assert.InRange(middle.X, 279, 281);
            Assert.InRange(middle.Y, 319, 321);
            Assert.Equal(MainState.Empty, model.State);

            ready.SetResult(new StartupResult(WindowFixture.Catalog, true, 0));
            await window.Reading;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(TargetFormats.For(WindowFixture.Catalog, "png").Select(f => "Convert to " + Localizer.FormatName(f)), Names(donut));
            Assert.False(Named<Border>(window, "DragNote").IsVisible);
        }, ready: ready.Task);
    });

    [Fact]
    public Task The_edge_and_the_accent_are_Other_until_the_header_has_decided_then_the_Category_and_both_go_back_on_Leave() => HeadlessApp.RunAsync(() =>
    {
        var ready = new TaskCompletionSource<StartupResult>();
        return WithWindowAsync(async (window, model, converter) =>
        {
            var other = Palette.Accent("other", false);
            var image = Palette.Accent("image", false);
            Assert.Equal(Colors.Transparent, Edge(window));
            var data = await OneFileAsync(window, Png("pretend.txt")); // the name says text, the content says PNG: only the content counts
            using var hold = new ManualResetEventSlim();
            var sniff = window.Sniffer;
            window.Sniffer = path =>
            {
                hold.Wait(TimeSpan.FromSeconds(60)); // the watchdog of a broken build
                return sniff(path);
            };
            Send(window, RawDragEventType.DragEnter, Centre, data);
            Assert.Equal(other, Accent()); // the header has not answered
            Assert.Equal(other, Edge(window));
            hold.Set();

            ready.SetResult(new StartupResult(WindowFixture.Catalog, true, 0));
            await window.Reading;
            Assert.Equal(image, Accent());
            Assert.Equal(image, Edge(window));

            Send(window, RawDragEventType.DragLeave, Centre, data);
            Assert.False(OverlayShown(window));
            Assert.Equal(Palette.Accent("other", false), Accent()); // nothing was loaded: the neutral accent
            Assert.Equal(Colors.Transparent, Edge(window));
            Assert.Equal(MainState.Empty, model.State);
            Assert.Null(converter.TargetFormat);
        }, ready: ready.Task);
    });

    [Fact]
    public Task A_file_named_png_that_is_not_a_picture_leaves_the_edge_Other_and_offers_no_Slice() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-dragwin-").FullName, "fake.png");
        File.WriteAllText(path, "text");
        var (_, donut) = await EnterAsync(window, path);
        Assert.Empty(Slices(donut));
        Assert.Equal(Palette.Accent("other", false), Edge(window));
        Assert.Equal("Kalei cannot convert this kind of file.", Named<TextBlock>(window, "DragNoteText").Text);
    }));

    [Fact]
    public Task A_file_that_cannot_be_read_gives_Format_unknown_and_no_crash() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var path = Png();
        var data = await OneFileAsync(window, path);
        using var lockedByAnother = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await window.Reading;
        Assert.Empty(Slices(Donut(window)!));
        Send(window, RawDragEventType.Drop, Centre, data);
        Assert.NotEqual(MainState.Converting, model.State); // the drop takes the normal way
    }));

    // ---- leaving, Esc, the churn of the platform ----

    [Fact]
    public Task Leave_closes_the_Donut_without_any_effect_and_the_loaded_card_is_untouched() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        await model.LoadAsync("C:\\samples\\file");
        var before = (model.State, model.FileName, model.SelectedTarget, model.Category);
        var accent = Accent();
        var (data, _) = await EnterAsync(window);
        Send(window, RawDragEventType.DragLeave, Centre, data);

        Assert.False(OverlayShown(window));
        Assert.Equal(before, (model.State, model.FileName, model.SelectedTarget, model.Category));
        Assert.Equal(accent, Accent());
        Assert.Null(converter.TargetFormat);
    }));

    [Fact]
    public Task Passing_from_one_element_to_another_does_not_close_or_reopen_the_Donut() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        var (data, donut) = await EnterAsync(window);
        var face = donut.Face;
        // One raw move to another element makes the platform raise Leave then Enter inside the same event (seen in the probe of step 0): no Leave may close the Donut.
        Send(window, RawDragEventType.DragOver, new Point(30, 30), data);
        Send(window, RawDragEventType.DragOver, Centre, data);
        Send(window, RawDragEventType.DragOver, new Point(520, 600), data);

        Assert.True(OverlayShown(window));
        Assert.Same(donut, Donut(window));
        Assert.Same(face, donut.Face);
        Assert.Single(window.GetVisualDescendants().OfType<DonutView>());
    }));

    [Fact]
    public Task The_Donut_stays_where_it_opened_and_the_Slice_under_the_cursor_is_the_only_hot_one() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        var (data, donut) = await EnterAsync(window);
        var webp = IndexOf(donut, "WEBP");
        Send(window, RawDragEventType.DragOver, Over(window, donut, webp), data);
        Assert.Equal(webp, donut.HotIndex);
        Assert.Equal([true], Slices(donut).Where(s => s.IsHot).Select(_ => true));
        var next = IndexOf(donut, "JPG");
        Send(window, RawDragEventType.DragOver, Over(window, donut, next), data);
        Assert.Equal(next, donut.HotIndex);
        Send(window, RawDragEventType.DragOver, new Point(4, 4), data); // far outside the ring
        Assert.Null(donut.HotIndex);
        var middle = donut.TranslatePoint(new Point(donut.Bounds.Width / 2, donut.Bounds.Height / 2), window)!.Value;
        Assert.InRange(middle.X, 279, 281); // the ring did not follow the cursor
    }));

    // ---- the release ----

    [Fact]
    public Task Release_on_a_Slice_starts_the_Conversion_to_that_Format_with_no_other_window_and_the_ring_cancels_it() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var (data, donut) = await EnterAsync(window);
        var at = Over(window, donut, IndexOf(donut, "JPG"));
        Send(window, RawDragEventType.DragOver, at, data);
        Send(window, RawDragEventType.Drop, at, data);
        await converter.Called;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal("jpg", converter.TargetFormat);
        Assert.Equal(MainState.Converting, model.State);
        Assert.False(OverlayShown(window));
        var ring = Named<Button>(window, "CancelRing");
        Assert.True(ring.IsEffectivelyVisible);
        Assert.False(ring.Focusable);
        Assert.False(ring.IsTabStop);
        Assert.Equal("Cancel conversion", AutomationProperties.GetName(ring));
        var centre = ring.TranslatePoint(new Point(24, 24), window)!.Value;
        Assert.InRange(Math.Abs(centre.X - at.X), 0, 24.5); // at the point of the release (held inside the window)

        var invoke = ControlAutomationPeer.CreatePeerForElement(ring).GetProvider<IInvokeProvider>()!;
        invoke.Invoke();
        Assert.True(converter.Token.IsCancellationRequested);
        Assert.Equal(MainState.Cancelling, model.State);
        Assert.False(ring.IsEffectivelyEnabled); // like the Cancel button
        Assert.False(Named<Button>(window, "CancelButton").IsEffectivelyEnabled);

        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
    }));

    [Fact]
    public Task Release_on_a_Slice_in_ask_mode_asks_before_any_Worker_and_the_ring_stays_hidden_while_the_dialog_is_open() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        model.AskOnClash = true;
        var (data, donut) = await EnterAsync(window);
        var at = Over(window, donut, IndexOf(donut, "JPG"));
        Send(window, RawDragEventType.DragOver, at, data);
        Send(window, RawDragEventType.Drop, at, data);
        await converter.Called;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var ring = Named<Button>(window, "CancelRing");
        Assert.NotNull(converter.Clash);
        Assert.True(ring.IsEffectivelyVisible); // converting, the question not asked yet

        var asking = Task.Run(() => converter.Clash!.DecideAsync("holiday.jpg", "C:\\Pictures", converter.Token), TestContext.Current.CancellationToken);
        NameClashDialog? dialog = null;
        for (var i = 0; i < 6000 && dialog is null; i++)
        {
            Dispatcher.UIThread.RunJobs();
            dialog = window.OwnedWindows.OfType<NameClashDialog>().FirstOrDefault(d => d.IsVisible);
            if (dialog is null)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }

        Assert.NotNull(dialog);
        window.UpdateLayout();
        Assert.False(ring.IsEffectivelyVisible);
        Assert.Equal(MainState.Converting, model.State);

        Named<Button>(dialog, "SkipButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ClashAnswer.Skip, await asking.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        converter.Answer.SetResult(new ConversionResult { Skipped = true });
        await StateAsync(model, s => s == MainState.TargetChosen);
        window.UpdateLayout();

        Assert.False(ring.IsEffectivelyVisible);
        Assert.Equal("Nothing converted: holiday.jpg already exists.", model.OutputNote);
    }));

    [Fact]
    public Task A_click_on_the_ring_cancels_and_a_click_anywhere_else_goes_through_to_the_window_buttons() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var (data, donut) = await EnterAsync(window, at: new Point(280, 420));
        var at = Over(window, donut, IndexOf(donut, "WEBP"));
        Send(window, RawDragEventType.Drop, at, data);
        await converter.Called;

        var ring = Named<Button>(window, "CancelRing");
        var overlay = Named<Canvas>(window, "DragOverlay");
        Assert.False(overlay.IsHitTestVisible);
        var cancel = Named<Button>(window, "CancelButton");
        HeadlessApp.Settle(window); // the focus brings Cancel into view (the scroll area moves); InputHitTest answers for the last drawn frame, so draw one

        var onButton = cancel.TranslatePoint(new Point(cancel.Bounds.Width / 2, cancel.Bounds.Height / 2), window)!.Value;
        var hit = (Visual)window.InputHitTest(onButton)!;
        Assert.True(cancel.IsEffectivelyVisible && cancel.Bounds.Width > 0, $"Cancel: visible={cancel.IsEffectivelyVisible} bounds={cancel.Bounds} state={model.State} window={window.Bounds}");
        Assert.True(hit.GetSelfAndVisualAncestors().Contains(cancel), $"hit {hit.GetType().Name} at {onButton} bounds of Cancel {cancel.Bounds}, ring {Named<Button>(window, "CancelRing").Bounds}");
        Assert.DoesNotContain(ring, hit.GetSelfAndVisualAncestors());

        var onRing = ring.TranslatePoint(new Point(24, 24), window)!.Value;
        window.MouseDown(onRing, MouseButton.Left);
        window.MouseUp(onRing, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(converter.Token.IsCancellationRequested);
        Assert.Equal(MainState.Cancelling, model.State);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
    }));

    [Fact]
    public Task The_ring_is_gone_when_the_Conversion_ends_and_the_Done_state_follows() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var (data, donut) = await EnterAsync(window);
        Send(window, RawDragEventType.Drop, Over(window, donut, IndexOf(donut, "WEBP")), data);
        await converter.Called;
        var output = Path.Combine(Directory.CreateTempSubdirectory("kalei-dragwin-").FullName, "holiday.webp");
        File.WriteAllBytes(output, new byte[100]);
        converter.Answer.SetResult(new ConversionResult { OutputPath = output });
        await StateAsync(model, s => s == MainState.Done);

        Assert.Equal(MainState.Done, model.State);
        Assert.False(Named<Button>(window, "CancelRing").IsVisible);
    }));

    [Theory]
    [InlineData("hub")]
    [InlineData("outside")]
    public Task Release_outside_the_Slices_is_the_normal_drop(string where) => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var (data, donut) = await EnterAsync(window);
        var at = where == "hub" ? donut.TranslatePoint(new Point(122.5, 122.5), window)!.Value : new Point(6, 6);
        Send(window, RawDragEventType.DragOver, at, data);
        Assert.Null(donut.HotIndex);
        Send(window, RawDragEventType.Drop, at, data);
        await StateAsync(model, s => s != MainState.Empty);

        Assert.Equal(MainState.TargetChosen, model.State); // the card, with the preselected target
        Assert.Null(converter.TargetFormat);
        Assert.False(OverlayShown(window));
        Assert.False(Named<Button>(window, "CancelRing").IsVisible);
    }));

    [Fact]
    public Task A_drop_does_not_flash_the_old_accent_between_the_drag_and_the_new_card() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var (data, _) = await EnterAsync(window);
        List<Color> seen = [];
        var brush = (SolidColorBrush)Application.Current!.Resources["AccentBrush"]!;
        brush.PropertyChanged += (_, e) =>
        {
            if (e.Property == SolidColorBrush.ColorProperty)
            {
                seen.Add(brush.Color);
            }
        };
        Send(window, RawDragEventType.Drop, new Point(6, 6), data);
        await StateAsync(model, s => s != MainState.Empty);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(Palette.Accent("other", false), seen);
        Assert.Equal(Palette.Accent("image", false), Accent());
    }));

    [Fact]
    public Task A_load_that_ends_during_a_new_drag_leaves_the_edge_and_the_accent_of_the_drag_alone() => HeadlessApp.RunAsync(() =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return WithWindowAsync(async (window, model, _) =>
        {
            var (first, _) = await EnterAsync(window);
            Send(window, RawDragEventType.Drop, new Point(6, 6), first); // file A: its load waits at the gate
            var (second, _) = await EnterAsync(window); // file B is over the window while A is still loading
            var image = Palette.Accent("image", false);
            Assert.Equal(image, Edge(window));

            gate.SetResult();
            await StateAsync(model, s => s != MainState.Empty); // A's card arrives under the drag
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(image, Edge(window));
            Assert.Equal(image, Accent());

            Send(window, RawDragEventType.DragLeave, Centre, second);
            Assert.Equal(image, Accent()); // the card's own Category, now that the drag is over
            Assert.Equal(Colors.Transparent, Edge(window));
        }, inspectGate: gate.Task);
    });

    [Fact]
    public Task A_release_on_a_Slice_does_not_wait_for_the_debounce_of_a_load_in_progress() => HeadlessApp.RunAsync(() =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(); // never moved: a drop that waited for the debounce would wait for ever
        return WithWindowAsync(async (window, model, converter) =>
        {
            var (first, _) = await EnterAsync(window);
            Send(window, RawDragEventType.Drop, new Point(6, 6), first); // file A: its load waits at the gate
            var (second, donut) = await EnterAsync(window);

            Send(window, RawDragEventType.Drop, Over(window, donut, IndexOf(donut, "WEBP")), second); // file B, released on a Slice, while A is still being read
            gate.SetResult();
            await converter.Called; // 60 s watchdog inside

            Assert.Equal("webp", converter.TargetFormat);
        }, inspectGate: gate.Task, clock: clock);
    });

    [Fact]
    public Task If_the_file_is_not_what_the_Slices_were_made_for_the_release_only_loads_it() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var (data, donut) = await EnterAsync(window); // the header said PNG, the inspector will say GIF
        Send(window, RawDragEventType.Drop, Over(window, donut, IndexOf(donut, "WEBP")), data);
        await StateAsync(model, s => s != MainState.Empty);

        Assert.NotEqual(MainState.Converting, model.State);
        Assert.Null(converter.TargetFormat);
    }, file: WindowFixture.Worst("en")));

    [Fact]
    public Task A_file_that_goes_missing_between_Enter_and_Drop_gives_the_card_with_its_message_and_no_Conversion() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var path = Png();
        var (data, donut) = await EnterAsync(window, path);
        File.Delete(path);
        Send(window, RawDragEventType.Drop, Over(window, donut, IndexOf(donut, "WEBP")), data);
        await StateAsync(model, s => s != MainState.Empty);

        Assert.Null(converter.TargetFormat);
        Assert.NotEqual(MainState.Converting, model.State);
        Assert.NotNull(model.Message);
    }, file: new InspectedFile { Name = "holiday.png", Error = ErrorCode.Io }));

    // ---- what is not taken ----

    [Fact]
    public Task A_shortcut_shows_the_reason_opens_no_Donut_and_says_it_again_in_the_window_at_the_end() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var shortcut = await OneFileAsync(window, Png("a.lnk"));
        Send(window, RawDragEventType.DragEnter, Centre, shortcut);
        Assert.Null(Donut(window));
        Assert.True(OverlayShown(window));
        Assert.Equal("This is a shortcut. Drop the file itself.", Named<TextBlock>(window, "DragNoteText").Text);
        Assert.Null(model.DropMessage); // the window says it only when the drag ends

        Send(window, RawDragEventType.Drop, Centre, shortcut);
        Assert.Equal("This is a shortcut. Drop the file itself.", model.DropMessage);
        Assert.Equal(MainState.Empty, model.State);
        Assert.False(OverlayShown(window));
        Assert.Equal("This is a shortcut. Drop the file itself.", Named<TextBlock>(window, "RefusalAnnouncer").Text);
        Assert.Equal(Colors.Transparent, Edge(window));

        Send(window, RawDragEventType.DragEnter, Centre, shortcut);
        Assert.Null(model.DropMessage); // gone at the next drag
        Send(window, RawDragEventType.DragLeave, Centre, shortcut); // Esc or out of the window ends a refused drag with the message too
        Assert.Equal("This is a shortcut. Drop the file itself.", model.DropMessage);
        Assert.Null(converter.TargetFormat);
    }));

    [Fact]
    public Task Several_files_and_a_folder_are_taken_without_a_Donut_and_open_the_Batch() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var folder = Path.GetDirectoryName(Png("inside.png"))!;
        var data = FakeStorage.Drag(await FakeStorage.FileAsync(window, Png()), await FakeStorage.FolderAsync(window, folder));
        List<DragDropEffects> seen = [];
        DragDrop.AddDropHandler(window, (_, e) => seen.Add(e.DragEffects));
        Send(window, RawDragEventType.DragEnter, Centre, data);
        Assert.Null(Donut(window));
        Assert.False(OverlayShown(window));
        Assert.Equal(Accent(), Edge(window));

        Send(window, RawDragEventType.Drop, Centre, data);
        Assert.Equal(Colors.Transparent, Edge(window)); // the drag look goes at once, not when the files have been found
        await StateAsync(model, s => s == MainState.TargetChosen);

        Assert.True(model.IsBatch);
        Assert.Equal(2, model.Rows.Count);
        Assert.Equal([DragDropEffects.Copy], seen);
        Assert.Equal(Colors.Transparent, Edge(window));
    }));

    [Fact]
    public Task A_refusal_over_a_loaded_card_leaves_the_card_and_shows_above_it_until_the_state_changes() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        await model.LoadAsync("C:\\samples\\file");
        var chosen = model.SelectedTarget;
        var data = await OneFileAsync(window, Png("a.lnk"));
        Send(window, RawDragEventType.DragEnter, Centre, data);
        Send(window, RawDragEventType.Drop, Centre, data);

        var line = Named<TextBlock>(window, "RefusalLine");
        Assert.True(line.IsVisible);
        Assert.Equal("This is a shortcut. Drop the file itself.", line.Text);
        Assert.Equal((MainState.TargetChosen, chosen), (model.State, model.SelectedTarget));

        model.Remove(); // the state changes
        Dispatcher.UIThread.RunJobs();
        Assert.Null(model.DropMessage);
        Assert.False(line.IsVisible);
    }));

    [Fact]
    public Task Text_and_a_file_that_is_not_there_for_real_are_ignored_with_no_message() => HeadlessApp.RunAsync(() => WithWindowAsync((window, model, _) =>
    {
        var text = FakeStorage.Text("https://example.com/a.png");
        Send(window, RawDragEventType.DragEnter, Centre, text);
        Send(window, RawDragEventType.Drop, Centre, text);
        Assert.Null(Donut(window));
        Assert.False(OverlayShown(window));
        Assert.Null(model.DropMessage);
        Assert.Equal(MainState.Empty, model.State);
        return Task.CompletedTask;
    }));

    [Fact]
    public Task A_drag_while_a_Conversion_runs_is_refused_and_nothing_changes() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        await model.LoadAsync("C:\\samples\\file");
        var running = model.ConvertAsync();
        await converter.Called;
        var data = await OneFileAsync(window, Png());
        Send(window, RawDragEventType.DragEnter, Centre, data);
        Assert.Null(Donut(window));
        Assert.Equal("Wait for the conversion to finish.", Named<TextBlock>(window, "DragNoteText").Text);
        Send(window, RawDragEventType.Drop, Centre, data);
        Assert.Equal("Wait for the conversion to finish.", model.DropMessage);
        Assert.Equal(MainState.Converting, model.State);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await running;
    }));

    [Theory]
    [InlineData(MainState.Done)]
    [InlineData(MainState.Error)]
    public Task A_drag_over_Done_or_Error_is_taken_and_the_new_file_replaces_the_result(MainState state) => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        await model.LoadAsync("C:\\samples\\file");
        var running = model.ConvertAsync();
        await converter.Called;
        var output = Path.Combine(Directory.CreateTempSubdirectory("kalei-dragwin-").FullName, "holiday.webp");
        File.WriteAllBytes(output, new byte[100]);
        converter.Answer.SetResult(state == MainState.Done ? new ConversionResult { OutputPath = output } : new ConversionResult { Error = ErrorCode.Corrupt });
        await running;
        Assert.Equal(state, model.State);

        var (data, donut) = await EnterAsync(window);
        Assert.NotEmpty(Slices(donut));
        Send(window, RawDragEventType.Drop, new Point(6, 6), data);
        await StateAsync(model, s => s != state);

        Assert.Equal(MainState.TargetChosen, model.State);
    }));

    // ---- a Batch of loose files (ticket 14b) ----

    private static bool DonutShown(Window window) => Donut(window) is { IsEffectivelyVisible: true };

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 6000 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(done());
    }

    private static async Task<IDataTransfer> FilesAsync(Window window, params string[] paths)
    {
        List<Avalonia.Platform.Storage.IStorageItem> items = [];
        foreach (var path in paths)
        {
            items.Add(await FakeStorage.FileAsync(window, path));
        }

        return FakeStorage.Drag([.. items]);
    }

    private static string Jpg()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-dragwin-").FullName, "beach.jpg");
        File.Copy(Samples.Path("jpg/valid.jpg"), path);
        return path;
    }

    /// <summary>Holds the search for the files of a Batch drag until the gate opens, and keeps what each one was given and gave.</summary>
    private sealed class Held
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<CancellationToken> Tokens { get; } = [];

        public List<BatchFound?> Found { get; } = [];

        public Held(MainWindow window, bool open = false, Func<BatchFound, BatchFound>? change = null)
        {
            if (open)
            {
                Gate.SetResult();
            }

            var search = window.Searcher;
            window.Searcher = async (model, paths, token) =>
            {
                Tokens.Add(token);
                await Gate.Task;
                var found = await search(model, paths, CancellationToken.None); // it ends even if the drag has gone: the window must drop the answer
                if (found is not null && change is not null)
                {
                    found = change(found);
                }

                Found.Add(found);
                return found;
            };
        }
    }

    [Fact]
    public Task Several_loose_files_open_the_Donut_at_the_cursor_with_the_Formats_of_the_list() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var held = new Held(window);
        var data = await FilesAsync(window, Png(), Jpg());
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await UntilAsync(() => held.Tokens.Count == 1);
        Assert.False(DonutShown(window));
        Assert.Equal("Analysing…", Named<TextBlock>(window, "DragNoteText").Text);

        held.Gate.SetResult();
        await window.Reading;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var donut = Donut(window)!;
        Assert.True(donut.IsEffectivelyVisible);
        Assert.False(Named<Border>(window, "DragNote").IsVisible);
        Assert.Equal(Palette.Accent("image", false), Edge(window));
        var middle = donut.TranslatePoint(new Point(donut.Bounds.Width / 2, donut.Bounds.Height / 2), window)!.Value;
        Assert.InRange(middle.X, 279, 281);
        var offered = Names(donut);

        Send(window, RawDragEventType.Drop, new Point(6, 6), data);
        await StateAsync(model, s => s == MainState.TargetChosen);
        Assert.Equal(model.Targets.Select(t => "Convert to " + t.Label), offered); // the keyboard way has the same Formats
        Assert.Same(held.Found.Single()!.Rows, model.Rows); // one search: the drop uses what the drag found
    }));

    [Fact]
    public Task Release_on_a_Slice_loads_the_Batch_and_converts_it_and_the_ring_cancels_all() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var held = new Held(window, open: true);
        var data = await FilesAsync(window, Png(), Jpg());
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await window.Reading;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var donut = Donut(window)!;
        List<Color> seen = [];
        var brush = (SolidColorBrush)Application.Current!.Resources["AccentBrush"]!;
        brush.PropertyChanged += (_, e) =>
        {
            if (e.Property == SolidColorBrush.ColorProperty)
            {
                seen.Add(brush.Color);
            }
        };

        var at = Over(window, donut, IndexOf(donut, "TIFF"));
        Send(window, RawDragEventType.Drop, at, data);
        await converter.Called;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal("tiff", converter.TargetFormat);
        Assert.Same(held.Found.Single()!.Rows, model.Rows);
        Assert.DoesNotContain(Palette.Accent("other", false), seen); // no flash between the drag and the Batch
        Assert.False(DonutShown(window));
        var ring = Named<Button>(window, "CancelRing");
        Assert.True(ring.IsEffectivelyVisible);
        Assert.Equal("Cancel all", AutomationProperties.GetName(ring));
        ControlAutomationPeer.CreatePeerForElement(ring).GetProvider<IInvokeProvider>()!.Invoke();
        Assert.True(converter.Token.IsCancellationRequested);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await StateAsync(model, s => s == MainState.TargetChosen);
    }));

    [Fact]
    public Task A_release_before_the_search_ends_is_the_normal_drop() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        var held = new Held(window);
        var data = await FilesAsync(window, Png(), Jpg());
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await UntilAsync(() => held.Tokens.Count == 1);
        Send(window, RawDragEventType.Drop, Centre, data);
        held.Gate.SetResult();
        await window.Reading;
        await StateAsync(model, s => s == MainState.TargetChosen);
        Dispatcher.UIThread.RunJobs();

        Assert.False(DonutShown(window));
        Assert.False(OverlayShown(window));
        Assert.Null(converter.TargetFormat);
        Assert.Same(held.Found.Single()!.Rows, model.Rows);
        Assert.False(held.Tokens[0].IsCancellationRequested);
    }));

    [Fact]
    public Task Leaving_and_coming_back_ends_each_old_search_and_a_late_answer_changes_nothing() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var held = new Held(window);
        var data = await FilesAsync(window, Png(), Jpg());
        List<Task> readings = [];
        for (var i = 1; i <= 3; i++)
        {
            Send(window, RawDragEventType.DragEnter, Centre, data);
            var n = i;
            await UntilAsync(() => held.Tokens.Count == n);
            Send(window, RawDragEventType.DragOver, new Point(30, 30), data); // from one element to another: the same search
            Assert.Equal(n, held.Tokens.Count);
            readings.Add(window.Reading);
            Send(window, RawDragEventType.DragLeave, Centre, data);
        }

        Assert.All(held.Tokens, t => Assert.True(t.IsCancellationRequested));
        held.Gate.SetResult();
        await Task.WhenAll(readings);
        Dispatcher.UIThread.RunJobs();

        Assert.False(DonutShown(window));
        Assert.False(OverlayShown(window));
        Assert.False(Named<Border>(window, "DragNote").IsVisible);
        Assert.Equal(Colors.Transparent, Edge(window));
        Assert.Equal(MainState.Empty, model.State);
    }));

    [Theory]
    [InlineData("refused")]
    [InlineData("closed")]
    public Task A_search_that_ends_after_a_refused_drop_or_the_close_is_dropped(string how) => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var held = new Held(window);
        var data = await FilesAsync(window, Png(), Jpg());
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await UntilAsync(() => held.Tokens.Count == 1);
        if (how == "closed")
        {
            window.Close();
        }
        else
        {
            Send(window, RawDragEventType.Drop, Centre, data, DragDropEffects.Move);
        }

        Assert.True(held.Tokens[0].IsCancellationRequested);
        held.Gate.SetResult();
        await window.Reading;
        Dispatcher.UIThread.RunJobs();

        Assert.False(OverlayShown(window));
        Assert.Equal(MainState.Empty, model.State);
        Assert.Empty(model.Rows);
    }));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public Task A_file_kept_only_in_the_cloud_gives_no_Donut_and_is_not_read_before_the_drop(int files) => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var cloud = Png("cloud.png");
        File.SetAttributes(cloud, FileAttributes.Offline);
        var held = new Held(window, open: true);
        var sniffed = 0;
        window.Sniffer = _ =>
        {
            sniffed++;
            return null;
        };
        var data = await FilesAsync(window, files == 1 ? [cloud] : [Png(), cloud]);
        Send(window, RawDragEventType.DragEnter, Centre, data);
        await window.Reading;
        Dispatcher.UIThread.RunJobs();

        Assert.False(DonutShown(window));
        Assert.Equal((0, 0), (sniffed, held.Tokens.Count));
        Send(window, RawDragEventType.Drop, Centre, data);
        await StateAsync(model, s => s != MainState.Empty);
        Assert.Equal(files == 2, model.IsBatch);
        if (files == 2)
        {
            await UntilAsync(() => model.Rows.Count == 2);
        }
    }));

    [Fact]
    public Task Above_the_Batch_limit_nothing_is_searched_in_the_air_and_the_drop_says_why() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, _) =>
    {
        var folder = Directory.CreateTempSubdirectory("kalei-dragwin-").FullName;
        var paths = Enumerable.Range(0, 10_001).Select(i => Path.Combine(folder, $"{i:00000}.png")).ToArray();
        foreach (var path in paths)
        {
            File.WriteAllBytes(path, []);
        }

        var held = new Held(window, open: true);
        var data = await FilesAsync(window, paths);
        Send(window, RawDragEventType.DragEnter, Centre, data);
        Assert.False(DonutShown(window));
        Assert.Empty(held.Tokens);
        Send(window, RawDragEventType.Drop, Centre, data);
        await UntilAsync(() => model.DropMessage is not null);
        Assert.Equal("Too many files (limit 10000). Nothing was converted.", model.DropMessage);
        Directory.Delete(folder, recursive: true);
    }));

    [Theory]
    [InlineData("nothing", "None of these files can be converted.")]
    [InlineData("nocommon", "These files have no format in common. Convert them in separate groups.")]
    public Task With_nothing_to_offer_the_Donut_does_not_open_and_the_note_says_why(string why, string note) => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        var held = new Held(window, open: true, change: why == "nocommon" ? f => f with { Offer = [] } : null);
        var paths = why == "nocommon" ? new[] { Png(), Jpg() } : [Png("a.txt"), Png("b.txt")];
        if (why == "nothing")
        {
            foreach (var path in paths)
            {
                File.WriteAllText(path, "text");
            }
        }

        Send(window, RawDragEventType.DragEnter, Centre, await FilesAsync(window, paths));
        await window.Reading;
        Dispatcher.UIThread.RunJobs();

        Assert.False(DonutShown(window));
        Assert.Equal(note, Named<TextBlock>(window, "DragNoteText").Text);
        Assert.True(Named<Border>(window, "DragNote").IsVisible);
        Assert.Single(held.Tokens);
    }));

    [Fact]
    public Task A_drag_of_several_files_during_a_Conversion_searches_nothing() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, model, converter) =>
    {
        await model.LoadAsync("C:\\samples\\file");
        var running = model.ConvertAsync();
        await converter.Called;
        var held = new Held(window, open: true);
        Send(window, RawDragEventType.DragEnter, Centre, await FilesAsync(window, Png(), Jpg()));
        await window.Reading;

        Assert.Empty(held.Tokens);
        Assert.False(DonutShown(window));
        Assert.Equal("Wait for the conversion to finish.", Named<TextBlock>(window, "DragNoteText").Text);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await running;
    }));

    [Fact]
    public Task The_Donut_of_an_earlier_drag_is_not_shown_again_under_a_note() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        var (data, _) = await EnterAsync(window);
        Send(window, RawDragEventType.DragLeave, Centre, data);
        Send(window, RawDragEventType.DragEnter, Centre, await OneFileAsync(window, Png("a.lnk")));
        Assert.True(OverlayShown(window));
        Assert.False(DonutShown(window));
    }));

    // ---- effect, motion ----

    [Fact]
    public Task The_effect_is_always_Copy_never_Move_and_None_for_a_refused_drag() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        List<DragDropEffects> seen = [];
        DragDrop.AddDragOverHandler(window, (_, e) => seen.Add(e.DragEffects));
        DragDrop.AddDropHandler(window, (_, e) => seen.Add(e.DragEffects));
        var path = Png();
        var before = (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))), File.GetLastWriteTimeUtc(path));
        var (data, donut) = await EnterAsync(window, path);
        Send(window, RawDragEventType.DragOver, Over(window, donut, 0), data);
        Send(window, RawDragEventType.Drop, new Point(6, 6), data);
        Assert.Equal(before, (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))), File.GetLastWriteTimeUtc(path))); // the drop leaves the Source as it was (S4)
        Assert.All(seen, effect => Assert.Equal(DragDropEffects.Copy, effect));
        Assert.NotEmpty(seen);

        seen.Clear();
        var moveOnly = await OneFileAsync(window, Png());
        Send(window, RawDragEventType.DragEnter, Centre, moveOnly, DragDropEffects.Move);
        Send(window, RawDragEventType.DragOver, Centre, moveOnly, DragDropEffects.Move);
        Assert.NotEmpty(seen);
        Assert.All(seen, effect => Assert.Equal(DragDropEffects.None, effect));
    }));

    [Fact]
    public Task With_Reduce_animations_on_the_Donut_is_whole_in_the_same_frame() => HeadlessApp.RunAsync(() => WithWindowAsync(async (window, _, _) =>
    {
        Send(window, RawDragEventType.DragEnter, Centre, await OneFileAsync(window, Png()));
        var donut = Donut(window)!;
        Assert.Equal(1, donut.Opacity);
        Assert.Equal(1, ((ScaleTransform)donut.RenderTransform!).ScaleX);
        await window.Reading;
    }));

    // ---- the keyboard reaches everything the Donut offers (criterion 8) ----

    [Theory]
    [InlineData("png/valid.png", "png")]
    [InlineData("jpg/valid.jpg", "jpg")]
    [InlineData("gif/valid.gif", "gif")]
    [InlineData("webp/valid.webp", "webp")]
    [InlineData("tiff/valid.tif", "tiff")]
    [InlineData("bmp/valid.bmp", "bmp")]
    [InlineData("ico/valid.ico", "ico")]
    [InlineData("avif/valid.avif", "avif")]
    [InlineData("heic/valid-header.heic", "heic")]
    public Task Every_Format_the_Donut_offers_is_in_the_list_of_the_window_in_the_same_order(string sample, string format) => HeadlessApp.RunAsync(() =>
    {
        var path = Samples.Path(sample);
        Assert.True(File.Exists(path), path);
        return WithWindowAsync(async (window, model, _) =>
        {
            var data = await OneFileAsync(window, path);
            Send(window, RawDragEventType.DragEnter, Centre, data);
            await window.Reading;
            var donut = Donut(window)!;
            var offered = Names(donut).Select(n => n!["Convert to ".Length..]).ToList();

            Send(window, RawDragEventType.Drop, new Point(6, 6), data);
            await StateAsync(model, s => s != MainState.Empty);

            window.UpdateLayout();
            var list = Named<ListBox>(window, "TargetList");
            var listed = list.Items.OfType<TargetItem>().Select(t => t.Label).ToList();
            Assert.Equal(listed, offered);
            Assert.Equal(model.Targets.Select(t => t.Label), listed);
            Assert.All(list.GetVisualDescendants().OfType<ListBoxItem>(), item => Assert.True(item.Focusable)); // reachable by keyboard
        }, file: new InspectedFile { Name = Path.GetFileName(path), Format = format, Category = "image", Length = 1000 });
    });

    [Fact]
    public void The_Slice_at_twelve_is_the_most_common_target_for_every_Format_the_catalog_converts_from()
    {
        // The Donut has no mark for "most common" (left out of 12b): it holds only while the first Slice is the preselected target. If this fails, add the mark.
        var sources = WindowFixture.Catalog.Manifests.SelectMany(m => m.Pairs).Select(p => p.From).Distinct().ToList();
        Assert.NotEmpty(sources);
        foreach (var from in sources)
        {
            var face = DonutFace.Layout(TargetFormats.For(WindowFixture.Catalog, from), DonutView.Shape);
            Assert.Equal(DonutOutcome.Ready, face.Outcome);
            Assert.Equal(TargetFormats.Preselected(WindowFixture.Catalog, from), face.Slices[0].Format);
        }
    }
}
