using Avalonia;
using Avalonia.Controls;
using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 12b: what the window takes from a drag, and where the Donut goes.</summary>
public sealed class DropCheckTests
{
    private static string Temp(string name)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("kalei-drop-").FullName, name);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    [Fact]
    public Task One_real_file_is_accepted_with_its_local_path_even_with_Unicode_and_a_long_name() => HeadlessApp.RunAsync(async () =>
    {
        var window = new Window();
        var path = Temp("é" + new string('x', 150) + ".png");
        var check = DropCheck.Of(FakeStorage.Drag(await FakeStorage.FileAsync(window, path)));
        Assert.True(check.Accepted);
        Assert.Equal(path, check.Path);
        Assert.Null(check.RefusalKey);
    });

    [Fact]
    public Task Several_items_and_a_folder_are_a_Batch_with_their_local_paths() => HeadlessApp.RunAsync(async () =>
    {
        var window = new Window();
        var (a, b) = (Temp("a.png"), Temp("b.lnk"));
        var folder = Directory.CreateTempSubdirectory("kalei-drop-").FullName;
        var one = await FakeStorage.FileAsync(window, a);
        var many = DropCheck.Of(FakeStorage.Drag(one, await FakeStorage.FileAsync(window, b), await FakeStorage.FolderAsync(window, folder)));
        Assert.True(many.Accepted);
        Assert.Null(many.Path);
        Assert.Null(many.RefusalKey); // a shortcut among others is a skipped row, not a refusal
        Assert.True(many.HasFolder);
        Assert.False(DropCheck.Of(FakeStorage.Drag(one, await FakeStorage.FileAsync(window, b))).HasFolder);
        Assert.Equal([a, b, folder], many.Batch!.Select(p => Path.TrimEndingDirectorySeparator(p)).ToArray());

        var alone = DropCheck.Of(FakeStorage.Drag(await FakeStorage.FolderAsync(window, folder)));
        Assert.Equal(folder, Path.TrimEndingDirectorySeparator(Assert.Single(alone.Batch!)));
    });

    [Theory]
    [InlineData("a.lnk")]
    [InlineData("a.LNK")]
    [InlineData("site.url")]
    public Task A_shortcut_is_refused_by_its_extension(string name) => HeadlessApp.RunAsync(async () =>
    {
        var check = DropCheck.Of(FakeStorage.Drag(await FakeStorage.FileAsync(new Window(), Temp(name))));
        Assert.Equal("drop.refused.shortcut", check.RefusalKey);
        Assert.False(check.Accepted);
    });

    [Theory]
    [InlineData(0x1000, true)] // Offline
    [InlineData(0x40000, true)] // RecallOnOpen
    [InlineData(0x400000, true)] // RecallOnDataAccess
    [InlineData(0x20, false)] // Archive
    [InlineData(0x400, false)] // ReparsePoint alone: a link, or a cloud file already here
    public void A_file_kept_only_in_the_cloud_is_known_by_its_attributes(int attributes, bool cloud) =>
        Assert.Equal(cloud, DropCheck.IsCloudOnly((FileAttributes)attributes));

    [Fact]
    public void Text_and_a_drag_with_no_file_format_are_ignored_without_a_message()
    {
        Assert.Equal(DropCheck.Ignored, DropCheck.Of(FakeStorage.Text("https://example.com/a.png")));
        Assert.Equal(DropCheck.Ignored, DropCheck.Of(FakeStorage.Drag())); // a virtual file (an attachment) does not advertise the file format
    }

    [Fact]
    public void The_square_is_centred_on_the_cursor_when_it_fits()
    {
        // 250 - 122.5 = 127.5 and 320 - 122.5 = 197.5, both already on a half DIP, so whole device pixels at scale 2.
        Assert.Equal(new Point(127.5, 197.5), DropCheck.Place(new Point(250, 320), 245, new Size(560, 640), 4, 2));
    }

    [Fact]
    public void At_the_corners_the_square_is_held_4_DIP_from_the_edges()
    {
        Assert.Equal(new Point(4, 4), DropCheck.Place(new Point(0, 0), 245, new Size(560, 640), 4, 1));
        Assert.Equal(new Point(311, 391), DropCheck.Place(new Point(559, 639), 245, new Size(560, 640), 4, 1));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void The_square_never_leaves_the_area_and_lands_on_a_whole_device_pixel(double scale)
    {
        var area = new Size(480, 440); // the smallest window
        for (var x = -50.0; x <= 560; x += 17.3)
        {
            for (var y = -50.0; y <= 500; y += 13.7)
            {
                var at = DropCheck.Place(new Point(x, y), 245, area, 4, scale);
                Assert.InRange(at.X, 3.99, 480 - 245 - 3.99);
                Assert.InRange(at.Y, 3.99, 440 - 245 - 3.99);
                Assert.Equal(Math.Round(at.X * scale), at.X * scale, 6);
                Assert.Equal(Math.Round(at.Y * scale), at.Y * scale, 6);
            }
        }
    }

    [Fact]
    public void A_square_larger_than_the_area_sits_at_the_top_left_and_does_not_throw()
    {
        Assert.Equal(new Point(4, 4), DropCheck.Place(new Point(100, 100), 245, new Size(200, 200), 4, 1.5));
    }
}
