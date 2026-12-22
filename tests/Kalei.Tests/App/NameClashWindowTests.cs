using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 15 on the real window (headless, real layout): the name clash dialog, its keyboard and names, the window behind it, and the Output row.</summary>
public sealed class NameClashWindowTests
{
    private static readonly ClashQuestion Plain = new("holiday.webp", "C:\\Users\\Someone\\Pictures", MoreFiles: false);
    private static readonly ClashQuestion Several = Plain with { MoreFiles = true };

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static IInputElement? Focused(Window window) => window.FocusManager!.GetFocusedElement();

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        if (window.IsVisible) // Escape and Enter may have closed it
        {
            window.KeyReleaseQwerty(key, modifiers);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<(MainWindow Owner, NameClashDialog Dialog, Task<ClashReply> Reply, CancellationTokenSource Cancel)> OpenDialogAsync(ClashQuestion question, string language = "en")
    {
        var (owner, _) = await WindowFixture.OpenAsync(560, 640, language, WindowFixture.Plain());
        var dialog = new NameClashDialog(new Localizer(language), question);
        var cancel = new CancellationTokenSource();
        var reply = dialog.AskAsync(owner, cancel.Token);
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        return (owner, dialog, reply, cancel);
    }

    private static async Task<ClashReply> EndedAsync(Task<ClashReply> reply)
    {
        Dispatcher.UIThread.RunJobs();
        return await reply.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
    }

    // ---- the dialog ----

    [Theory]
    [InlineData("en", "Keep both", "Skip", "Name already used")]
    [InlineData("it", "Tieni entrambi", "Salta", "Nome già in uso")]
    public Task The_dialog_has_exactly_Keep_both_and_Skip_and_never_Replace_and_starts_on_Keep_both(string language, string keep, string skip, string title) => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Plain, language);

