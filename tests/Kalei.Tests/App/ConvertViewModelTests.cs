using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Core.Platform;
using Kalei.Tests.Modules;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10b: the states after Convert, tested without a window. The converter is a fake that the test finishes by hand: no timers.</summary>
public sealed class ConvertViewModelTests : IDisposable
{
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    private readonly string _folder = Directory.CreateTempSubdirectory("kalei-vm-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class Inspector(Func<SourceStamp?> stamp) : IFileInspector
    {
        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) => Task.FromResult(new InspectedFile
        {
            Name = Path.GetFileName(path),
            Length = 1_572_864,
            Format = "png",
            Category = "image",
        });

        public SourceStamp? Stamp(string path) => stamp();
    }

    private sealed class Converter : IFileConverter
    {
        public List<(string Source, string Folder, string Target)> Calls { get; } = [];

        public TaskCompletionSource<ConversionResult> Answer { get; private set; } = new();

        public IProgress<ProgressMessage>? Progress { get; private set; }

        public CancellationToken Token { get; private set; }

        private readonly List<TaskCompletionSource> _signals = [];
        private int _made;
        private int _waited;

        private TaskCompletionSource Signal(int index)
        {
            lock (_signals)
            {
                while (_signals.Count <= index)
                {
                    _signals.Add(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
                }

                return _signals[index];
            }
        }

        /// <summary>The window re-checks the file off the UI thread first, so the converter is reached a moment after Convert: wait for it (an event, not a delay).</summary>
        public Task WaitForCallAsync() => Signal(_waited++).Task.WaitAsync(TimeSpan.FromSeconds(60));

        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            Calls.Add((sourcePath, outputFolder, targetFormat));
            Progress = progress;
            Token = cancellationToken;
            Answer = new TaskCompletionSource<ConversionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Signal(_made++).TrySetResult();
            return Answer.Task;
        }
    }

    private sealed class FakeReveal : IShellReveal
    {
        public List<string> Paths { get; } = [];

        public void Reveal(string path) => Paths.Add(path);
    }

    private string Source => Path.Combine(_folder, "photo.png");

