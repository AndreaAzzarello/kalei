using Kalei.Core.Broker;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Broker;

public sealed class ConversionJournalTests : IDisposable
{
    private readonly TempFolder _root = new();

    private string JournalFolder => _root.Combine("data", "journal");

    private string OutputFolder => _root.Combine("out");

    public ConversionJournalTests() => Directory.CreateDirectory(OutputFolder);

    public void Dispose() => _root.Dispose();

    private static string TempName(Guid id) => $".kalei-{id:N}.tmp";

    // What a crashed Kalei leaves behind: an entry nobody holds open, and the temporary file.
    private string Crashed(Guid id, string? folder = null, string? content = null)
    {
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), content ?? folder ?? OutputFolder);
        var temp = Path.Combine(folder ?? OutputFolder, TempName(id));
        File.WriteAllText(temp, "partial");
        return temp;
    }

    [Fact]
    public void After_a_crash_the_next_start_deletes_exactly_the_listed_temporary_files()
    {
        var a = Crashed(Guid.NewGuid());
        var b = Crashed(Guid.NewGuid());
        var decoy = Path.Combine(OutputFolder, TempName(Guid.NewGuid()));
        var other = Path.Combine(OutputFolder, "photo.webp");
        File.WriteAllText(decoy, "someone else's");
        File.WriteAllText(other, "a real Output file");

        var removed = new ConversionJournal(JournalFolder).Recover();

        Assert.Equal(2, removed);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.True(File.Exists(decoy));
        Assert.True(File.Exists(other));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void A_Conversion_that_ended_normally_leaves_no_entry()
    {
        var journal = new ConversionJournal(JournalFolder);
        var id = Guid.NewGuid();
        var entry = journal.Begin(OutputFolder, id);
        Assert.Single(Directory.GetFiles(JournalFolder));

        entry.Complete();

        Assert.Empty(Directory.GetFiles(JournalFolder));
        Assert.Equal(0, journal.Recover());
    }

    [Fact]
    public void An_entry_that_a_running_Kalei_still_holds_is_left_alone()
    {
        var journal = new ConversionJournal(JournalFolder);
        var id = Guid.NewGuid();
        using var entry = journal.Begin(OutputFolder, id);
        var temp = Path.Combine(OutputFolder, TempName(id));
        File.WriteAllText(temp, "being written");

        Assert.Equal(0, journal.Recover());

        Assert.True(File.Exists(temp));
        Assert.Single(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void An_entry_without_its_temporary_file_is_just_removed()
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), OutputFolder);

        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void An_entry_whose_Output_folder_is_gone_is_kept_and_the_file_is_removed_when_the_folder_comes_back()
    {
        var id = Guid.NewGuid();
        var detached = _root.Combine("usb"); // a stick pulled out, a share that cannot be reached: the folder is not there at start-up
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), detached);
        var journal = new ConversionJournal(JournalFolder);

        Assert.Equal(0, journal.Recover()); // no crash, nothing removed
        Assert.Single(Directory.GetFiles(JournalFolder)); // the entry stays: the temporary file may be on that stick

        var temp = Crashed(id, Directory.CreateDirectory(detached).FullName); // the stick is back, with the partial file
        File.Delete(Path.Combine(JournalFolder, $"{id:N}.entry")); // Crashed wrote the entry again
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), detached);

        Assert.Equal(1, journal.Recover());
        Assert.False(File.Exists(temp));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void An_entry_that_cannot_be_removed_neither_stops_the_recovery_nor_throws()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var tempA = Crashed(first);
        var tempB = Crashed(second);
        var stuck = Path.Combine(JournalFolder, $"{first:N}.entry");
        File.SetAttributes(stuck, FileAttributes.ReadOnly); // stands in for a scanner or a lock on the entry

        var removed = new ConversionJournal(JournalFolder).Recover();

        File.SetAttributes(stuck, FileAttributes.Normal);
        Assert.Equal(2, removed);
        Assert.False(File.Exists(tempA));
        Assert.False(File.Exists(tempB));
    }

    [Fact]
    public void Finishing_a_Conversion_does_not_fail_because_its_entry_cannot_be_removed()
    {
        var entry = new ConversionJournal(JournalFolder).Begin(OutputFolder, Guid.NewGuid());
        var path = Directory.GetFiles(JournalFolder).Single();
        File.SetAttributes(path, FileAttributes.ReadOnly);

        entry.Complete();

        File.SetAttributes(path, FileAttributes.Normal);
        Assert.Single(Directory.GetFiles(JournalFolder)); // harmless: the next start removes it
        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void A_missing_journal_folder_is_not_an_error() =>
        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());

    [Theory]
    [InlineData("relative\\folder")]
    [InlineData("")]
    public void An_entry_whose_folder_is_not_absolute_deletes_nothing(string content)
    {
        var id = Guid.NewGuid();
        var temp = Crashed(id, content: content);

        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());

        Assert.True(File.Exists(temp));
        Assert.Empty(Directory.GetFiles(JournalFolder));
    }

    [Fact]
    public void An_entry_with_a_name_that_is_not_a_guid_is_ignored()
    {
        Directory.CreateDirectory(JournalFolder);
        var odd = Path.Combine(JournalFolder, "..evil.entry");
        File.WriteAllText(odd, OutputFolder);
        var victim = Path.Combine(OutputFolder, "evil.tmp");
        File.WriteAllText(victim, "x");

        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());

        Assert.True(File.Exists(victim));
        Assert.True(File.Exists(odd));
    }

    [Fact]
    public void A_real_folder_with_the_temporary_name_is_not_touched()
    {
        var id = Guid.NewGuid();
        var folder = Path.Combine(OutputFolder, TempName(id));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "keep.txt"), "x");
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), OutputFolder);

        Assert.Equal(0, new ConversionJournal(JournalFolder).Recover());

        Assert.True(File.Exists(Path.Combine(folder, "keep.txt")));
    }

    [Fact]
    public void A_junction_in_place_of_the_temporary_file_is_removed_and_its_target_survives()
    {
        var id = Guid.NewGuid();
        var target = _root.Combine("precious");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "keep.txt"), "x");
        Assert.SkipUnless(ReparsePoints.TryJunction(Path.Combine(OutputFolder, TempName(id)), target), "no junction on this system");
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), OutputFolder);

        new ConversionJournal(JournalFolder).Recover();

        Assert.False(Directory.Exists(Path.Combine(OutputFolder, TempName(id))));
        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
    }

    [Fact]
    public void A_symbolic_link_in_place_of_the_temporary_file_is_removed_and_its_target_survives()
    {
        var id = Guid.NewGuid();
        var target = _root.Combine("precious.txt");
        File.WriteAllText(target, "x");
        Assert.SkipUnless(ReparsePoints.TryFileSymlink(Path.Combine(OutputFolder, TempName(id)), target), "no symbolic link privilege");
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(Path.Combine(JournalFolder, $"{id:N}.entry"), OutputFolder);

        new ConversionJournal(JournalFolder).Recover();

        Assert.False(File.Exists(Path.Combine(OutputFolder, TempName(id))));
        Assert.True(File.Exists(target));
    }
}
