using Kalei.Core.Broker;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Broker;

/// <summary>
/// Ticket 14a: several Conversions use one journal and may want one Output name at once. Nothing is shared but the folders: each entry and each
/// temporary file has a guid of its own, created with CreateNew, and the final name is taken by a move that never replaces.
/// </summary>
public sealed class ParallelBrokerTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Conversions_at_the_same_moment_get_their_own_names_and_leave_no_entry()
    {
        const int Count = 4;
        var journalFolder = _root.Combine("data", "journal"); // not there yet: the first ones to Begin create it together
        var journal = new ConversionJournal(journalFolder);
        var broker = new FileBroker(journal);
        var output = _root.Combine("out");
        Directory.CreateDirectory(output);

        for (var round = 0; round < 25; round++)
        {
            var source = PngFile.Make(_root.Path);
            using var start = new Barrier(Count);
            using var commit = new Barrier(Count);
            var names = await Task.WhenAll(Enumerable.Range(0, Count).Select(_ => Task.Factory.StartNew(() =>
            {
                start.SignalAndWait(TestContext.Current.CancellationToken);
                using var job = broker.Open(source, output, "png", "webp");
                RandomAccess.Write(job.Output, [1, 2, 3], 0);
                commit.SignalAndWait(TestContext.Current.CancellationToken);
                return job.Commit(3);
            }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

            Assert.Equal(Count, names.Distinct().Count());
        }

        Assert.Equal(100, Directory.GetFiles(output).Length);
        Assert.Empty(Directory.GetFiles(output, "*.tmp"));
        Assert.Empty(Directory.GetFiles(journalFolder));
    }
}