        var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.GetType() == typeof(Button)).Select(b => b.Content as string).ToArray();
        Assert.Equal([keep, skip], buttons);
        Assert.Equal(title, dialog.Title);
        Assert.Same(Named<Button>(dialog, "KeepButton"), Focused(dialog));
        Assert.True(Named<Button>(dialog, "KeepButton").IsDefault);

        dialog.Close();
        await EndedAsync(reply);
        cancel.Dispose();
        owner.Close();
    });

    [Fact]
    public Task The_message_names_the_file_and_the_folder_and_a_screen_reader_gets_the_whole_text() => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Plain);

        var message = Named<TextBlock>(dialog, "MessageText");
        Assert.Equal("A file named holiday.webp already exists in C:\\Users\\Someone\\Pictures.", message.Text);
        Assert.Equal(message.Text, AutomationProperties.GetName(message));
        Assert.Equal("Name already used", AutomationProperties.GetName(dialog));

        dialog.Close();
        await EndedAsync(reply);
        cancel.Dispose();
        owner.Close();
    });

    [Fact]
    public Task Enter_keeps_both_with_no_Apply_to_all() => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Several);

        Press(dialog, PhysicalKey.Enter);

        Assert.Equal(new ClashReply(ClashAnswer.KeepBoth, false), await EndedAsync(reply));
        cancel.Dispose();
        owner.Close();
    });

    [Fact]
    public Task Escape_and_the_close_button_are_Skip_for_this_file_only_even_with_Apply_to_all_ticked() => HeadlessApp.RunAsync(async () =>
    {
        foreach (var way in (string[])["escape", "close"])
        {
            var (owner, dialog, reply, cancel) = await OpenDialogAsync(Several);
            Named<CheckBox>(dialog, "ApplyAllBox").IsChecked = true;

            if (way == "escape")
            {
                Press(dialog, PhysicalKey.Escape);
            }
            else
            {
                dialog.Close(); // the X and Alt+F4 both end here
            }

            Assert.Equal(new ClashReply(ClashAnswer.Skip, false), await EndedAsync(reply));
            cancel.Dispose();
            owner.Close();
        }
    });

    [Fact]
    public Task Tab_goes_checkbox_Keep_both_Skip_and_Space_ticks_the_box_and_Skip_applies_it() => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Several);
        var box = Named<CheckBox>(dialog, "ApplyAllBox");
        Assert.True(box.IsVisible);
        Assert.Equal("Apply to all remaining files", box.Content);

        Press(dialog, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Same(box, Focused(dialog));
        Press(dialog, PhysicalKey.Space);
        Assert.True(box.IsChecked);
        Press(dialog, PhysicalKey.Tab);
        Assert.Same(Named<Button>(dialog, "KeepButton"), Focused(dialog));
        Press(dialog, PhysicalKey.Tab);
        Assert.Same(Named<Button>(dialog, "SkipButton"), Focused(dialog));
        Press(dialog, PhysicalKey.Space);

        Assert.Equal(new ClashReply(ClashAnswer.Skip, true), await EndedAsync(reply));
        cancel.Dispose();
        owner.Close();
    });

    [Fact]
    public Task Apply_to_all_is_hidden_when_no_file_follows() => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Plain);

        Assert.False(Named<CheckBox>(dialog, "ApplyAllBox").IsVisible);

        dialog.Close();
        await EndedAsync(reply);
        cancel.Dispose();
        owner.Close();
    });

    [Fact]
    public Task A_cancelled_token_closes_the_dialog_and_the_question_ends_as_cancelled() => HeadlessApp.RunAsync(async () =>
    {
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(Plain);

        await cancel.CancelAsync();
        Dispatcher.UIThread.RunJobs();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reply.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        Assert.False(dialog.IsVisible);
        cancel.Dispose();
        owner.Close();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("it")]
    public Task Very_long_names_wrap_or_end_in_an_ellipsis_and_never_push_the_buttons_out(string language) => HeadlessApp.RunAsync(async () =>
    {
        var question = new ClashQuestion(new string('n', 196) + ".webp", "C:\\" + string.Join("\\", Enumerable.Repeat(new string('f', 60), 5)), MoreFiles: true);
        var (owner, dialog, reply, cancel) = await OpenDialogAsync(question, language);
        HeadlessApp.Settle(dialog);

        foreach (var name in (string[])["KeepButton", "SkipButton"])
        {
            var button = Named<Button>(dialog, name);
            var right = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), dialog)!.Value;
            Assert.True(right.X <= dialog.ClientSize.Width && right.Y <= dialog.ClientSize.Height, $"{name} ends at {right}, dialog {dialog.ClientSize}");
        }

        var message = Named<TextBlock>(dialog, "MessageText");
        Assert.True(message.Bounds.Width <= dialog.ClientSize.Width, $"message {message.Bounds} dialog {dialog.ClientSize}");
        Assert.True(message.Bounds.Height <= 6 * 24, $"message {message.Bounds}"); // at most the six lines it is allowed
        Assert.True(dialog.ClientSize.Height < 480, $"dialog {dialog.ClientSize}");

        dialog.Close();
        await EndedAsync(reply);
        cancel.Dispose();
        owner.Close();
    });

    // ---- the window and the dialog together ----

    /// <summary>A converter that asks the rule, like the Core does, then ends as the answer says.</summary>
    private sealed class AskingConverter : IFileConverter
    {
        private readonly TaskCompletionSource _called = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Sources { get; } = [];

        public Task Called => _called.Task.WaitAsync(TimeSpan.FromSeconds(60));

        public string Output { get; init; } = "";

        public async Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            Sources.Add(sourcePath);
            _called.TrySetResult();
            try
            {
                var answer = clash is null ? ClashAnswer.KeepBoth : await clash.DecideAsync("holiday.webp", outputFolder, cancellationToken);
                return answer == ClashAnswer.Skip ? new ConversionResult { Skipped = true } : new ConversionResult { OutputPath = Output };
            }
            catch (OperationCanceledException)
            {
                return new ConversionResult { Error = ErrorCode.Cancelled };
            }
        }
    }

    private static async Task<(MainWindow Window, MainViewModel Model, AskingConverter Converter)> OpenAskingAsync(string language = "en", double width = 560, double height = 640)
    {
        var output = Path.Combine(Directory.CreateTempSubdirectory("kalei-clash-").FullName, "holiday (1).webp");
        File.WriteAllBytes(output, new byte[2048]);
        var converter = new AskingConverter { Output = output };
        var (window, model) = await WindowFixture.OpenAsync(width, height, language, WindowFixture.Plain(), converter: converter);
        model.AskOnClash = true;
        model.SelectedTarget = model.Targets.First(t => t.Format == "webp");
        return (window, model, converter);
    }

    private static async Task<NameClashDialog> DialogAsync(Window owner)
    {
        for (var i = 0; i < 6000; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (owner.OwnedWindows.OfType<NameClashDialog>().FirstOrDefault() is { IsVisible: true } dialog)
            {
                dialog.UpdateLayout();
                return dialog;
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The dialog did not open.");
    }

    [Fact]
    public Task Convert_in_ask_mode_opens_the_dialog_before_the_Conversion_can_end_and_Keep_both_goes_on() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter) = await OpenAskingAsync();

        var running = model.ConvertAsync();
        var dialog = await DialogAsync(window);

        Assert.Equal(MainState.Converting, model.State);
        Assert.False(running.IsCompleted);
        Press(dialog, PhysicalKey.Enter);
        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.Equal(MainState.Done, model.State);
        Assert.Empty(window.OwnedWindows);
        window.Close();
    });

    [Fact]
    public Task Skip_returns_to_the_card_puts_the_focus_on_Convert_and_says_why_in_a_line_a_screen_reader_announces() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, _) = await OpenAskingAsync();
        var running = model.ConvertAsync();
        var dialog = await DialogAsync(window);

        Named<Button>(dialog, "SkipButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        HeadlessApp.Settle(window);

        Assert.Equal(MainState.TargetChosen, model.State);
        var convert = Named<Button>(window, "ConvertButton");
        Assert.Same(convert, Focused(window));
        var line = Named<TextBlock>(window, "OutputNoteLine");
        Assert.True(line.IsEffectivelyVisible);
        Assert.Equal("Nothing converted: file.webp already exists.", line.Text); // the fixture loads C:\\samples\\file
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(line));
        window.Close();
    });

    [Fact]
    public Task A_drop_on_the_window_behind_the_dialog_replaces_nothing_and_starts_nothing() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, converter) = await OpenAskingAsync();
        var running = model.ConvertAsync();
        var dialog = await DialogAsync(window);
        var other = Path.Combine(Directory.CreateTempSubdirectory("kalei-clash-").FullName, "other.png");
        File.Copy(Samples.Path("png/valid.png"), other);
        var data = FakeStorage.Drag(await FakeStorage.FileAsync(window, other));

        foreach (var type in (RawDragEventType[])[RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop])
        {
            window.DragDrop(new Point(280, 320), type, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        await model.LoadAsync(other); // and a Choose files that got through
        await model.ConvertAsync();

        Assert.Equal("holiday.png", model.FileName);
        Assert.Single(converter.Sources);
        Assert.Equal(MainState.Converting, model.State);
        Assert.True(dialog.IsVisible);

        dialog.Close();
        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.Equal("holiday.png", model.FileName);
        window.Close();
    });

    [Fact]
    public Task Cancel_of_the_Conversion_closes_the_dialog_and_goes_back_to_the_card() => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, _) = await OpenAskingAsync();
        var running = model.ConvertAsync();
        var dialog = await DialogAsync(window);

        model.Cancel();
        Dispatcher.UIThread.RunJobs();
        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.False(dialog.IsVisible);
        Assert.Equal(MainState.TargetChosen, model.State);
        Assert.Equal(EdgeSignal.None, model.Edge);
        window.Close();
    });

    // ---- the Output row ----

    [Theory]
    [InlineData("en", "Output folder", "Choose folder…", "Use the source folder")]
    [InlineData("it", "Cartella di destinazione", "Scegli cartella…", "Usa la cartella del file")]
    public Task The_Output_row_is_on_the_card_with_names_in_both_languages_and_the_reset_only_when_a_folder_is_chosen(string language, string label, string choose, string reset) => HeadlessApp.RunAsync(async () =>
    {
        var (window, model, _) = await OpenAskingAsync(language);

        var chooseButton = Named<Button>(window, "OutputChooseButton");
        var resetButton = Named<Button>(window, "OutputResetButton");
        Assert.True(chooseButton.IsEffectivelyVisible);
        Assert.Equal(choose, chooseButton.Content);
        Assert.Equal(reset, resetButton.Content);
        Assert.False(resetButton.IsEffectivelyVisible); // nothing to go back from
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == label);
        Assert.True(chooseButton.Focusable && chooseButton.IsTabStop);

        model.ChooseOutputFolder("C:\\Pictures\\Converted");
        Dispatcher.UIThread.RunJobs();
        Assert.True(resetButton.IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Converted");

        var running = model.ConvertAsync();
        await DialogAsync(window);
        Assert.False(chooseButton.IsEffectivelyVisible); // not while a Conversion runs
        model.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        window.Close();
    });

    [Theory]
    [InlineData(560.0, 640.0)]
    [InlineData(560.0, 460.0)] // the work area of a 1920x1080 screen at 200%
    public Task A_very_long_folder_name_wraps_or_ends_in_an_ellipsis_and_keeps_the_buttons_inside_the_window(double width, double height) => HeadlessApp.RunAsync(async () =>
    {
        foreach (var language in (string[])["en", "it"])
        {
            var (window, model, _) = await OpenAskingAsync(language, width, height);
            model.ChooseOutputFolder("C:\\" + new string('f', 200));
            HeadlessApp.Settle(window);

            var label = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == model.OutputFolderLabel);
            Assert.True(label.Bounds.Width <= window.ClientSize.Width, $"label {label.Bounds} window {window.ClientSize}");
            Assert.True(label.Bounds.Height <= 2 * 24, $"label {label.Bounds}");
            foreach (var name in (string[])["OutputChooseButton", "OutputResetButton"])
            {
                var button = Named<Button>(window, name);
                Assert.True(button.IsEffectivelyVisible);
                var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value;
                Assert.True(right.X <= window.ClientSize.Width, $"{language} {name} ends at {right.X}, window {window.ClientSize.Width}");
            }

            window.Close();
        }
    });
}
