using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>
/// Ticket 10a, criterion 6: the window fits a 1366x768 screen at 100% and a 1920x1080 screen at 200% (a work area of about 960x540 DIP, less the
/// taskbar and the title bar), with no clipped content in any state, in both languages.
/// </summary>
public sealed class WindowLayoutTests
{
    // 1366x768 at 100%: work area 1366x728, title bar 32 -> client 1366x696. 1920x1080 at 200%: 960x540, taskbar 48, title bar 32 -> client 960x460.
    public static TheoryData<string, double, double> Sizes() => new()
    {
        { "en", 560, 640 }, { "it", 560, 640 },
        { "en", 560, 460 }, { "it", 560, 460 },
        { "en", WindowSizing.MinWidth, WindowSizing.MinHeight }, { "it", WindowSizing.MinWidth, WindowSizing.MinHeight },
    };

    private static void AssertNothingClipped(Window window, string what)
    {
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First(c => c.Name == "Scroller"); // the Batch list has one of its own
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height + 0.5, $"{what}: content {scroller.Extent.Height} is taller than the room {scroller.Viewport.Height}");
        Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 0.5, $"{what}: content {scroller.Extent.Width} is wider than the room {scroller.Viewport.Width}");
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_empty_state_fits(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await WindowFixture.OpenAsync(width, height, language, null);
        AssertNothingClipped(window, $"empty {language} {width}x{height}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_worst_card_fits(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, WindowFixture.Worst(language));
        Assert.Equal(MainState.TargetChosen, model.State);
        AssertNothingClipped(window, $"worst card {language} {width}x{height}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_file_that_cannot_be_converted_fits(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, new Kalei.Core.Conversions.InspectedFile { Name = new string('y', 200) + ".bin", Length = 5 });
        Assert.Equal(MainState.FileDropped, model.State);
        AssertNothingClipped(window, $"unsupported {language} {width}x{height}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task Converting_Done_and_Error_fit(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        // The worst case: the 200-character name on the card, and the longest error text of the language.
        foreach (var (state, answer) in new[]
        {
            (MainState.Converting, (Kalei.Core.Conversions.ConversionResult?)null),
            (MainState.Done, new Kalei.Core.Conversions.ConversionResult { OutputPath = LongOutput() }),
            (MainState.Error, new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Io }),
        })
        {
            var converter = new WindowFixture.ManualConverter();
            var (window, model) = await WindowFixture.OpenAsync(width, height, language, WindowFixture.Worst(language), converter: converter);
            var running = model.ConvertAsync();
            await converter.Called;
            if (answer is not null)
            {
                converter.Answer.SetResult(answer);
                await running;
            }

            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(state, model.State);
            AssertNothingClipped(window, $"{state} {language} {width}x{height}");
            if (answer is null)
            {
                converter.Answer.SetResult(new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Cancelled });
                await running;
            }

            window.Close();
        }
    });

    private static string LongOutput()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-win-").FullName, new string('x', 196) + ".webp");
        File.WriteAllBytes(path, new byte[1_572_864]);
        return path;
    }

    /// <summary>Ticket 14b: in every state of a Batch the actions are whole and the list keeps room for two rows, also at 200%.</summary>
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_Batch_fits_in_every_state_and_keeps_two_rows(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        using var root = new Kalei.Tests.Platform.TempFolder();
        foreach (var name in (string[])["a.png", "b.png", "c.png", "d.png", "e.png", "f.png", "g.png"])
        {
            File.Copy(Samples.Path("png/valid.png"), root.Combine(name));
        }

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var converter = new BatchViewModelTests.Converter(async (path, _) =>
        {
            await gate.Task;
            return Path.GetFileName(path) switch
            {
                "a.png" => new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Io },
                "b.png" => new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Cancelled },
                "c.png" => new Kalei.Core.Conversions.ConversionResult { Skipped = true },
                _ => new Kalei.Core.Conversions.ConversionResult { OutputPath = path + ".webp" },
            };
        });
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, null, converter: converter);

        void Check(string state)
        {
            HeadlessApp.Settle(window);
            AssertNothingClipped(window, $"{state} {language} {width}x{height}");
            var list = window.GetVisualDescendants().OfType<ListBox>().First(c => c.Name == "BatchList");
            Assert.True(list.Bounds.Height >= 88, $"{state} {language} {width}x{height}: the list is {list.Bounds.Height} high");
            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First(c => c.Name == "Scroller");
            var bottom = scroller.TranslatePoint(new Point(0, scroller.Bounds.Height), window)!.Value.Y;
            Assert.True(bottom <= window.ClientSize.Height - 23.5, $"{state} {language} {width}x{height}: the actions end at {bottom}");
        }

        await model.LoadBatchAsync(Directory.GetFiles(root.Path));
        Check("loaded");

        // The worst foot: a chosen folder (one more button) and every action of a finished run.
        model.ChooseOutputFolder(root.Path);
        var run = model.ConvertAsync();
        Assert.True(model.IsConverting);
        Check("converting");
        gate.SetResult();
        await run;
        Assert.True(model.CanRetry && model.CanShowOutputs);
        Check("finished");
        window.Close();
    });

    [Fact]
    public Task The_check_can_fail_so_that_a_pass_means_something() => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await WindowFixture.OpenAsync(560, 200, "en", WindowFixture.Worst("en"));
        window.GetVisualDescendants().OfType<ScrollViewer>().First(c => c.Name == "Scroller").MaxHeight = 100; // less room than the content needs
        window.UpdateLayout();

        var error = Assert.ThrowsAny<Exception>(() => AssertNothingClipped(window, "too small"));

        Assert.Contains("taller", error.Message, StringComparison.Ordinal);
        window.Close();
    });

    [Fact]
    public void The_window_is_reduced_to_the_work_area_and_never_below_its_minimum()
    {
        Assert.Equal((560.0, 460.0), WindowSizing.Fit(960, 460)); // 1920x1080 at 200%
        Assert.Equal((560.0, 640.0), WindowSizing.Fit(1366, 696)); // 1366x768 at 100%
        Assert.Equal((WindowSizing.MinWidth, WindowSizing.MinHeight), WindowSizing.Fit(100, 100));
    }

    [Fact]
    public void A_reduced_window_is_centred_in_the_work_area_and_never_above_it()
    {
        // 1920x1080 at 200%: work area 1920x984 physical pixels (taskbar 96), window 592x(460+32) DIP = 1184x984 px.
        Assert.Equal((368, 0), WindowSizing.Center(0, 0, 1920, 984, 1184, 984));
        Assert.Equal((368, 0), WindowSizing.Center(0, 0, 1920, 984, 1184, 1200)); // taller than the area: the top stays on screen
        Assert.Equal((100 + 368, 40 + 0), WindowSizing.Center(100, 40, 1920, 984, 1184, 984)); // a second screen
    }

    /// <summary>Ticket 15: the line after a Skip names a file of up to 200 characters. It stops at three lines and is brought into view, so on the smallest window the user can read it.</summary>
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_Skip_line_on_the_worst_card_is_short_and_within_reach(string language, double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var converter = new WindowFixture.ManualConverter();
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, WindowFixture.Worst(language), converter: converter, clock: clock);
        model.Remove();
        clock.Advance(MainViewModel.Debounce);
        await model.LoadAsync("C:\\samples\\" + new string('y', 200) + ".gif");
        var running = model.ConvertAsync();
        await converter.Called;
        converter.Answer.SetResult(new Kalei.Core.Conversions.ConversionResult { Skipped = true });
        await running;
        HeadlessApp.Settle(window);

        var line = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "OutputNoteLine");
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First(c => c.Name == "Scroller");
        Assert.True(line.IsEffectivelyVisible);
        Assert.StartsWith(language == "it" ? "Niente convertito" : "Nothing converted", line.Text);
        Assert.True(line.Bounds.Height <= (3 * 24) + 1, $"line {line.Bounds}");
        var bottom = line.TranslatePoint(new Point(0, line.Bounds.Height), scroller)!.Value.Y;
        Assert.InRange(bottom, 0, scroller.Viewport.Height + 0.5);
        window.Close();
    });
}
