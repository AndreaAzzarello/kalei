using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Tests.Modules;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criteria 1 to 4: the states, the card, the target list and the Category, tested without a window.</summary>
public sealed class MainViewModelTests
{
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    private sealed class FakeInspector(Func<string, InspectedFile> answer) : IFileInspector
    {
        public SourceStamp? Stamp(string path) => null;

        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) => Task.FromResult(answer(path));
    }

    private static InspectedFile Png(string name = "photo.png") => new()
    {
        Name = name,
        Length = 1_572_864,
        Format = "png",
        Category = "image",
        Preview = new PreviewImage(2, 2, new byte[16]),
    };

    private static MainViewModel Make(InspectedFile file, string language = "en", StartupResult? start = null) =>
        new(new FakeInspector(_ => file), Task.FromResult(start ?? new StartupResult(Catalog, true, 0)), new Localizer(language));

    [Fact]
    public void It_starts_empty_with_the_neutral_Category_and_no_target()
    {
        var vm = Make(Png());

        Assert.Equal(MainState.Empty, vm.State);
        Assert.Equal("other", vm.Category);
        Assert.Empty(vm.Targets);
        Assert.False(vm.CanConvert);
    }

    [Fact]
    public async Task A_dropped_picture_shows_its_card_the_Category_and_the_preselected_target()
    {
        var vm = Make(Png());

        await vm.LoadAsync("C:\\x\\photo.png");

        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Equal(("photo.png", "PNG", "1.5 MB", "image", "Image"), (vm.FileName, vm.FormatName, vm.SizeText, vm.Category, vm.CategoryName));
        Assert.Equal("webp", vm.SelectedTarget!.Format);
        Assert.Equal(["webp", "jpg", "tiff"], vm.Targets.Select(t => t.Format).ToArray());
        Assert.True(vm.CanConvert);
        Assert.True(vm.HasPreview);
    }

    [Fact]
    public async Task Choosing_another_target_keeps_the_state_and_changes_the_selection()
    {
        var vm = Make(Png());
        await vm.LoadAsync("a.png");

        vm.SelectedTarget = vm.Targets.First(t => t.Format == "jpg");

        Assert.Equal((MainState.TargetChosen, "jpg"), (vm.State, vm.SelectedTarget.Format));
    }

    [Fact]
    public async Task A_wrong_extension_shows_the_notice_with_both_Formats()
    {
        var vm = Make(Png("a.jpg") with { ExtensionMismatch = true, ExtensionFormat = "jpg" });

        await vm.LoadAsync("a.jpg");

        Assert.Equal(["This looks like PNG, not JPG."], vm.Notices);
    }

    [Fact]
    public async Task A_wrong_extension_that_names_no_known_Format_still_gets_a_notice()
    {
        var vm = Make(Png("a.dat") with { ExtensionMismatch = true });

        await vm.LoadAsync("a.dat");

        Assert.Equal(["This looks like PNG, whatever its name says."], vm.Notices);
    }

    [Fact]
    public async Task Several_frames_show_the_first_frame_note_in_the_language_of_the_window()
    {
        var vm = Make(Png("a.gif") with { Format = "gif", FirstFrameOnly = true }, "it");

        await vm.LoadAsync("a.gif");

        Assert.Equal(["Solo il primo fotogramma."], vm.Notices);
        Assert.Equal("Immagine", vm.CategoryName);
        Assert.Equal("Converti in", vm.TargetLabel);
    }

    [Fact]
    public async Task A_file_with_no_preview_gets_the_neutral_icon_and_no_error()
    {
        var vm = Make(Png() with { Preview = null });

        await vm.LoadAsync("a.png");

        Assert.False(vm.HasPreview);
        Assert.Null(vm.Message);
        Assert.True(vm.CanConvert);
    }

    [Fact]
    public async Task A_file_Kalei_does_not_know_says_so_and_offers_nothing()
    {
        var vm = Make(new InspectedFile { Name = "a.bin", Length = 10 });

        await vm.LoadAsync("a.bin");

        Assert.Equal((MainState.FileDropped, "other", "Kalei cannot convert this kind of file."), (vm.State, vm.Category, vm.Message));
        Assert.Empty(vm.Targets);
        Assert.False(vm.CanConvert);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_gives_a_plain_message()
    {
        var vm = Make(new InspectedFile { Name = "a.png", Error = ErrorCode.Io });

        await vm.LoadAsync("a.png");

        Assert.Equal("The file cannot be read. Try another copy.", vm.Message);
        Assert.False(vm.CanConvert);
    }

    [Fact]
    public async Task A_file_over_the_size_limit_says_so_and_offers_no_target()
    {
        var vm = Make(new InspectedFile { Name = "a.png", Format = "png", Category = "image", Length = 5_000_000_000, Error = ErrorCode.Size });

        await vm.LoadAsync("a.png");

        Assert.Equal(("The file is too large (limit 2 GB).", 0, false), (vm.Message, vm.Targets.Count, vm.CanConvert));
    }

    [Fact]
    public async Task Removing_the_file_goes_back_to_the_empty_state_and_the_neutral_accent()
    {
        var vm = Make(Png());
        await vm.LoadAsync("a.png");

        vm.Remove();

        Assert.Equal((MainState.Empty, "other", false), (vm.State, vm.Category, vm.CanConvert));
        Assert.Empty(vm.Targets);
        Assert.Empty(vm.Notices);
    }

    [Fact]
    public async Task Nothing_is_inspected_before_the_start_up_is_ready()
    {
        var ready = new TaskCompletionSource<StartupResult>();
        var calls = 0;
        var vm = new MainViewModel(new FakeInspector(_ => { calls++; return Png(); }), ready.Task, new Localizer("en"));

        var load = vm.LoadAsync("a.png");
        Assert.Equal(0, calls);

        ready.SetResult(new StartupResult(Catalog, true, 0));
        await load;
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Without_the_sandbox_the_card_shows_but_the_window_says_nothing_can_be_converted()
    {
        var vm = Make(Png(), start: new StartupResult(Catalog, false, 0));

        await vm.LoadAsync("a.png");

        Assert.Equal("Kalei cannot start its safe converter on this PC. Nothing can be converted.", vm.Message);
        Assert.False(vm.CanConvert);
        Assert.Equal("photo.png", vm.FileName);
    }

    [Fact]
    public async Task Without_the_manifests_nothing_can_be_converted()
    {
        var vm = Make(Png(), start: new StartupResult(null, true, 0));

        await vm.LoadAsync("a.png");

        Assert.Equal("Kalei cannot read its list of formats. Reinstall Kalei.", vm.Message);
        Assert.False(vm.CanConvert);
    }

    [Fact]
    public async Task A_second_drop_replaces_the_first_and_a_late_answer_is_ignored()
    {
        var first = new TaskCompletionSource<InspectedFile>();
        var vm = new MainViewModel(new AnswersByPath(new() { ["first.png"] = first.Task, ["second.png"] = Task.FromResult(Png("second.png")) }), Task.FromResult(new StartupResult(Catalog, true, 0)), new Localizer("en"));

        var a = vm.LoadAsync("first.png");
        await vm.LoadAsync("second.png");
        first.SetResult(Png("first.png"));
        await a;

        Assert.Equal("second.png", vm.FileName);
    }

    /// <summary>Answers by path, not by order: the window asks for the read on a pool thread, so which call arrives first is not fixed.</summary>
    private sealed class AnswersByPath(Dictionary<string, Task<InspectedFile>> answers) : IFileInspector
    {
        public SourceStamp? Stamp(string path) => null;

        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) => answers[path];
    }

    [Fact]
    public async Task The_property_changes_are_announced_so_that_the_window_follows()
    {
        var vm = Make(Png());
        List<string?> changed = [];
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.LoadAsync("a.png");

        Assert.Contains(nameof(MainViewModel.State), changed);
        Assert.Contains(nameof(MainViewModel.Category), changed);
        Assert.Contains(nameof(MainViewModel.CanConvert), changed);
    }

    [Theory]
    [InlineData("en", "drop.refused.shortcut", "This is a shortcut. Drop the file itself.")]
    [InlineData("it", "drop.refused.shortcut", "Questo è un collegamento. Trascina il file vero.")]
    [InlineData("en", "drop.refused.busy", "Wait for the conversion to finish.")]
    [InlineData("it", "drop.refused.busy", "Aspetta che la conversione finisca.")]
    public async Task A_refusal_says_why_and_leaves_the_state_and_the_card_alone(string language, string key, string expected)
    {
        var vm = Make(Png(), language);
        await vm.LoadAsync("C:\\x\\photo.png");
        var (state, name, chosen) = (vm.State, vm.FileName, vm.SelectedTarget);

        vm.Refuse(key);

        Assert.Equal(expected, vm.DropMessage);
        Assert.DoesNotContain("\\", vm.DropMessage);
        Assert.Equal((state, name, chosen), (vm.State, vm.FileName, vm.SelectedTarget));

        vm.Refuse(null);
        Assert.Null(vm.DropMessage);
        Assert.Equal((state, name, chosen), (vm.State, vm.FileName, vm.SelectedTarget));
    }

    [Fact]
    public async Task A_refusal_is_taken_away_by_the_next_file()
    {
        var vm = Make(Png());
        vm.Refuse("drop.refused.shortcut");
        await vm.LoadAsync("C:\\x\\photo.png");
        Assert.Null(vm.DropMessage);
    }
}
