using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criteria 1 and 4 and the accessibility line, on the real window in memory.</summary>
public sealed class WindowBehaviourTests
{
    private static SolidColorBrush Accent => (SolidColorBrush)Application.Current!.Resources["AccentBrush"]!;

    [Fact]
    public Task The_accent_takes_the_Category_colour_at_once_when_animations_are_off() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", WindowFixture.Plain(), dark: false, animations: false);

        Assert.Equal(Palette.Accent("image", dark: false), Accent.Color);
        model.Remove();
        Assert.Equal(Palette.Accent("other", dark: false), Accent.Color);
        window.Close();
    });

    [Fact]
    public Task The_accent_follows_the_dark_theme() => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await WindowFixture.OpenAsync(560, 640, "en", WindowFixture.Plain(), dark: true, animations: false);
        await Task.Yield();

        Assert.Equal(Palette.Accent("image", dark: true), Accent.Color);
        window.Close();
    });

    [Fact]
    public Task With_animations_off_no_animation_is_made_and_the_Bloom_does_not_turn() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("other", false));

        var turn = new AccentTransition(brush, bloom, () => false).ToAsync(Palette.Accent("image", false));

        Assert.True(turn.IsCompletedSuccessfully); // synchronous: 0 ms, no frame to wait for
        Assert.Equal(Palette.Accent("image", false), brush.Color);
        Assert.Equal(0, bloom.Angle);
        await turn;
    });

    [Fact]
    public Task With_animations_on_the_colour_fades_and_the_Bloom_takes_one_step_of_120_degrees() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("other", false));

        await new AccentTransition(brush, bloom, () => true).ToAsync(Palette.Accent("document", false));

        Assert.Equal(Palette.Accent("document", false), brush.Color);
        Assert.Equal(120, bloom.Angle);
    });

    [Fact]
    public Task Everything_that_acts_has_a_name_for_a_screen_reader_and_can_be_reached_by_keyboard() => HeadlessApp.RunAsync(async () =>
    {
        var (empty, _) = await WindowFixture.OpenAsync(560, 640, "en", null);
        var choose = empty.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Choose files"));
        Assert.True(choose.Focusable && choose.IsTabStop && choose.IsEffectivelyEnabled);
        choose.Focus();
        Assert.True(choose.IsFocused);
        var zone = empty.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "DropZone");
        Assert.Contains("Drop zone", AutomationProperties.GetName(zone), StringComparison.Ordinal);
        empty.Close();

        var (window, _) = await WindowFixture.OpenAsync(560, 640, "en", WindowFixture.Plain());
        var names = window.GetVisualDescendants().OfType<Control>().Select(AutomationProperties.GetName).Where(n => !string.IsNullOrEmpty(n)).ToList();
        Assert.Contains("holiday.png", names);
        Assert.Contains("Remove file", names);
        Assert.Contains("Preview of the file", names);
        Assert.Contains("Formats to convert to", names);
        Assert.Contains("Settings", names);
        var items = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.True(i.Focusable));
        window.Close();
    });

    [Fact]
    public Task Choosing_a_target_by_keyboard_changes_the_selection() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model) = await WindowFixture.OpenAsync(560, 640, "en", WindowFixture.Plain());
        // The list itself is not a tab stop (its items are): a keyboard user arrives on the chosen item and the arrow keys move from there.
        var chosen = window.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "TargetList").GetVisualDescendants().OfType<ListBoxItem>().First(i => i.IsSelected);
        chosen.Focus();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.Equal("jpg", model.SelectedTarget!.Format);
        window.Close();
    });

    [Fact]
    public Task An_animated_change_does_not_lock_the_colour_so_that_Reduce_animations_still_works_after_it() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("other", false));
        var animate = true;
        var transition = new AccentTransition(brush, bloom, () => animate);

        await transition.ToAsync(Palette.Accent("image", false));
        animate = false;
        await transition.ToAsync(Palette.Accent("other", false));

        Assert.Equal(Palette.Accent("other", false), brush.Color);
    });

    [Fact]
    public Task Two_animated_changes_in_a_row_end_on_the_last_colour() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("other", false));
        var transition = new AccentTransition(brush, bloom, () => true);

        await transition.ToAsync(Palette.Accent("image", false));
        await transition.ToAsync(Palette.Accent("spreadsheet", false));

        Assert.Equal(Palette.Accent("spreadsheet", false), brush.Color);
        Assert.Equal(240, bloom.Angle);
    });

    [Fact]
    public Task A_second_change_that_starts_before_the_first_ends_still_ends_on_the_last_colour() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("other", false));
        var transition = new AccentTransition(brush, bloom, () => true);

        var first = transition.ToAsync(Palette.Accent("image", false));
        var second = transition.ToAsync(Palette.Accent("document", false));
        await Task.WhenAll(first, second);

        Assert.Equal(Palette.Accent("document", false), brush.Color);
    });
}
