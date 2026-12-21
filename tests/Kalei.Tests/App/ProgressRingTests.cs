using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 12b: the ring of a Conversion started from the Donut, measured on pixels (graphics at 3:1 against the ground, in both themes, for every Category).</summary>
public sealed class ProgressRingTests
{
    private const int Side = 48;

    public static TheoryData<string, bool> Cases()
    {
        TheoryData<string, bool> data = [];
        foreach (var category in (string[])["image", "document", "spreadsheet", "other"])
        {
            data.Add(category, false);
            data.Add(category, true);
        }

        return data;
    }

    private static Color[,] Draw(double value, string category, bool dark)
    {
        var app = Application.Current!;
        var (theme, accent) = (app.RequestedThemeVariant, ((SolidColorBrush)app.Resources["AccentBrush"]!).Color);
        app.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        ((SolidColorBrush)app.Resources["AccentBrush"]!).Color = Palette.Accent(category, dark);
        try
        {
            var ring = new ProgressRing { Width = Side, Height = Side, Value = value, Track = new SolidColorBrush(Palette.Outline(dark)), Arc = (IBrush)app.Resources["AccentBrush"]! };
            var window = new Window { Width = Side, Height = Side, Background = new SolidColorBrush(Palette.Bg(dark)), Content = ring, SizeToContent = SizeToContent.Manual };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var target = new RenderTargetBitmap(new PixelSize(Side, Side), new Vector(96, 96));
            target.Render(window);
            var bytes = new byte[Side * Side * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                target.CopyPixels(new PixelRect(0, 0, Side, Side), pin.AddrOfPinnedObject(), bytes.Length, Side * 4);
            }
            finally
            {
                pin.Free();
            }

            window.Close();
            var pixels = new Color[Side, Side];
            for (var y = 0; y < Side; y++)
            {
                for (var x = 0; x < Side; x++)
                {
                    var i = ((y * Side) + x) * 4;
                    pixels[x, y] = Color.FromRgb(bytes[i + 2], bytes[i + 1], bytes[i]);
                }
            }

            return pixels;
        }
        finally
        {
            app.RequestedThemeVariant = theme;
            ((SolidColorBrush)app.Resources["AccentBrush"]!).Color = accent;
        }
    }

    /// <summary>The strongest of the pixels across the stroke at one side of the ring (the stroke is 4 DIP wide, between 20 and 24 from the centre of the 48 DIP ring).</summary>
    private static double Strongest(Color[,] pixels, Color ground, int x0, int y0, int dx, int dy)
    {
        var best = 0.0;
        for (var d = 0; d < 4; d++)
        {
            best = Math.Max(best, Palette.Contrast(pixels[x0 + (dx * d), y0 + (dy * d)], ground));
        }

        return best;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public Task The_arc_and_the_track_are_at_3_to_1_against_the_ground_in_both_themes(string category, bool dark) => HeadlessApp.RunAsync(() =>
    {
        var ground = Palette.Bg(dark);
        var half = Draw(0.5, category, dark); // the arc covers the right half, from twelve to six
        Assert.True(Strongest(half, ground, 44, 24, 1, 0) >= 3, "arc, at three o'clock");
        Assert.True(Strongest(half, ground, 0, 24, 1, 0) >= 3, "track, at nine o'clock");
        var arc = half[46, 24];
        Assert.True(Palette.Contrast(arc, Palette.Accent(category, dark)) < 1.2, "the arc is in the accent of the Category");
        Assert.True(Palette.Contrast(half[2, 24], Palette.Outline(dark)) < 1.2, "the unfinished part is the track");
        return Task.CompletedTask;
    });

    [Fact]
    public Task Without_a_progress_the_ring_is_the_full_track_and_with_it_complete_the_full_arc() => HeadlessApp.RunAsync(() =>
    {
        var unknown = Draw(-1, "image", false);
        Assert.True(Palette.Contrast(unknown[2, 24], Palette.Outline(false)) < 1.2);
        Assert.True(Palette.Contrast(unknown[46, 24], Palette.Outline(false)) < 1.2); // no arc: the same track all round
        var done = Draw(1, "image", false);
        Assert.True(Palette.Contrast(done[2, 24], Palette.Accent("image", false)) < 1.2);
        return Task.CompletedTask;
    });
}
