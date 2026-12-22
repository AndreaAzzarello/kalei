using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Core.Platform;
using Kalei.Tests.Modules;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 15 without a window: the Output folder the model passes to the Conversion, the name clash question and what the card says after a Skip.</summary>
public sealed class OutputFolderViewModelTests : IDisposable
{
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    private readonly string _folder = Directory.CreateTempSubdirectory("kalei-out-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The model waits the debounce before a file that follows another (ticket 13): the test moves this clock, nothing waits for real.
    private readonly FakeTimeProvider _clock = new();
    private readonly Inspector _inspector = new();

    private string Source => Path.Combine(_folder, "photo.png");

    private sealed class Inspector : IFileInspector
    {
        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) =>
            Task.FromResult(new InspectedFile { Name = Path.GetFileName(path), Length = 1_572_864, Format = "png", Category = "image" });

        /// <summary>What the file looks like now; a test changes it to say that the file changed.</summary>
        public SourceStamp? Current { get; set; } = new(1, DateTime.UnixEpoch, "png");

        public SourceStamp? Stamp(string path) => Current;
    }

    private sealed class Converter(Func<ClashRule?, CancellationToken, Task<ConversionResult>> behaviour) : IFileConverter
    {
        public List<(string Folder, ClashRule? Clash)> Calls { get; } = [];

