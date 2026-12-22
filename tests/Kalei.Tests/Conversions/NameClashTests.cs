using System.Runtime.Versioning;
using System.Security.Cryptography;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Platform;
using Kalei.Tests.Broker;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>
/// Ticket 15: the "ask" mode decides a name clash before any Worker or Output file exists, and never offers Replace. The default (no rule) is
/// the automatic <c>name (1).ext</c> of ticket 08. Real Windows sandbox with the scripted Worker, like <see cref="ConversionRunnerTests"/>.
/// </summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class NameClashTests(SandboxFixture sandbox) : IDisposable
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(90);

    private readonly TempFolder _root = new();

    private static string FakeWorkerExe => Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe");

    private string JournalFolder => _root.Combine("data", "journal");

    public void Dispose() => _root.Dispose();

    private sealed class CountingLauncher(ISandboxLauncher inner) : ISandboxLauncher
    {
        public int Started { get; private set; }

        public IWorkerProcess Start(WorkerStart start)
        {
            Started++;
            return inner.Start(start);
        }
    }

    private static ClashRule Rule(ClashAnswer answer, bool all, List<ClashQuestion> asked) =>
        new((question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(new ClashReply(answer, all));
        });

    private (ConversionRunner Runner, CountingLauncher Launcher) Runner()
    {
        Directory.CreateDirectory(JournalFolder);
        var launcher = new CountingLauncher(sandbox.Launcher(FakeWorkerExe, "write:result"));
        return (new ConversionRunner(launcher, FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), new ConversionLimits()), launcher);
    }

    private string Source() => PngFile.Make(_root.Path);

    private void Taken(string name = "photo.webp") => File.WriteAllText(Path.Combine(_root.Path, name), "already here");

    private void AssertFolder(params string[] files)
    {
        Assert.Equal(files.Order(), Directory.GetFiles(_root.Path).Select(Path.GetFileName).Order());
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void NameTaken_counts_a_file_a_folder_and_a_missing_folder_correctly()
    {
        var source = Source();
        Assert.False(FileBroker.NameTaken(_root.Path, source, "webp"));

        Taken();
        Assert.True(FileBroker.NameTaken(_root.Path, source, "webp"));

        File.Delete(Path.Combine(_root.Path, "photo.webp"));
        Directory.CreateDirectory(Path.Combine(_root.Path, "photo.webp"));
        Assert.True(FileBroker.NameTaken(_root.Path, source, "webp")); // a folder holds the name too

        Assert.False(FileBroker.NameTaken(_root.Combine("not-here"), source, "webp")); // the Broker will say E_IO
    }

    [Fact]
    public void NameTaken_counts_a_dangling_link_as_taken_like_Commit_does()
    {
        var source = Source();
        Assert.SkipUnless(ReparsePoints.TryFileSymlink(Path.Combine(_root.Path, "photo.webp"), _root.Combine("nowhere.bin")), "no symbolic link privilege");

        Assert.True(FileBroker.NameTaken(_root.Path, source, "webp"));
    }

    [Fact]
    public async Task The_default_without_a_rule_is_still_the_automatic_number_and_asks_nobody()
    {
        Taken();
        var (runner, _) = Runner();

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(Path.Combine(_root.Path, "photo (1).webp"), result.OutputPath);
        AssertFolder("photo (1).webp", "photo.png", "photo.webp");
    }

    [Fact]
    public async Task Ask_with_no_clash_asks_nothing_and_converts()
    {
        var asked = new List<ClashQuestion>();
        var (runner, _) = Runner();

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.Skip, false, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Empty(asked);
        Assert.Equal(Path.Combine(_root.Path, "photo.webp"), result.OutputPath);
    }

    [Fact]
    public async Task Keep_both_converts_and_keeps_the_existing_file()
    {
        Taken();
        var asked = new List<ClashQuestion>();
        var (runner, _) = Runner();

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.KeepBoth, false, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(Path.Combine(_root.Path, "photo (1).webp"), result.OutputPath);
        Assert.Equal("already here", File.ReadAllText(Path.Combine(_root.Path, "photo.webp")));
        var question = Assert.Single(asked);
        Assert.Equal("photo.webp", question.OutputName);
        Assert.Equal(_root.Path, question.Folder);
        AssertFolder("photo (1).webp", "photo.png", "photo.webp");
    }

    [Fact]
    public async Task Skip_starts_no_Worker_and_writes_nothing_and_leaves_the_Source_untouched()
    {
        Taken();
        var source = Source();
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
        var (runner, launcher) = Runner();
        var asked = new List<ClashQuestion>();

        var result = await runner.ConvertAsync(source, _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.Skip, false, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Skipped);
        Assert.False(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Null(result.OutputPath);
        Assert.Equal(0, launcher.Started);
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
        AssertFolder("photo.png", "photo.webp");
    }

    [Fact]
    public async Task The_question_is_asked_before_any_Worker_or_Output_file_exists()
    {
        Taken();
        var (runner, launcher) = Runner();
        var rule = new ClashRule((_, _) =>
        {
            Assert.Equal(0, launcher.Started);
            Assert.Empty(Directory.GetFiles(JournalFolder));
            Assert.DoesNotContain(Directory.GetFiles(_root.Path), f => f.EndsWith(".tmp", StringComparison.Ordinal));
            return Task.FromResult(new ClashReply(ClashAnswer.Skip, false));
        });

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Skipped);
    }

    [Fact]
    public async Task Apply_to_all_is_asked_once_for_one_rule_and_a_new_rule_asks_again()
    {
        Taken();
        var asked = new List<ClashQuestion>();
        var (runner, launcher) = Runner();
        var rule = Rule(ClashAnswer.Skip, true, asked);
        var none = new Dictionary<string, System.Text.Json.JsonElement>();

        var first = await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        var second = await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        var other = await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, Rule(ClashAnswer.Skip, true, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(first.Skipped);
        Assert.True(second.Skipped);
        Assert.True(other.Skipped);
        Assert.Equal(2, asked.Count); // the first rule once, the second rule once
        Assert.Equal(0, launcher.Started);
    }

    [Fact]
    public async Task Without_Apply_to_all_every_clash_is_asked()
    {
        Taken();
        var asked = new List<ClashQuestion>();
        var (runner, _) = Runner();
        var rule = Rule(ClashAnswer.Skip, false, asked);
        var none = new Dictionary<string, System.Text.Json.JsonElement>();

        await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task The_question_says_whether_more_files_follow()
    {
        Taken();
        var asked = new List<ClashQuestion>();
        var (runner, _) = Runner();
        var rule = Rule(ClashAnswer.Skip, false, asked);
        var none = new Dictionary<string, System.Text.Json.JsonElement>();

        await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);
        rule.Remaining = 3;
        await runner.ConvertAsync(Source(), _root.Path, "webp", none, TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.False(asked[0].MoreFiles);
        Assert.True(asked[1].MoreFiles);
    }

    [Fact]
    public async Task A_file_created_after_the_answer_is_never_replaced_it_takes_the_next_number()
    {
        Taken();
        var (runner, _) = Runner();
        var rule = new ClashRule((_, _) =>
        {
            Taken("photo (1).webp"); // somebody else makes the number Keep both would have taken
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, false));
        });

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(_root.Path, "photo (2).webp"), result.OutputPath);
        Assert.Equal("already here", File.ReadAllText(Path.Combine(_root.Path, "photo (1).webp")));
        AssertFolder("photo (1).webp", "photo (2).webp", "photo.png", "photo.webp");
    }

    [Fact]
    public async Task A_clash_that_appears_after_the_check_is_renamed_without_asking_again()
    {
        var (runner, launcher) = Runner();
        var asked = new List<ClashQuestion>();
        var rule = Rule(ClashAnswer.Skip, false, asked);
        var source = Source();
        // No clash when the runner looks; the name is taken while the Worker has started (the launcher counts the start).
        var racing = new ConversionRunner(new HookLauncher(launcher, () => Taken()), FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), new ConversionLimits());

        var result = await racing.ConvertAsync(source, _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Empty(asked);
        Assert.Equal(Path.Combine(_root.Path, "photo (1).webp"), result.OutputPath);
        Assert.Equal("already here", File.ReadAllText(Path.Combine(_root.Path, "photo.webp")));
    }

    private sealed class HookLauncher(ISandboxLauncher inner, Action onStart) : ISandboxLauncher
    {
        public IWorkerProcess Start(WorkerStart start)
        {
            onStart();
            return inner.Start(start);
        }
    }

    [Fact]
    public async Task The_Source_deleted_while_the_question_is_open_ends_as_E_IO_with_nothing_left()
    {
        Taken();
        var source = Source();
        var (runner, launcher) = Runner();
        var rule = new ClashRule((_, _) =>
        {
            File.Delete(source);
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, false));
        });

        var result = await runner.ConvertAsync(source, _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Io, result.Error);
        Assert.Equal(0, launcher.Started);
        AssertFolder("photo.webp");
    }

    [Fact]
    public async Task The_Source_changed_into_another_Format_while_the_question_is_open_is_E_FORMAT()
    {
        Taken();
        var source = Source();
        var (runner, launcher) = Runner();
        var rule = new ClashRule((_, _) =>
        {
            File.WriteAllText(source, "this is plain text, not a picture any more");
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, false));
        });

        var result = await runner.ConvertAsync(source, _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Format, result.Error);
        Assert.Equal(0, launcher.Started);
        AssertFolder("photo.png", "photo.webp");
    }

    [Fact]
    public async Task The_Source_grown_over_the_limit_while_the_question_is_open_is_E_SIZE()
    {
        Taken();
        var source = Source();
        var (runner, launcher) = Runner();
        var limits = new ConversionLimits();
        runner = new ConversionRunner(launcher, FakeWorker.FakeCatalog.Create(), new BuiltinWorkerTests.NoLog(), new ConversionJournal(JournalFolder), limits with { MaxImageBytes = 300_000 });
        var rule = new ClashRule((_, _) =>
        {
            using var stream = new FileStream(source, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(new byte[200_000]);
            return Task.FromResult(new ClashReply(ClashAnswer.KeepBoth, false));
        });

        var result = await runner.ConvertAsync(source, _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Size, result.Error);
        Assert.Equal(0, launcher.Started);
    }

    [Fact]
    public async Task Cancelling_while_the_question_is_open_ends_as_cancelled_with_nothing_left()
    {
        Taken();
        using var cancel = new CancellationTokenSource();
        var (runner, launcher) = Runner();
        var rule = new ClashRule(async (_, token) =>
        {
            await cancel.CancelAsync();
            token.ThrowIfCancellationRequested();
            return new ClashReply(ClashAnswer.KeepBoth, false);
        });

        var result = await runner.ConvertAsync(Source(), _root.Path, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), cancel.Token, null, rule).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Cancelled, result.Error);
        Assert.Equal(0, launcher.Started);
        AssertFolder("photo.png", "photo.webp");
    }

    [Fact]
    public async Task A_chosen_folder_that_is_not_the_Source_folder_receives_the_Output_and_a_clash_is_looked_for_there()
    {
        var chosen = Directory.CreateDirectory(_root.Combine("chosen")).FullName;
        File.WriteAllText(Path.Combine(chosen, "photo.webp"), "already here");
        var asked = new List<ClashQuestion>();
        var (runner, _) = Runner();

        var result = await runner.ConvertAsync(Source(), chosen, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.KeepBoth, false, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(chosen, "photo (1).webp"), result.OutputPath);
        Assert.Equal(chosen, Assert.Single(asked).Folder);
        Assert.False(File.Exists(Path.Combine(_root.Path, "photo.webp")));
    }

    [Fact]
    public async Task A_chosen_folder_that_was_removed_is_E_IO_with_no_question_and_nothing_left()
    {
        var (runner, launcher) = Runner();
        var asked = new List<ClashQuestion>();

        var result = await runner.ConvertAsync(Source(), _root.Combine("gone"), "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.Skip, false, asked)).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Io, result.Error);
        Assert.Empty(asked);
        Assert.Equal(0, launcher.Started);
        AssertFolder("photo.png");
    }

    [Fact]
    public async Task A_deep_chosen_folder_works_through_the_runner()
    {
        var deep = Path.Combine(_root.Path, new string('d', 90), new string('e', 90), new string('f', 90));
        Directory.CreateDirectory(deep);
        Assert.True(deep.Length > 260);
        File.WriteAllText(Path.Combine(deep, "photo.webp"), "already here");
        var (runner, _) = Runner();

        var result = await runner.ConvertAsync(Source(), deep, "webp", new Dictionary<string, System.Text.Json.JsonElement>(), TestContext.Current.CancellationToken, null, Rule(ClashAnswer.KeepBoth, false, [])).WaitAsync(Watchdog, TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(deep, "photo (1).webp"), result.OutputPath);
    }

    [Fact]
    public async Task Two_Conversions_at_once_put_one_question_at_a_time_and_Apply_to_all_spares_the_second()
    {
        var asked = 0;
        var inside = 0;
        var overlapped = false;
        var first = new TaskCompletionSource<ClashReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rule = new ClashRule(async (_, _) =>
        {
            overlapped |= Interlocked.Increment(ref inside) > 1;
            Interlocked.Increment(ref asked);
            var reply = await first.Task;
            Interlocked.Decrement(ref inside);
            return reply;
        });

        var one = rule.DecideAsync("a.webp", _root.Path, TestContext.Current.CancellationToken);
        var two = rule.DecideAsync("b.webp", _root.Path, TestContext.Current.CancellationToken);
        first.SetResult(new ClashReply(ClashAnswer.Skip, true));

        Assert.Equal([ClashAnswer.Skip, ClashAnswer.Skip], await Task.WhenAll(one, two).WaitAsync(Watchdog, TestContext.Current.CancellationToken));
        Assert.Equal(1, asked);
        Assert.False(overlapped);
    }
}
