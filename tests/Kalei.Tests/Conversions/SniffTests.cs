using Kalei.Core.Conversions;
using Xunit;

namespace Kalei.Tests.Conversions;

/// <summary>Ticket 12b: the header read of a file that is still being dragged. It must never throw and never keep the file locked.</summary>
public sealed class SniffTests
{
    private static string Sample(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalei.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "tests", "samples", relative);
    }

    private static string Copy(string sample, string name)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-sniff-").FullName, name);
        File.Copy(Sample(sample), path);
        return path;
    }

    [Fact]
    public void The_Format_comes_from_the_content_not_from_the_extension()
    {
        var found = FileInspector.Sniff(Sample("png/png-named-jpg.jpg"));
        Assert.Equal("png", found?.Format);
        Assert.Equal("image", found?.Category);
        Assert.True(found?.ExtensionMismatch);
    }

    [Fact]
    public void Text_with_an_image_name_is_Other()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-sniff-").FullName, "fake.png");
        File.WriteAllText(path, "not a picture");
        var found = FileInspector.Sniff(path);
        Assert.Null(found?.Format);
        Assert.Equal("other", found?.Category);
    }

    [Fact]
    public void A_file_that_is_gone_or_a_folder_or_a_bad_name_gives_null_and_no_exception()
    {
        var folder = Directory.CreateTempSubdirectory("kalei-sniff-").FullName;
        Assert.Null(FileInspector.Sniff(Path.Combine(folder, "missing.png")));
        Assert.Null(FileInspector.Sniff(folder));
        Assert.Null(FileInspector.Sniff("C:\\bad|name?.png"));
        Assert.Null(FileInspector.Sniff(""));
        Assert.Null(FileInspector.Sniff(@"\\kalei-no-such-host-12b\share\a.png"));
    }

    [Fact]
    public void A_file_open_for_writing_by_someone_else_can_still_be_read()
    {
        var path = Copy("png/valid.png", "busy.png");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        Assert.Equal("png", FileInspector.Sniff(path)?.Format);
    }

    [Fact]
    public void No_lock_is_left_behind_the_file_can_be_deleted_and_rewritten_right_after()
    {
        var path = Copy("png/valid.png", "free.png");
        _ = FileInspector.Sniff(path);
        File.WriteAllBytes(path, [1, 2, 3]); // needs write access with no share: fails if a handle is still open
        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_file_with_no_read_access_gives_null()
    {
        var path = Copy("png/valid.png", "denied.png");
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Null(FileInspector.Sniff(path)); // a sharing violation is an IOException: "Format unknown", never a crash
    }

    [Fact]
    public void A_path_longer_than_260_characters_with_Unicode_is_read()
    {
        var root = Directory.CreateTempSubdirectory("kalei-sniff-").FullName;
        var deep = Path.Combine(root, new string('é', 120), new string('ü', 120));
        Directory.CreateDirectory(deep);
        var path = Path.Combine(deep, "ünïcode.png");
        File.Copy(Sample("png/valid.png"), path);
        Assert.True(path.Length > 260);
        Assert.Equal("png", FileInspector.Sniff(path)?.Format);
    }
}
