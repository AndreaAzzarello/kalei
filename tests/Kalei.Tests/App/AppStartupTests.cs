using Kalei.App;
using Kalei.Core.Broker;
using Kalei.Core.Modules;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 9: the recovery runs at start-up, in the background, and a Conversion waits for it.</summary>
public sealed class AppStartupTests : IDisposable
{
    private readonly TempFolder _root = new();

    private string JournalFolder => _root.Combine("data", "journal");

    private string OutputFolder => _root.Combine("out");

    public AppStartupTests() => Directory.CreateDirectory(OutputFolder);

    public void Dispose() => _root.Dispose();

    private static ModuleCatalog Catalog() => ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    // What a crashed Kalei leaves: an entry nobody holds open and its temporary file.
    private string Crashed()
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), OutputFolder);
        var temp = Path.Combine(OutputFolder, ConversionJournal.TempName(id));
        File.WriteAllText(temp, "partial");
        return temp;
    }

    [Fact]
    public async Task An_orphaned_temporary_file_and_its_entry_are_gone_when_start_up_is_ready()
    {
        var orphan = Crashed();

        var result = await new AppStartup(new ConversionJournal(JournalFolder), Catalog, () => true).Ready;

        Assert.Equal(1, result.Recovered);
        Assert.False(File.Exists(orphan));
        Assert.Empty(Directory.GetFiles(JournalFolder));
        Assert.NotNull(result.Catalog);
    }

    [Fact]
    public async Task An_entry_held_by_a_running_Conversion_is_left_alone()
    {
        var journal = new ConversionJournal(JournalFolder);
        var id = Guid.NewGuid();
        using var entry = journal.Begin(OutputFolder, id);
        var temp = Path.Combine(OutputFolder, ConversionJournal.TempName(id));
        File.WriteAllText(temp, "being written");

        var result = await new AppStartup(journal, Catalog, () => true).Ready;

        Assert.Equal(0, result.Recovered);
        Assert.True(File.Exists(temp));
    }

    [Fact]
    public async Task The_work_runs_off_the_calling_thread_and_the_constructor_does_not_wait_for_it()
    {
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();

        var startup = new AppStartup(new ConversionJournal(JournalFolder), () =>
        {
            started.Set();
            gate.Wait(TestContext.Current.CancellationToken);
            return Catalog();
        }, () => true);

        // This thread now waits: if the work ran on it (or needed it), it could never signal. The 30 s only keeps a broken build from hanging.
        Assert.True(started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.False(startup.Ready.IsCompleted); // the constructor had come back while the work waits for the gate
        gate.Set();
        await startup.Ready;
    }

    [Fact]
    public async Task Nothing_is_ready_before_the_recovery_has_finished()
    {
        var orphan = Crashed();
        var seen = true;

        var result = await new AppStartup(new ConversionJournal(JournalFolder), () =>
        {
            seen = File.Exists(orphan); // the catalog is loaded after the recovery
            return Catalog();
        }, () => true).Ready;

        Assert.False(seen);
        Assert.Equal(1, result.Recovered);
    }

    [Fact]
    public async Task A_manifest_that_cannot_be_loaded_leaves_no_catalog_and_the_start_up_still_ends()
    {
        var result = await new AppStartup(new ConversionJournal(JournalFolder), () => throw new ManifestException("x"), () => true).Ready;

        Assert.Null(result.Catalog);
    }

    [Fact]
    public void The_journal_folder_comes_from_the_paths_adapter()
    {
        var id = Guid.NewGuid();

        using var entry = ConversionJournal.In(new FixedPaths(_root.Combine("data"))).Begin(OutputFolder, id);

        Assert.True(File.Exists(Path.Combine(_root.Combine("data"), "journal", $"{id:N}.entry")));
    }

    private sealed class FixedPaths(string data) : Kalei.Core.Platform.IPlatformPaths
    {
        public string DataFolder => data;

        public string LogFolder => data;

        public string SettingsFile => data;

        public string TempFolder => data;

        public Kalei.Core.Platform.DataFolderStatus CheckDataFolder() => throw new NotSupportedException();
    }
}
