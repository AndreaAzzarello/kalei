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
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First();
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

    [Fact]
    public Task The_check_can_fail_so_that_a_pass_means_something() => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await WindowFixture.OpenAsync(560, 200, "en", WindowFixture.Worst("en"));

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
}