    private string MakeOutput(int bytes = 1536)
    {
        var path = Path.Combine(_folder, "photo.webp");
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private async Task<(MainViewModel Vm, Converter Converter, FakeReveal Reveal, FakeTimeProvider Clock)> ReadyAsync(string language = "en", Func<SourceStamp?>? stamp = null, ConversionLimits? limits = null)
    {
        var converter = new Converter();
        var reveal = new FakeReveal();
        var clock = new FakeTimeProvider();
        var vm = new MainViewModel(new Inspector(stamp ?? (() => new SourceStamp(1, DateTime.UnixEpoch, "png"))), Task.FromResult(new StartupResult(Catalog, true, 0)),
            new Localizer(language), converter, reveal, limits, clock);
        await vm.LoadAsync(Source);
        return (vm, converter, reveal, clock);
    }

    /// <summary>Starts a Conversion and returns once the converter has been called, with the task that ends when the Conversion does.</summary>
    private static async Task<Task> BeginAsync(MainViewModel vm, Converter converter)
    {
        var running = vm.ConvertAsync();
        await converter.WaitForCallAsync();
        return running;
    }

    private static ConversionResult Fail(ErrorCode code) => new() { Error = code };

    [Fact]
    public async Task Convert_goes_to_Converting_at_once_and_does_not_wait_for_the_Worker()
    {
        var (vm, converter, _, _) = await ReadyAsync();

        var running = vm.ConvertAsync();

        Assert.Equal(MainState.Converting, vm.State); // before the file is even re-read
        await converter.WaitForCallAsync();
        Assert.False(running.IsCompleted);
        Assert.True(vm.IsIndeterminate);
        Assert.True(vm.CanCancel);
        Assert.False(vm.CanConvert);
        Assert.Equal([(Source, _folder, "webp")], converter.Calls);

        converter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput() });
        await running;
        Assert.Equal(MainState.Done, vm.State);
    }

    [Fact]
    public async Task Done_shows_the_name_the_real_size_in_the_language_and_the_edge_of_the_Category()
    {
        var (en, enConverter, _, _) = await ReadyAsync("en");
        var running = await BeginAsync(en, enConverter);
        enConverter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput(1_572_864) });
        await running;

        Assert.Equal(("photo.webp", "1.5 MB", "Converted", EdgeSignal.Done), (en.DoneName, en.DoneSize, en.StatusText, en.Edge));
        Assert.Equal(1.0, en.ProgressValue);
        Assert.False(en.IsIndeterminate);

        var (it, itConverter, _, _) = await ReadyAsync("it");
        running = await BeginAsync(it, itConverter);
        itConverter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput(1_572_864) });
        await running;

        Assert.Equal(("1,5 MB", "Convertito"), (it.DoneSize, it.StatusText));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("it")]
    public async Task Every_error_code_has_a_message_in_both_languages_a_short_code_and_no_path(string language)
    {
        foreach (var code in Enum.GetValues<ErrorCode>().Where(c => c != ErrorCode.Cancelled))
        {
            var (vm, converter, _, _) = await ReadyAsync(language);
            var running = await BeginAsync(vm, converter);
            converter.Answer.SetResult(Fail(code));
            await running;

            Assert.Equal(MainState.Error, vm.State);
            Assert.Equal(EdgeSignal.Error, vm.Edge);
            var wire = MainViewModel.WireName(code);
            Assert.DoesNotContain("error.E_", vm.ErrorMessage); // a missing key shows the key
            Assert.NotEmpty(vm.ErrorMessage);
            Assert.Contains(wire, vm.ErrorCodeText);
            Assert.DoesNotContain(_folder, vm.ErrorMessage + vm.ErrorCodeText);
            Assert.DoesNotContain("photo", vm.ErrorMessage);
        }
    }

    [Fact]
    public async Task Retry_runs_the_same_file_and_target_again()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var first = await BeginAsync(vm, converter);
        converter.Answer.SetResult(Fail(ErrorCode.Corrupt));
        await first;

        var retry = await BeginAsync(vm, converter);
        Assert.Equal(MainState.Converting, vm.State);
        Assert.Equal(EdgeSignal.None, vm.Edge);
        converter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput() });
        await retry;

        Assert.Equal(MainState.Done, vm.State);
        Assert.Equal(2, converter.Calls.Count);
        Assert.Equal(converter.Calls[0], converter.Calls[1]);
    }

    [Fact]
    public async Task Dismiss_returns_to_the_card_with_the_format_still_chosen_and_clears_the_edge()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        converter.Answer.SetResult(Fail(ErrorCode.Crash));
        await running;

        vm.Dismiss();

        Assert.Equal((MainState.TargetChosen, "webp", EdgeSignal.None), (vm.State, vm.SelectedTarget!.Format, vm.Edge));
        Assert.True(vm.CanConvert);
    }

    [Fact]
    public async Task Convert_another_returns_to_the_Drop_zone_and_clears_the_edge()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        converter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput() });
        await running;

        vm.ConvertAnother();

        Assert.Equal((MainState.Empty, EdgeSignal.None, ""), (vm.State, vm.Edge, vm.DoneName));
    }

    [Fact]
    public async Task The_same_window_can_convert_a_second_file_after_Done()
    {
        var (vm, converter, _, clock) = await ReadyAsync();
        for (var round = 0; round < 3; round++)
        {
            var running = await BeginAsync(vm, converter);
            converter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput() });
            await running;
            Assert.Equal(MainState.Done, vm.State);

            vm.ConvertAnother();
            Assert.Equal(MainState.Empty, vm.State);
            clock.Advance(MainViewModel.Debounce); // a second drop right after the first would wait for the debounce, and this clock moves by hand
            await vm.LoadAsync(Source);
            Assert.Equal(MainState.TargetChosen, vm.State);
        }
    }

    private sealed class Throwing : IFileConverter
    {
        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null) =>
            throw new InvalidOperationException("C:\\secret\\photo.png");
    }

    [Fact]
    public async Task An_unexpected_exception_ends_in_Error_not_in_a_window_stuck_converting_and_shows_no_path()
    {
        var vm = new MainViewModel(new Inspector(() => null), Task.FromResult(new StartupResult(Catalog, true, 0)), new Localizer("en"), new Throwing());
        await vm.LoadAsync(Source);

        await vm.ConvertAsync();

        Assert.Equal(MainState.Error, vm.State);
        Assert.Contains("E_CRASH", vm.ErrorCodeText);
        Assert.DoesNotContain("secret", vm.ErrorMessage + vm.ErrorCodeText + vm.AssertiveAnnouncement);
    }

    [Fact]
    public async Task Cancel_goes_through_Cancelling_and_back_to_the_card_with_no_error()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);

        vm.Cancel();

        Assert.Equal(MainState.Cancelling, vm.State);
        Assert.True(converter.Token.IsCancellationRequested);
        Assert.False(vm.CanCancel);
        Assert.Equal("Stopping…", vm.StatusText);

        converter.Answer.SetResult(Fail(ErrorCode.Cancelled));
        await running;

        Assert.Equal((MainState.TargetChosen, EdgeSignal.None, ""), (vm.State, vm.Edge, vm.ErrorMessage));
        Assert.True(vm.CanConvert);
    }

    [Fact]
    public async Task A_Worker_killed_after_the_grace_still_ends_as_cancelled_not_as_an_error()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        vm.Cancel();

        converter.Answer.SetResult(Fail(ErrorCode.Crash)); // whatever the Worker's last word was: the user asked to stop
        await running;

        Assert.Equal(MainState.TargetChosen, vm.State);
    }

    [Fact]
    public async Task A_Conversion_that_finished_before_the_Cancel_arrived_shows_Done()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        vm.Cancel();

        converter.Answer.SetResult(new ConversionResult { OutputPath = MakeOutput() });
        await running;

        Assert.Equal(MainState.Done, vm.State);
    }

    [Fact]
    public async Task While_converting_a_new_file_and_a_second_Convert_are_ignored()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);

        await vm.LoadAsync(Path.Combine(_folder, "other.png"));
        await vm.ConvertAsync();
        vm.Remove();

        Assert.Equal(MainState.Converting, vm.State);
        Assert.Single(converter.Calls);
        Assert.Equal("photo.png", vm.FileName);

        converter.Answer.SetResult(Fail(ErrorCode.Io));
        await running;
    }

    [Fact]
    public async Task Show_in_folder_gives_the_shell_only_the_path_the_Conversion_returned()
    {
        var (vm, converter, reveal, _) = await ReadyAsync();
        vm.ShowInFolder();
        Assert.Empty(reveal.Paths);

        var running = await BeginAsync(vm, converter);
        var output = MakeOutput();
        converter.Answer.SetResult(new ConversionResult { OutputPath = output });
        await running;
        vm.ShowInFolder();

        Assert.Equal([output], reveal.Paths);
    }

    [Fact]
    public async Task Progress_is_untrusted_and_throttled()
    {
        var (vm, converter, _, clock) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        var raised = 0;
        vm.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(MainViewModel.ProgressValue) ? 1 : 0;
        void Send(double? fraction = null, long? bytes = null) => converter.Progress!.Report(new ProgressMessage { Fraction = fraction, Bytes = bytes });

        Send(); // a heartbeat: still no number
        Assert.True(vm.IsIndeterminate);

        Send(fraction: 0.10);
        Assert.False(vm.IsIndeterminate);
        Assert.Equal(0.10, vm.ProgressValue);

        clock.Advance(TimeSpan.FromMilliseconds(50)); // under 100 ms since the last one: dropped
        Send(fraction: 0.20);
        Assert.Equal(0.10, vm.ProgressValue);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        Send(fraction: 0.20);
        Assert.Equal(0.20, vm.ProgressValue);

        clock.Advance(TimeSpan.FromMilliseconds(200)); // backwards, not finite, out of range
        Send(fraction: 0.05);
        Send(fraction: double.NaN);
        Send(fraction: double.PositiveInfinity); // clamped to 1 is a number, but infinity is not finite: ignored
        Assert.Equal(0.20, vm.ProgressValue);
        Send(fraction: 7);
        Assert.Equal(1.0, vm.ProgressValue); // clamped

        clock.Advance(TimeSpan.FromMilliseconds(200));
        var before = raised;
        Send(fraction: 1.0); // not forward
        Assert.Equal(before, raised);

        vm.Cancel();
        converter.Answer.SetResult(Fail(ErrorCode.Cancelled));
        await running;
        Send(fraction: 0.9); // after the end: ignored
        Assert.Equal(MainState.TargetChosen, vm.State);
    }

    [Fact]
    public async Task Bytes_count_as_progress_and_a_slow_Worker_still_updates_once_a_second()
    {
        var (vm, converter, _, clock) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        void Send(double? fraction = null, long? bytes = null) => converter.Progress!.Report(new ProgressMessage { Fraction = fraction, Bytes = bytes });

        Send(bytes: 786_432); // half of the 1.5 MB file
        Assert.Equal(0.5, vm.ProgressValue);

        clock.Advance(TimeSpan.FromMilliseconds(300)); // moved by less than a whole percent, not yet a second: dropped
        Send(fraction: 0.5004);
        Assert.Equal(0.5, vm.ProgressValue);

        clock.Advance(TimeSpan.FromMilliseconds(800)); // a second since the last shown value: shown although the percent is the same
        Send(fraction: 0.5004);
        Assert.Equal(0.5004, vm.ProgressValue);

        vm.Cancel();
        converter.Answer.SetResult(Fail(ErrorCode.Cancelled));
        await running;
    }

    [Fact]
    public async Task A_Source_that_changed_or_vanished_sends_the_window_back_to_the_Drop_zone_with_a_message()
    {
        foreach (var later in new SourceStamp?[] { null, new SourceStamp(2, DateTime.UnixEpoch, "png"), new SourceStamp(1, DateTime.UnixEpoch.AddSeconds(1), "png"), new SourceStamp(1, DateTime.UnixEpoch, "jpg") })
        {
            var stamps = new Queue<SourceStamp?>([new SourceStamp(1, DateTime.UnixEpoch, "png"), later]);
            var (vm, converter, _, _) = await ReadyAsync(stamp: stamps.Dequeue);

            await vm.ConvertAsync();

            Assert.Equal(MainState.Empty, vm.State);
            Assert.Equal("The file changed or was moved. Drop it again.", vm.DropMessage);
            Assert.Empty(converter.Calls);
        }
    }

    [Fact]
    public async Task An_unchanged_Source_converts_and_a_new_file_clears_the_message()
    {
        var (vm, converter, _, _) = await ReadyAsync();
        var running = await BeginAsync(vm, converter);
        Assert.Single(converter.Calls);
        converter.Answer.SetResult(Fail(ErrorCode.Io));
        await running;
        Assert.Null(vm.DropMessage);
    }

    [Fact]
    public async Task Limits_in_the_messages_come_from_the_limits_in_use_in_the_language_of_the_window()
    {
        var limits = new ConversionLimits { MaxImageBytes = 1_610_612_736, MaxPixels = 100_000_000, WorkerMemoryBytes = 1_073_741_824 };
        var expected = new Dictionary<ErrorCode, (string En, string It)>
        {
            [ErrorCode.Size] = ("The file is too large (limit 1.5 GB).", "Il file è troppo grande (limite 1,5 GB)."),
            [ErrorCode.Pixels] = ("The picture is too large (limit 100 megapixels).", "L'immagine è troppo grande (limite 100 megapixel)."),
            [ErrorCode.Mem] = ("The conversion needed more memory than allowed (limit 1 GB).", "La conversione ha richiesto più memoria del consentito (limite 1 GB)."),
            [ErrorCode.Time] = ("The conversion took too long (limit 2 minutes).", "La conversione ha richiesto troppo tempo (limite 2 minuti).") // the file is 1.5 MB: 2 minutes
        };
        foreach (var (code, (en, it)) in expected)
        {
            foreach (var (language, text) in new[] { ("en", en), ("it", it) })
            {
                var (vm, converter, _, _) = await ReadyAsync(language, limits: limits);
                var running = await BeginAsync(vm, converter);
                converter.Answer.SetResult(Fail(code));
                await running;

                Assert.Equal(text, vm.ErrorMessage);
                Assert.DoesNotContain("Settings", vm.ErrorMessage); // no Settings screen exists yet (owner decision)
            }
        }
    }

    [Fact]
    public async Task The_card_of_a_file_over_the_limit_names_the_limit()
    {
        var (en, _, _, _) = await ReadyAsyncOversized("en");
        var (it, _, _, _) = await ReadyAsyncOversized("it");

        Assert.Equal(("The file is too large (limit 2 GB).", "Il file è troppo grande (limite 2 GB)."), (en.Message, it.Message));
    }

    private async Task<(MainViewModel Vm, Converter Converter, FakeReveal Reveal, FakeTimeProvider Clock)> ReadyAsyncOversized(string language)
    {
        var converter = new Converter();
        var vm = new MainViewModel(new OversizedInspector(), Task.FromResult(new StartupResult(Catalog, true, 0)), new Localizer(language), converter);
        await vm.LoadAsync(Source);
        return (vm, converter, new FakeReveal(), new FakeTimeProvider());
    }

    private sealed class OversizedInspector : IFileInspector
    {
        public SourceStamp? Stamp(string path) => null;

        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) =>
            Task.FromResult(new InspectedFile { Name = "big.png", Length = 3L * 1024 * 1024 * 1024, Format = "png", Category = "image", Error = ErrorCode.Size });
    }
}
