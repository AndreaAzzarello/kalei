using Kalei.Core.Conversions;
using Kalei.Tests.Broker;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 10b: the stamp the window takes at load and again before Convert. If it never changed, the re-check would pass for any file.</summary>
public sealed class SourceStampTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Two_reads_of_the_same_file_agree_and_name_the_Format()
    {
        var path = PngFile.Make(_root.Path);

        var first = FileInspector.ReadStamp(path);

        Assert.Equal(first, FileInspector.ReadStamp(path));
        Assert.Equal(("png", 200_000), (first!.Format, first.Length));
    }

    [Fact]
    public void A_different_length_a_different_write_time_or_a_different_Format_changes_the_stamp()
    {
        var path = PngFile.Make(_root.Path);
        var before = FileInspector.ReadStamp(path);

        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
        var touched = FileInspector.ReadStamp(path);
        Assert.NotEqual(before, touched);

        File.WriteAllBytes(path, [.. File.ReadAllBytes(path), 0]);
        var longer = FileInspector.ReadStamp(path);
        Assert.NotEqual(touched, longer);
        Assert.Equal(200_001, longer!.Length);

        File.WriteAllBytes(path, new byte[200_001]); // same length, not a PNG any more
        Assert.NotEqual(longer!.Format, FileInspector.ReadStamp(path)!.Format);
    }

    [Fact]
    public void A_file_that_is_gone_has_no_stamp()
    {
        var path = PngFile.Make(_root.Path);
        File.Delete(path);

        Assert.Null(FileInspector.ReadStamp(path));
    }
}