        private readonly TaskCompletionSource _called = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Called => _called.Task.WaitAsync(TimeSpan.FromSeconds(60));

        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            Calls.Add((outputFolder, clash));
            _called.TrySetResult();
            return behaviour(clash, cancellationToken);
        }
    }

    private sealed class Prompt : IClashPrompt
    {
        public TaskCompletionSource<ClashReply> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<ClashQuestion> Asked { get; } = [];

        /// <summary>Completes when the question has been put (an event, not a delay).</summary>
        public Task WasAsked => _asked.Task.WaitAsync(TimeSpan.FromSeconds(60));

        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public Task<ClashReply> AskAsync(ClashQuestion question, CancellationToken cancellationToken)
        {
            Asked.Add(question);
            Token = cancellationToken;
            _asked.TrySetResult();
            return Reply.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class RevealLog : IShellReveal
    {
        public List<string> Paths { get; } = [];

        public void Reveal(string path) => Paths.Add(path);
    }

    private static Task<ConversionResult> Done(string? path = null) => Task.FromResult(new ConversionResult { OutputPath = path ?? "x.webp" });

    private async Task<MainViewModel> ReadyAsync(Converter converter, string language = "en", bool ask = false, Prompt? prompt = null, RevealLog? reveal = null)
    {
        var vm = new MainViewModel(_inspector, Task.FromResult(new StartupResult(Catalog, true, 0)), new Localizer(language), converter, reveal, null, _clock)
        {
            AskOnClash = ask,
            ClashPrompt = prompt,
        };
        await vm.LoadAsync(Source);
        vm.SelectedTarget = vm.Targets.First(t => t.Format == "webp");
        return vm;
    }

    [Fact]
    public async Task By_default_the_Output_goes_next_to_the_Source_and_the_row_says_so()
    {
        var converter = new Converter((_, _) => Done());
        var vm = await ReadyAsync(converter);

        await vm.ConvertAsync();

        Assert.Equal(_folder, Assert.Single(converter.Calls).Folder);
        Assert.Null(vm.OutputFolder);
        Assert.False(vm.HasChosenFolder);
        Assert.Equal("Next to the source file", vm.OutputFolderLabel);
    }

    [Fact]
    public async Task A_chosen_folder_goes_to_the_Conversion_and_the_row_names_it_and_Next_to_the_source_goes_back()
    {
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "converted")).FullName;
        var converter = new Converter((_, _) => Done());
        var vm = await ReadyAsync(converter);

        Assert.True(vm.ChooseOutputFolder(chosen));
        await vm.ConvertAsync();
        vm.ConvertAnother();
        _clock.Advance(MainViewModel.Debounce);
        await vm.LoadAsync(Source);
        vm.SelectedTarget = vm.Targets.First(t => t.Format == "webp");
        vm.UseSourceFolder();
        await vm.ConvertAsync();

        Assert.Equal(["converted", "Next to the source file"], [Path.GetFileName(chosen), vm.OutputFolderLabel]);
        Assert.Equal([chosen, _folder], converter.Calls.Select(c => c.Folder));
    }

    [Fact]
    public async Task The_row_shows_the_whole_path_to_a_screen_reader_and_the_name_of_the_folder_to_the_eye_in_both_languages()
    {
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "converted")).FullName;
        var en = await ReadyAsync(new Converter((_, _) => Done()), "en");
        var it = await ReadyAsync(new Converter((_, _) => Done()), "it");

        en.ChooseOutputFolder(chosen);
        it.ChooseOutputFolder(chosen);

        Assert.Equal(("converted", $"Output folder: {chosen}"), (en.OutputFolderLabel, en.OutputFolderA11y));
        Assert.Equal(("converted", $"Cartella di destinazione: {chosen}"), (it.OutputFolderLabel, it.OutputFolderA11y));
        Assert.Equal("Accanto al file originale", (await ReadyAsync(new Converter((_, _) => Done()), "it")).OutputFolderLabel);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative\\folder")]
    public async Task A_folder_without_a_local_path_is_refused_with_a_line_and_nothing_changes(string? path)
    {
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "converted")).FullName;
        var converter = new Converter((_, _) => Done());
        var vm = await ReadyAsync(converter);
        vm.ChooseOutputFolder(chosen);

        Assert.False(vm.ChooseOutputFolder(path));

        Assert.Equal(chosen, vm.OutputFolder);
        Assert.Equal("Kalei cannot use this folder. Choose another one.", vm.OutputNote);
        Assert.True(vm.ChooseOutputFolder(chosen));
        Assert.Null(vm.OutputNote); // a good choice takes the line away
    }

    [Fact]
    public async Task A_drive_root_is_shown_whole_because_it_has_no_name()
    {
        var vm = await ReadyAsync(new Converter((_, _) => Done()));

        vm.ChooseOutputFolder("C:\\");

        Assert.Equal("C:\\", vm.OutputFolderLabel);
    }

    [Fact]
    public async Task The_choice_is_kept_for_the_next_file_while_Kalei_runs()
    {
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "converted")).FullName;
        var vm = await ReadyAsync(new Converter((_, _) => Done()));
        vm.ChooseOutputFolder(chosen);

        vm.Remove();
        _clock.Advance(MainViewModel.Debounce);
        await vm.LoadAsync(Source);

        Assert.Equal(chosen, vm.OutputFolder);
    }

    [Fact]
    public async Task Show_in_folder_after_a_Conversion_into_a_chosen_folder_reveals_the_file_there()
    {
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "converted")).FullName;
        var output = Path.Combine(chosen, "photo.webp");
        File.WriteAllBytes(output, new byte[1024]);
        var reveal = new RevealLog();
        var vm = await ReadyAsync(new Converter((_, _) => Done(output)), reveal: reveal);
        vm.ChooseOutputFolder(chosen);

        await vm.ConvertAsync();
        vm.ShowInFolder();

        Assert.Equal([output], reveal.Paths);
        Assert.Equal(chosen, Path.GetDirectoryName(reveal.Paths[0]));
    }

    [Fact]
    public async Task Without_ask_mode_the_Core_gets_no_rule_and_with_it_gets_one()
    {
        var off = new Converter((_, _) => Done());
        var noPrompt = new Converter((_, _) => Done());
        var on = new Converter((_, _) => Done());
        await (await ReadyAsync(off, ask: false, prompt: new Prompt())).ConvertAsync();
        await (await ReadyAsync(noPrompt, ask: true, prompt: null)).ConvertAsync();
        await (await ReadyAsync(on, ask: true, prompt: new Prompt())).ConvertAsync();

        Assert.Null(off.Calls[0].Clash);
        Assert.Null(noPrompt.Calls[0].Clash); // nobody to ask: the automatic name
        Assert.NotNull(on.Calls[0].Clash);
    }

    [Theory]
    [InlineData("en", "Nothing converted: photo.webp already exists.")]
    [InlineData("it", "Niente convertito: photo.webp esiste già.")]
    public async Task Skip_returns_to_the_card_with_the_format_still_chosen_and_a_line_and_no_error(string language, string line)
    {
        var vm = await ReadyAsync(new Converter((_, _) => Task.FromResult(new ConversionResult { Skipped = true })), language);

        await vm.ConvertAsync();

        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Equal("webp", vm.SelectedTarget!.Format);
        Assert.Equal(line, vm.OutputNote);
        Assert.Equal(EdgeSignal.None, vm.Edge);
        Assert.Equal("", vm.ErrorMessage);
        Assert.True(vm.CanConvert);
    }

    [Fact]
    public async Task The_Skip_line_goes_at_the_next_Convert_and_at_the_next_file()
    {
        var skip = true;
        var vm = await ReadyAsync(new Converter((_, _) => skip ? Task.FromResult(new ConversionResult { Skipped = true }) : Done()));
        await vm.ConvertAsync();
        Assert.NotNull(vm.OutputNote);

        skip = false;
        await vm.ConvertAsync();
        Assert.Null(vm.OutputNote);

        skip = true;
        vm.Remove();
        _clock.Advance(MainViewModel.Debounce);
        await vm.LoadAsync(Source);
        vm.SelectedTarget = vm.Targets.First(t => t.Format == "webp");
        await vm.ConvertAsync();
        Assert.NotNull(vm.OutputNote);
        vm.Remove();
        Assert.Null(vm.OutputNote);
    }

    [Fact]
    public async Task While_the_question_is_open_a_new_file_a_second_Convert_and_a_folder_change_do_nothing()
    {
        var prompt = new Prompt();
        var converter = new Converter(async (clash, token) =>
        {
            var answer = await clash!.DecideAsync("photo.webp", _folder, token);
            return answer == ClashAnswer.Skip ? new ConversionResult { Skipped = true } : new ConversionResult { OutputPath = "x.webp" };
        });
        var vm = await ReadyAsync(converter, ask: true, prompt: prompt);

        var running = vm.ConvertAsync();
        await prompt.WasAsked;
        await vm.LoadAsync(Path.Combine(_folder, "other.png")); // a drop on the window behind the dialog
        await vm.ConvertAsync();
        var refused = vm.ChooseOutputFolder(_folder);
        vm.Remove();

        Assert.Equal("photo.png", vm.FileName); // not replaced, not removed
        Assert.Single(converter.Calls);
        Assert.False(refused);
        Assert.True(vm.IsBusy);
        Assert.Equal("photo.webp", Assert.Single(prompt.Asked).OutputName);

        prompt.Reply.SetResult(new ClashReply(ClashAnswer.Skip, false));
        await running;
        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Equal("photo.png", vm.FileName);
    }

    [Fact]
    public async Task Cancel_while_the_question_is_open_cancels_the_question_and_ends_on_the_card_without_error()
    {
        var prompt = new Prompt();
        var converter = new Converter(async (clash, token) =>
        {
            try
            {
                await clash!.DecideAsync("photo.webp", _folder, token);
                return new ConversionResult { OutputPath = "x.webp" };
            }
            catch (OperationCanceledException)
            {
                return new ConversionResult { Error = ErrorCode.Cancelled };
            }
        });
        var vm = await ReadyAsync(converter, ask: true, prompt: prompt);

        var running = vm.ConvertAsync();
        await prompt.WasAsked;

        vm.Cancel();
        await running;

        Assert.True(prompt.Token.IsCancellationRequested);
        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Null(vm.OutputNote);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("gone")]
    public async Task A_Source_that_changed_or_went_while_the_question_was_open_sends_the_window_back_to_the_Drop_zone(string what)
    {
        var prompt = new Prompt();
        var converter = new Converter(async (clash, token) =>
            await clash!.DecideAsync("photo.webp", _folder, token) == ClashAnswer.Skip ? new ConversionResult { Skipped = true } : new ConversionResult { OutputPath = "x.webp" });
        var vm = await ReadyAsync(converter, ask: true, prompt: prompt);

        var running = vm.ConvertAsync();
        await prompt.WasAsked;
        _inspector.Current = what == "gone" ? null : new SourceStamp(2, DateTime.UnixEpoch.AddHours(1), "png"); // another file, or none
        prompt.Reply.SetResult(new ClashReply(ClashAnswer.KeepBoth, ApplyToAll: true));
        await running;

        Assert.Equal(MainState.Empty, vm.State);
        Assert.Equal("The file changed or was moved. Drop it again.", vm.DropMessage);
        Assert.Null(vm.OutputNote);
        Assert.Equal("", vm.ErrorMessage);
        Assert.Equal(EdgeSignal.None, vm.Edge);
    }

    [Fact]
    public async Task A_Skip_answered_by_the_user_is_not_taken_for_a_changed_file()
    {
        var prompt = new Prompt();
        var converter = new Converter(async (clash, token) =>
            await clash!.DecideAsync("photo.webp", _folder, token) == ClashAnswer.Skip ? new ConversionResult { Skipped = true } : new ConversionResult { OutputPath = "x.webp" });
        var vm = await ReadyAsync(converter, ask: true, prompt: prompt);

        var running = vm.ConvertAsync();
        await prompt.WasAsked;
        _inspector.Current = null;
        prompt.Reply.SetResult(new ClashReply(ClashAnswer.Skip, false));
        await running;

        Assert.Equal(MainState.TargetChosen, vm.State); // the user said Skip: nothing to do with the file
        Assert.NotNull(vm.OutputNote);
    }
}
