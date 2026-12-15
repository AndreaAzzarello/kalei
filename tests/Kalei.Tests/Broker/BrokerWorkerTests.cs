using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Kalei.Core.Broker;
using Kalei.Core.Ipc;
using Kalei.Tests.Ipc;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Broker;

/// <summary>
/// W16, the Output half (ticket 08): the Broker, the real Windows sandbox launcher and a scripted Worker that writes to the
/// inherited Output handle. Whatever the Worker does, no partial file and no entry is left, and a success leaves one file.
/// </summary>
[SupportedOSPlatform("windows")]
[Collection(SandboxTests.Name)]
public sealed class BrokerWorkerTests(SandboxFixture sandbox) : IDisposable
{
    private sealed class Catalog : IModuleCatalog
    {
        public bool HasModule(string id, string version) => id == "images" && version == "1.0.0";

        public bool HasFormat(string id) => id is "png" or "webp";
    }

    private readonly TempFolder _root = new();

    private static string FakeWorkerExe => Path.Combine(AppContext.BaseDirectory, "Kalei.FakeWorker.exe");

    private string OutputFolder => _root.Combine("out");

    private string JournalFolder => _root.Combine("data", "journal");

    public void Dispose() => _root.Dispose();

    private async Task<(RequestOutcome Outcome, string? Final, bool SourceUnchanged)> ConvertAsync(string kind, TimeSpan? cancelAfter = null)
    {
        Directory.CreateDirectory(OutputFolder);
        var source = PngFile.Make(_root.Path);
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
        using var job = new FileBroker(new ConversionJournal(JournalFolder)).Open(source, OutputFolder, "png", "webp");
        var session = new WorkerSession(sandbox.Launcher(FakeWorkerExe, $"write:{kind}"), new Catalog(), new BuiltinWorkerTests.NoLog(), WatchdogTimes.Default);
        var request = new ConvertMessage
        {
            From = "png",
            To = "webp",
            Source = (int)job.Source.DangerousGetHandle(),
            Output = (int)job.Output.DangerousGetHandle(),
            Options = [],
            Limits = new ConvertLimits { Pixels = 250_000_000, Depth = 64, YamlAliases = 100, ExpansionRatio = 100, UncompressedBytes = 1_073_741_824 },
        };
        using var cancel = new CancellationTokenSource();
        if (cancelAfter is { } after)
        {
            cancel.CancelAfter(after);
        }

        var outcome = await session.RunAsync(
            request,
            new RequestOptions { Timeout = TimeSpan.FromMinutes(2), SourceSize = job.SourceLength, Handles = [job.Source, job.Output] },
            null,
            cancel.Token);

        // What the Queue does: the Worker is gone (the session ends it), so the files can be closed, renamed or removed.
        string? final = outcome.Succeeded ? job.Commit(((ResultMessage)outcome.Answer!).OutputBytes) : null;
        job.Abort();
        return (outcome, final, before == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
    }

    private void AssertNoPartialFile()
    {
        Assert.Empty(Directory.GetFileSystemEntries(OutputFolder));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public async Task A_Worker_in_the_sandbox_reads_the_Source_from_its_start_and_its_Output_gets_its_final_name()
    {
        var (outcome, final, sourceUnchanged) = await ConvertAsync("result");

        Assert.Null(outcome.Error);
        Assert.Equal(Path.Combine(OutputFolder, "photo.webp"), final);
        Assert.Equal(10_000, new FileInfo(final!).Length);
        Assert.True(sourceUnchanged);
        Assert.Single(Directory.GetFileSystemEntries(OutputFolder));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public async Task W16_A_Worker_that_reports_E_IO_after_writing_leaves_no_partial_Output()
    {
        var (outcome, _, _) = await ConvertAsync("ioerror");

        Assert.Equal(ErrorCode.Io, outcome.Error);
        AssertNoPartialFile();
    }

    [Fact]
    public async Task W16_Cancel_in_the_middle_of_writing_leaves_no_partial_Output()
    {
        var (outcome, _, _) = await ConvertAsync("hang", TimeSpan.FromSeconds(1.5));

        Assert.Equal(ErrorCode.Cancelled, outcome.Error);
        AssertNoPartialFile();
    }

    [Fact]
    public async Task W16_A_Worker_that_dies_after_writing_leaves_no_partial_Output()
    {
        var (outcome, _, _) = await ConvertAsync("crash");

        Assert.Equal(ErrorCode.Crash, outcome.Error);
        AssertNoPartialFile();
    }

    [Fact]
    public async Task W16_A_Worker_that_marks_its_Output_read_only_cannot_stop_the_clean_up()
    {
        var (outcome, _, _) = await ConvertAsync("readonly");

        Assert.Equal(ErrorCode.Io, outcome.Error);
        AssertNoPartialFile();
    }

    [Fact]
    public async Task A_Worker_that_marks_its_Output_read_only_and_hidden_does_not_pass_that_on_to_the_final_file()
    {
        var (outcome, final, _) = await ConvertAsync("readonly-result");

        Assert.Null(outcome.Error);
        Assert.Equal(default, File.GetAttributes(final!) & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System));
    }

    [Fact]
    public async Task W16_A_Kalei_that_is_killed_in_the_middle_leaves_files_that_the_next_start_removes_and_nothing_else()
    {
        Directory.CreateDirectory(OutputFolder);
        var source = PngFile.Make(_root.Path);
        var bystander = Path.Combine(OutputFolder, ConversionJournal.TempName(Guid.NewGuid()));
        File.WriteAllText(bystander, "not ours");
        using var crashing = Process.Start(new ProcessStartInfo(FakeWorkerExe, ["broker-crash", source, OutputFolder, JournalFolder])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        Assert.Equal("ready", await crashing.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));

        crashing.Kill();
        await crashing.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, Directory.GetFileSystemEntries(OutputFolder).Length); // the partial file and the bystander
        Assert.Single(Directory.GetFiles(JournalFolder));
        // The system closes the dead process's handles a moment after it is gone; until then the entry still counts as held.
        var removed = 0;
        for (var attempt = 0; attempt < 50 && removed == 0; attempt++)
        {
            removed = new ConversionJournal(JournalFolder).Recover();
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, removed);
        Assert.Equal([bystander], Directory.GetFileSystemEntries(OutputFolder));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }
}
