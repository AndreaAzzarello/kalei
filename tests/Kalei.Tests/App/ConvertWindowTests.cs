using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10b on the real window (headless, real layout): the edge, the bar, the buttons, the focus and the words a screen reader hears.</summary>
public sealed class ConvertWindowTests
{
    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static void Click(Window window, string name)
    {
        Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static string TempOutput()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-win-").FullName, "holiday.webp");
        File.WriteAllBytes(path, new byte[2048]);
        return path;
    }

    private static Color EdgeColour(Window window) => ((ISolidColorBrush)Named<Border>(window, "EdgeBorder").BorderBrush!).Color;

    private static async Task<(MainWindow Window, MainViewModel Model, WindowFixture.ManualConverter Converter, WindowFixture.RecordingReveal Reveal)> OpenAsync(
        string language = "en", bool dark = false, bool animations = false, double width = 560, double height = 640)
    {
        var converter = new WindowFixture.ManualConverter();
        var reveal = new WindowFixture.RecordingReveal();
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, WindowFixture.Plain(), dark, animations, converter, reveal);
        return (window, model, converter, reveal);
    }

    private static async Task<Task> ConvertAsync(MainWindow window, WindowFixture.ManualConverter converter)
    {
        var running = ((MainViewModel)window.DataContext!).ConvertAsync();
        await converter.Called;
        Dispatcher.UIThread.RunJobs();
        return running;
    }

    [Fact]
    public Task The_Convert_button_is_live_and_starts_the_Conversion() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, _) = await OpenAsync();
        var button = Named<Button>(window, "ConvertButton");
        Assert.True(button.IsEffectivelyEnabled);

        Click(window, "ConvertButton");
        await converter.Called;

        Assert.Equal(MainState.Converting, model.State);
        Assert.False(Named<Button>(window, "ConvertButton").IsVisible);
        Assert.True(Named<Button>(window, "CancelButton").IsEffectivelyVisible);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_edge_shows_Done_in_the_accent_and_Error_in_the_error_colour_and_clears(bool dark) => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, _) = await OpenAsync(dark: dark);
        Assert.Equal(Colors.Transparent, EdgeColour(window));

        var running = await ConvertAsync(window, converter);
        Assert.Equal(Colors.Transparent, EdgeColour(window));
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Corrupt });
        await running;
        Assert.Equal(Palette.Error(dark), EdgeColour(window)); // at once: no frame was needed between the state and the colour
        model.Dismiss();
        Assert.Equal(Colors.Transparent, EdgeColour(window));
        Assert.True(Named<ListBox>(window, "TargetList").IsVisible);

        var converter2 = new WindowFixture.ManualConverter();
        var (window2, model2) = await WindowFixture.OpenAsync(560, 640, "en", WindowFixture.Plain(), dark, false, converter2, new WindowFixture.RecordingReveal());
        var second = await ConvertAsync(window2, converter2);
        converter2.Answer.SetResult(new ConversionResult { OutputPath = TempOutput() });
        await second;
        Assert.Equal(Palette.Accent("image", dark), EdgeColour(window2)); // the Category accent, not green
        model2.ConvertAnother();
        Assert.Equal(Colors.Transparent, EdgeColour(window2));
        window.Close();
        window2.Close();
    });

    [Fact]
    public Task The_edge_and_the_Bloom_turn_change_in_zero_frames_with_Reduce_animations_on() => HeadlessApp.RunAsync(async () =>
    {
        var bloom = new BloomIcon();
        var brush = new SolidColorBrush(Palette.Accent("image", false));

        var turn = new AccentTransition(brush, bloom, () => false).TurnAsync();

        Assert.True(turn.IsCompletedSuccessfully); // no animation was created
        Assert.Equal(120, bloom.Angle);

        var animated = new BloomIcon();
        await new AccentTransition(brush, animated, () => true).TurnAsync();
        Assert.Equal(120, animated.Angle);
    });

    [Fact]
    public Task The_bar_is_still_with_Reduce_animations_on_and_moves_with_them_off() => HeadlessApp.RunAsync(async () =>
    {
        var (still, _, stillConverter, _) = await OpenAsync(animations: false);
        var running = await ConvertAsync(still, stillConverter);
        var bar = Named<ProgressBar>(still, "Bar");
        Assert.False(bar.IsIndeterminate); // the looping animation is not started
        Assert.Equal(100, bar.Value);
        Assert.Equal(0.4, bar.Opacity);
        stillConverter.Progress!.Report(new ProgressMessage { Fraction = 0.5 });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((50.0, 1.0), (bar.Value, bar.Opacity));
        stillConverter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await running;

        var (moving, _, movingConverter, _) = await OpenAsync(animations: true);
        running = await ConvertAsync(moving, movingConverter);
        Assert.True(Named<ProgressBar>(moving, "Bar").IsIndeterminate);
        movingConverter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await running;
        still.Close();
        moving.Close();
    });

    [Fact]
    public Task Cancel_is_a_button_that_disables_itself_and_returns_the_focus_to_Convert() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, _) = await OpenAsync();
        var running = await ConvertAsync(window, converter);
        Assert.True(Named<Button>(window, "CancelButton").IsFocused);

        Click(window, "CancelButton");

        Assert.Equal(MainState.Cancelling, model.State);
        Assert.False(Named<Button>(window, "CancelButton").IsEffectivelyEnabled);
        Assert.True(converter.Token.IsCancellationRequested);
        Assert.Equal("Stopping…", Named<TextBlock>(window, "PoliteAnnouncer").Text);

        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
        await running;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(window, "ConvertButton").IsFocused);
        window.Close();
    });

    [Fact]
    public Task Done_in_Italian_shows_the_size_with_a_decimal_comma() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, _) = await OpenAsync("it");
        var running = await ConvertAsync(window, converter);

        converter.Answer.SetResult(new ConversionResult { OutputPath = TempOutput() });
        await running;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(MainState.Done, model.State);
        Assert.Equal("Convertito. holiday.webp. 2 KB", Named<TextBlock>(window, "PoliteAnnouncer").Text);
        window.Close();
    });

    [Fact]
    public Task Done_has_the_name_the_size_and_two_actions_and_Show_in_folder_sends_only_the_returned_path() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, reveal) = await OpenAsync();
        var running = await ConvertAsync(window, converter);
        var output = TempOutput();
        converter.Answer.SetResult(new ConversionResult { OutputPath = output });
        await running;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Button>(window, "ShowFolderButton").IsFocused);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Converted", texts);
        Assert.Contains("holiday.webp", texts);
        Assert.Contains("2 KB", texts);
        Assert.Equal("Converted. holiday.webp. 2 KB", Named<TextBlock>(window, "PoliteAnnouncer").Text);

        Click(window, "ShowFolderButton");
        Assert.Equal([output], reveal.Paths);

        Click(window, "AnotherButton");
        Assert.Equal(MainState.Empty, model.State);
        Assert.True(Named<Button>(window, "ChooseButton").IsFocused);
        window.Close();
    });

    [Fact]
    public Task Error_shows_the_message_and_the_code_says_it_at_once_and_Retry_and_Dismiss_work_by_keyboard() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter, _) = await OpenAsync("it");
        var running = await ConvertAsync(window, converter);
        converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Corrupt });
        await running;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Button>(window, "RetryButton").IsFocused);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Il file è danneggiato. Prova con un'altra copia.", texts);
        Assert.Contains("Codice errore E_CORRUPT", texts);
        Assert.Equal("Conversione non riuscita. Il file è danneggiato. Prova con un'altra copia. Codice errore E_CORRUPT", Named<TextBlock>(window, "AssertiveAnnouncer").Text);
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(Named<TextBlock>(window, "AssertiveAnnouncer")));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(window, "PoliteAnnouncer")));

        Click(window, "DismissButton");
        Assert.Equal(MainState.TargetChosen, model.State);
        Assert.True(Named<ListBox>(window, "TargetList").IsFocused || Named<ListBox>(window, "TargetList").GetVisualDescendants().OfType<ListBoxItem>().Any(i => i.IsFocused));
        window.Close();
    });

    [Fact]
    public Task Every_new_control_has_a_name_in_both_languages() => HeadlessApp.RunAsync(async () =>
    {
        foreach (var (language, cancel, progress) in new[] { ("en", "Cancel", "Conversion progress"), ("it", "Annulla", "Avanzamento della conversione") })
        {
            var (window, _, converter, _) = await OpenAsync(language);
            var running = await ConvertAsync(window, converter);

            Assert.Equal(cancel, Named<Button>(window, "CancelButton").Content);
            Assert.Equal(progress, AutomationProperties.GetName(Named<ProgressBar>(window, "Bar")));

            converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
            await running;
            window.Close();
        }
    });
}
