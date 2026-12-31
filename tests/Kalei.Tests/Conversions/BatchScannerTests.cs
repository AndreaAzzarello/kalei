using System.Runtime.Versioning;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Tests.Broker;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 14a: what a drop of files and folders becomes, with the reason of every file that will not be converted.</summary>
[SupportedOSPlatform("windows")]
public sealed class BatchScannerTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private string Folder(params string[] parts)
    {
        var path = _root.Combine(parts);
        Directory.CreateDirectory(path);
        return path;
    }

    private static string Png(string folder, string name = "a.png") => PngFile.Make(folder, name, 100);

    private static BatchScan Scan(ConversionLimits? limits, params string[] paths) =>
        BatchScanner.Scan(paths, FakeWorker.FakeCatalog.Create(), limits ?? new ConversionLimits(), TestContext.Current.CancellationToken);

    private static BatchScan Scan(params string[] paths) => Scan(null, paths);

    [Fact]
    public void Past_the_limit_no_further_dropped_file_is_looked_at()
    {
        var looked = 0;
        var paths = new Counted([.. Enumerable.Range(0, 50).Select(i => Png(_root.Path, $"{i:00}.png"))], () => looked++);

        var scan = BatchScanner.Scan(paths, FakeWorker.FakeCatalog.Create(), new ConversionLimits { MaxBatchFiles = 2 }, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.Count, scan.Error);
        Assert.Equal(4, looked); // two within the limit, the one that passes it, the one at which the walk stops
    }

    private sealed class Counted(string[] paths, Action looked) : IReadOnlyList<string>
    {
        public int Count => paths.Length;

        public string this[int index] => paths[index];

        public IEnumerator<string> GetEnumerator()
        {
            foreach (var path in paths)
            {
                looked();
                yield return path;
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static BatchItem Item(BatchScan scan, string name) => Assert.Single(scan.Items, i => Path.GetFileName(i.Path) == name);

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(4, 2, 2)]
    [InlineData(32, 2, 2)]
    [InlineData(32, 1, 4)]
    [InlineData(32, 4, 1)]
    [InlineData(32, 64, 1)]
    public void Parallel_Workers_follow_the_formula_of_the_Limits_table(int processors, int workerGigabytes, int expected) =>
        Assert.Equal(expected, new ConversionLimits { WorkerMemoryBytes = workerGigabytes * (1L << 30) }.ParallelWorkers(processors));

    [Fact]
    public void A_dropped_folder_is_walked_and_keeps_its_relative_folders_under_its_own_name()
    {
        var top = Folder("photos");
        Png(top);
        Png(Folder("photos", "2026", "may"), "b.png");

        var scan = Scan(top);

        Assert.Null(scan.Error);
        Assert.Equal("photos", Item(scan, "a.png").Subfolder);
        Assert.Equal(Path.Combine("photos", "2026", "may"), Item(scan, "b.png").Subfolder);
        Assert.All(scan.Items, i => Assert.Equal(("png", "image", (SkipReason?)null), (i.Format, i.Category, i.Skip)));
        Assert.Equal(["webp"], Item(scan, "a.png").Targets);
    }

    [Fact]
    public void A_file_dropped_by_itself_has_no_subfolder()
    {
        var scan = Scan(Png(_root.Path));

        Assert.Equal("", Assert.Single(scan.Items).Subfolder);
    }

    [Fact]
    public void Every_file_that_will_not_be_converted_has_one_reason()
    {
        var top = Folder("mix");
        File.WriteAllText(Path.Combine(top, "notes.bin"), "\0\u0001\u0002\u0003");
        PngFile.Make(top, "big.png", 5_000);
        File.SetAttributes(Png(top, "hidden.png"), FileAttributes.Hidden);
        File.SetAttributes(Png(top, "system.png"), FileAttributes.System);
        File.SetAttributes(Folder("mix", "secret"), FileAttributes.Directory | FileAttributes.Hidden);
        File.WriteAllText(Path.Combine(top, "shortcut.url"), "[InternetShortcut]");
        using var locked = new FileStream(Png(top, "locked.png"), FileMode.Open, FileAccess.Read, FileShare.None);

        var scan = Scan(new ConversionLimits { MaxImageBytes = 1_000 }, top);

        Assert.Equal(SkipReason.Unsupported, Item(scan, "notes.bin").Skip);
        Assert.Equal(SkipReason.Unsupported, Item(scan, "shortcut.url").Skip);
        Assert.Equal(SkipReason.OverLimit, Item(scan, "big.png").Skip);
        Assert.Equal(SkipReason.HiddenOrSystem, Item(scan, "hidden.png").Skip);
        Assert.Equal(SkipReason.HiddenOrSystem, Item(scan, "system.png").Skip);
        Assert.Equal(SkipReason.HiddenOrSystem, Item(scan, "secret").Skip);
        Assert.Equal(SkipReason.Unreadable, Item(scan, "locked.png").Skip);
        Assert.Equal(7, scan.Items.Count);
    }

    [Fact]
    public void A_file_that_does_not_exist_is_unreadable()
    {
        var scan = Scan(_root.Combine("gone.png"));

        Assert.Equal(SkipReason.Unreadable, Assert.Single(scan.Items).Skip);
    }

    [Fact]
    public void A_folder_that_cannot_be_listed_is_one_unreadable_row_and_the_rest_is_walked()
    {
        var top = Folder("top");
        Png(top);
        var closed = Folder("top", "closed");
        Png(closed, "b.png");
        Assert.SkipUnless(ReparsePoints.TryDenyList(closed), "icacls is not available");
        try
        {
            var scan = Scan(top);

            Assert.Equal(SkipReason.Unreadable, Item(scan, "closed").Skip);
            Assert.Null(Item(scan, "a.png").Skip);
        }
        finally
        {
            ReparsePoints.RemoveDeny(closed);
        }
    }

    [Fact]
    public void A_file_dropped_by_itself_is_taken_even_if_hidden_or_system()
    {
        var file = Png(_root.Path);
        File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.System);

        Assert.Null(Assert.Single(Scan(file).Items).Skip);
    }

    [Fact]
    public void A_junction_inside_a_folder_is_not_followed_but_a_dropped_one_is()
    {
        var target = Folder("target");
        Png(target);
        var top = Folder("top");
        var junction = Path.Combine(top, "j");
        Assert.SkipUnless(ReparsePoints.TryJunction(junction, target), "junctions are not available");
        var loop = Path.Combine(target, "loop");
        Assert.True(ReparsePoints.TryJunction(loop, target));

        var inside = Scan(top);
        Assert.Equal(SkipReason.Link, Assert.Single(inside.Items).Skip);

        var dropped = Scan(junction);
        Assert.Null(Item(dropped, "a.png").Skip);
        Assert.Equal(SkipReason.Link, Item(dropped, "loop").Skip);
        Assert.Equal("j", Item(dropped, "a.png").Subfolder);
        Assert.Equal(Path.Combine(junction, "a.png"), Item(dropped, "a.png").Path); // the Output goes beside the link, not the target

        var both = Scan(junction, target);
        Assert.Single(both.Items, i => Path.GetFileName(i.Path) == "a.png");

        Directory.Delete(loop);
        Directory.Delete(junction);
    }

    [Fact]
    public void A_symbolic_link_inside_a_folder_is_skipped_but_a_dropped_one_is_taken()
    {
        var target = Png(_root.Path, "target.png");
        var top = Folder("top");
        var link = Path.Combine(top, "link.png");
        Assert.SkipUnless(ReparsePoints.TryFileSymlink(link, target), "no symbolic link privilege");

        Assert.Equal(SkipReason.Link, Assert.Single(Scan(top).Items).Skip);
        Assert.Null(Assert.Single(Scan(link).Items).Skip);
    }

    [Theory]
    [InlineData(32, null)]
    [InlineData(33, SkipReason.TooDeep)]
    public void Folders_are_walked_down_to_the_depth_limit(int depth, SkipReason? expected)
    {
        var top = Folder("t");
        var deepest = Folder(["t", .. Enumerable.Repeat("d", depth)]);
        Png(deepest);

        var item = Assert.Single(Scan(top).Items);

        Assert.Equal(expected, item.Skip);
        Assert.Equal(expected is null ? "a.png" : "d", Path.GetFileName(item.Path));
    }

    [Fact]
    public void The_same_file_dropped_more_than_once_is_listed_once_whatever_the_spelling()
    {
        var top = Folder("Top");
        var file = Png(Folder("Top", "Sub"), "Photo.png");

        var scan = Scan(file.ToUpperInvariant(), top, file.ToLowerInvariant(), Path.Combine(top, "sub"), top);

        Assert.Single(scan.Items);
        Assert.Equal("", scan.Items[0].Subfolder); // the file dropped by itself wins
    }

    [Fact]
    public void A_dropped_file_wins_over_the_skip_it_would_get_inside_a_folder()
    {
        var top = Folder("top");
        var file = Png(top);
        File.SetAttributes(file, FileAttributes.Hidden);

        Assert.Null(Assert.Single(Scan(top, file).Items).Skip);
    }

    [Fact]
    public void A_folder_that_would_be_skipped_but_was_also_dropped_has_no_skip_row()
    {
        var top = Folder("top");
        var secret = Folder("top", "secret");
        Png(secret);
        File.SetAttributes(secret, FileAttributes.Directory | FileAttributes.Hidden);

        var item = Assert.Single(Scan(top, secret).Items);

        Assert.Null(item.Skip);
        Assert.Equal("a.png", Path.GetFileName(item.Path));
    }

    [Fact]
    public void Ten_thousand_files_are_taken_and_one_more_refuses_the_whole_Batch()
    {
        var top = Folder("many");
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        for (var i = 0; i < 10_000; i++)
        {
            File.WriteAllBytes(Path.Combine(top, $"{i}.png"), signature);
        }

        var full = Scan(top);
        Assert.Null(full.Error);
        Assert.Equal(10_000, full.Items.Count);

        File.WriteAllText(Path.Combine(top, "skipped.bin"), ""); // a skipped file counts too
        var over = Scan(top);
        Assert.Equal(ErrorCode.Count, over.Error);
        Assert.Empty(over.Items);
    }

    [Fact]
    public void The_scan_can_be_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => BatchScanner.Scan([Png(_root.Path)], FakeWorker.FakeCatalog.Create(), new ConversionLimits(), cancel.Token));
    }
}
