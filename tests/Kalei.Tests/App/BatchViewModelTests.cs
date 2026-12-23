using System.Collections.Concurrent;
using System.Text;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 14b on the ViewModel: the real scan of real files, the real Batch runner, a converter the test writes.</summary>
public sealed class BatchViewModelTests : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60);

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    internal sealed class Converter(Func<string, CancellationToken, Task<ConversionResult>>? run = null) : IFileConverter
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public Func<string, CancellationToken, Task<ConversionResult>>? Run { get; set; } = run;

        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            Calls.Enqueue(Path.GetFileName(sourcePath));
            return Run?.Invoke(sourcePath, cancellationToken)
                ?? Task.FromResult(new ConversionResult { OutputPath = Path.Combine(outputFolder, Path.GetFileNameWithoutExtension(sourcePath) + "." + targetFormat) });
        }
    }

    private sealed class NoInspector : IFileInspector
    {
        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) => Task.FromResult(new InspectedFile { Name = Path.GetFileName(path) });

        public SourceStamp? Stamp(string path) => null;
    }

    private static MainViewModel Make(IFileConverter? converter = null, ModuleCatalog? catalog = null, ConversionLimits? limits = null, Task<StartupResult>? ready = null) =>
        new(new NoInspector(), ready ?? Task.FromResult(new StartupResult(catalog ?? WindowFixture.Catalog, true, 0)), new Localizer("en"), converter ?? new Converter(), limits: limits);

    private string Sample(string name, string sample = "png/valid.png")
    {
        var path = _root.Combine(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Samples.Path(sample), path);
        return path;
    }

    private string Text(string name)
    {
        var path = _root.Combine(name);
        File.WriteAllText(path, "not a picture");
        return path;
    }

    private static BatchRow Row(MainViewModel vm, string name) => vm.Rows.Single(r => r.Name == name);

    private static ConversionResult Fails => new() { Error = ErrorCode.Corrupt };

    [Fact]
    public async Task Files_and_a_folder_become_rows_with_their_status_and_one_target_list()
    {
        Sample(Path.Combine("photos", "sub", "c.png"));
        var vm = Make();

        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.jpg", "jpg/valid.jpg"), Text("notes.txt"), _root.Combine("photos")]);

        Assert.True(vm.IsBatch);
        Assert.False(vm.IsCard);
        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Equal(["webp", "png", "jpg", "tiff"], vm.Targets.Select(t => t.Format).ToArray());
        Assert.Equal("webp", vm.SelectedTarget!.Format);
        Assert.Equal(("Files: 4", "image"), (vm.BatchCount, vm.Category));
        Assert.Equal("Queued", Row(vm, "a.png").Text);
        Assert.Equal("Queued", Row(vm, Path.Combine("photos", "sub", "c.png")).Text);
        Assert.Equal("notes.txt, Skipped, Unsupported format", Row(vm, "notes.txt").AccessibleName);
        Assert.Equal("Convert all", vm.ConvertLabel);
        Assert.True(vm.CanConvert);
        Assert.Equal(EdgeSignal.None, vm.Edge);
    }

    [Fact]
    public async Task A_run_with_no_failure_ends_with_the_Done_edge_and_the_summary()
    {
        var vm = Make();
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png"), Text("notes.txt")]);

        await vm.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(MainState.TargetChosen, vm.State);
        Assert.Equal((EdgeSignal.Done, "Converted: 2. Skipped: 1"), (vm.Edge, vm.Summary));
        Assert.Equal((1.0, true, false), (vm.ProgressValue, vm.HasSuccess, vm.CanRetry));
        Assert.Equal("Converted", Row(vm, "a.png").Text);
        Assert.NotNull(Row(vm, "a.png").OutputPath);
        Assert.Equal(vm.Summary, vm.PoliteAnnouncement);
        Assert.Equal("", vm.AssertiveAnnouncement);
    }

    [Fact]
    public async Task A_failed_file_gives_the_error_edge_its_message_on_the_row_and_Retry_runs_it_alone()
    {
        var converter = new Converter();
        converter.Run = (path, _) => Task.FromResult(Path.GetFileName(path) == "b.png" ? Fails : new ConversionResult { OutputPath = path + ".webp" });
        var vm = Make(converter);
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);

        await vm.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal((EdgeSignal.Error, "Converted: 1. 1 failed"), (vm.Edge, vm.Summary));
        // The code before the sentence: a row that is cut short loses the end of the sentence, never the code.
        Assert.Equal("Failed · E_CORRUPT · The file is damaged. Try another copy.", Row(vm, "b.png").Text);
        Assert.Equal("b.png, Failed, The file is damaged. Try another copy. Error code E_CORRUPT", Row(vm, "b.png").AccessibleName);
        Assert.Equal((true, "Retry (1)", vm.Summary), (vm.CanRetry, vm.RetryBatchLabel, vm.AssertiveAnnouncement));

        converter.Run = null;
        converter.Calls.Clear();
        await vm.RetryBatchAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(["b.png"], converter.Calls.ToArray());
        Assert.Equal((EdgeSignal.Done, "Converted: 2"), (vm.Edge, vm.Summary));
    }

    [Fact]
    public async Task Cancel_all_leaves_cancelled_rows_no_edge_and_Retry_takes_them_up()
    {
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var converter = new Converter(async (_, token) =>
        {
            called.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new ConversionResult();
        });
        var vm = Make(converter);
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png"), Sample("c.png")]);

        var run = vm.ConvertAsync();
        await called.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.Equal((MainState.Converting, "Converting…", "Cancel all"), (vm.State, vm.PoliteAnnouncement, vm.CancelLabel));
        await vm.LoadBatchAsync([Sample("d.png")]); // refused while it runs
        Assert.Equal(3, vm.Rows.Count);
        vm.Cancel();
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal((EdgeSignal.None, "No file converted. Cancelled: 3"), (vm.Edge, vm.Summary));
        Assert.All(vm.Rows, r => Assert.Equal("Cancelled", r.Text));
        Assert.Equal((true, "Retry (3)"), (vm.CanRetry, vm.RetryBatchLabel));
    }

    [Fact]
    public async Task Another_target_after_a_run_takes_Retry_away_and_Convert_all_runs_every_file_again()
    {
        var converter = new Converter((_, _) => Task.FromResult(Fails));
        var vm = Make(converter);
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);
        await vm.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        vm.SelectedTarget = vm.Targets.First(t => t.Format == "jpg");

        Assert.False(vm.CanRetry);
        converter.Calls.Clear();
        await vm.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        Assert.Equal(2, converter.Calls.Count);
    }

    [Fact]
    public async Task Every_clash_declined_says_that_nothing_was_converted()
    {
        var vm = Make(new Converter((_, _) => Task.FromResult(new ConversionResult { Skipped = true })));
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);

        await vm.ConvertAsync().WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal((EdgeSignal.Done, "No file converted. Skipped: 2", false), (vm.Edge, vm.Summary, vm.HasSuccess));
        Assert.Equal("Skipped · Name already used", Row(vm, "a.png").Text);
    }

    [Fact]
    public async Task Above_the_limit_nothing_starts_and_the_Drop_zone_says_why()
    {
        var converter = new Converter();
        var vm = Make(converter, limits: new ConversionLimits { MaxBatchFiles = 1 });

        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);

        Assert.Equal((MainState.Empty, false, "Too many files (limit 1). Nothing was converted."), (vm.State, vm.IsBatch, vm.DropMessage));
        await vm.ConvertAsync();
        Assert.Empty(converter.Calls);
    }

    [Fact]
    public async Task An_empty_folder_goes_back_to_the_Drop_zone()
    {
        var vm = Make();
        Directory.CreateDirectory(_root.Combine("empty"));

        await vm.LoadBatchAsync([_root.Combine("empty")]);

        Assert.Equal((MainState.Empty, "No files found."), (vm.State, vm.DropMessage));
    }

    [Fact]
    public async Task Files_with_no_common_Format_and_files_that_cannot_be_converted_have_their_own_message_and_no_Convert()
    {
        // The shipped manifests are images only, where any two files have a Format in common: a made-up pair of pairs shows the other case.
        var split = new ModuleCatalog([ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes("""
            {
              "id": "images", "version": "1.0.0", "protocol": 1, "worker": "Kalei.FakeWorker",
              "formats": {
                "png":  { "category": "image", "read": true, "write": true }, "webp": { "category": "image", "read": true, "write": true },
                "gif":  { "category": "image", "read": true, "write": false }, "tiff": { "category": "image", "read": true, "write": true }
              },
              "pairs": [ { "from": "png", "to": "webp", "options": [] }, { "from": "gif", "to": "tiff", "options": [] } ],
              "options": {}
            }
            """))]);
        var vm = Make(catalog: split);
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.gif", "gif/valid.gif")]);
        Assert.Equal((2, "These files have no format in common. Convert them in separate groups.", false, false), (vm.Rows.Count, vm.Message, vm.HasTargets, vm.CanConvert));

        await vm.LoadBatchAsync([Text("a.txt"), Text("b.txt")]);
        Assert.Equal((2, "None of these files can be converted.", false), (vm.Rows.Count, vm.Message, vm.CanConvert));
    }

    [Fact]
    public async Task Without_the_safe_converter_no_file_is_looked_at()
    {
        var vm = Make(ready: Task.FromResult(new StartupResult(WindowFixture.Catalog, false, 0)));

        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);

        Assert.Equal((MainState.Empty, false), (vm.State, vm.IsBatch));
        Assert.StartsWith("Kalei cannot start its safe converter", vm.DropMessage);
    }

    [Fact]
    public async Task Remove_and_closing_while_the_files_are_looked_for_end_the_search()
    {
        var ready = new TaskCompletionSource<StartupResult>();
        var vm = Make(ready: ready.Task);
        var loading = vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);
        vm.Remove();
        var second = vm.LoadBatchAsync([Sample("c.png"), Sample("d.png")]);
        await vm.StopAsync();

        ready.SetResult(new StartupResult(WindowFixture.Catalog, true, 0));
        await Task.WhenAll(loading, second).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal((MainState.Empty, false, 0), (vm.State, vm.IsBatch, vm.Rows.Count));
    }

    [Fact]
    public async Task Stop_cancels_the_run_and_returns_only_when_the_Conversions_have_ended()
    {
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var converter = new Converter(async (_, token) =>
        {
            called.TrySetResult();
            await release.Task; // the Core taking its time to end a Worker
            Assert.True(token.IsCancellationRequested);
            return new ConversionResult { Error = ErrorCode.Cancelled };
        });
        var vm = Make(converter);
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);
        var run = vm.ConvertAsync();
        await called.Task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        var stopping = vm.StopAsync();
        Assert.False(stopping.IsCompleted);
        release.SetResult();
        await stopping.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.False(vm.IsWorking);
        await run.WaitAsync(Watchdog, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_single_file_after_a_Batch_shows_its_card_and_only_its_targets()
    {
        var vm = Make();
        await vm.LoadBatchAsync([Sample("a.png"), Sample("b.png")]);

        await vm.LoadAsync(Sample("c.png"), chosen: true);

        Assert.Equal((false, true, 0), (vm.IsBatch, vm.IsCard, vm.Rows.Count));
        Assert.Empty(vm.Targets);
    }
}
