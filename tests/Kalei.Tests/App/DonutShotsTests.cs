using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Kalei.App;
using Xunit;
#pragma warning disable CS0618 // the encoder options overload is not needed for a plain PNG

namespace Kalei.Tests.App;

/// <summary>
/// Ticket 12a: PNGs of the Donut for the owner to look at. It does nothing unless <c>KALEI_SHOTS</c> names a folder, so a normal run writes no file.
/// n = 1, 2, 3, 5 and 8, both themes, 100%, 150% and 200%, at rest and with a Slice hot, in English and Italian (the labels are the same, the names for
/// a screen reader are not), and the opening caught half way and at its end.
/// </summary>
public sealed class DonutShotsTests
{
    private static void Save(Window window, string path, double scale)
    {
        var pixels = (int)Math.Ceiling(245 * scale);
        var target = new RenderTargetBitmap(new PixelSize(pixels, pixels), new Vector(96 * scale, 96 * scale));
        target.Render(window);
        target.Save(path);
    }

    [Fact]
    public Task Shots() => HeadlessApp.RunAsync(async () =>
    {
        if (Environment.GetEnvironmentVariable("KALEI_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        foreach (var dark in (bool[])[false, true])
        {
            foreach (var language in (string[])["en", "it"])
            {
                foreach (var n in (int[])[1, 2, 3, 5, 8])
                {
                    foreach (var scale in (double[])[1, 1.5, 2])
                    {
                        foreach (var hot in (bool[])[false, true])
                        {
                            if (hot && language == "it")
                            {
                                continue;
                            }

                            var (window, view) = await DonutViewTests.HostAsync(n, dark, language);
                            if (hot)
                            {
                                view.PointAt(DonutViewTests.Middle(view.Face!, n == 1 ? 0 : 1, 86));
                            }

                            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                            Save(window, Path.Combine(folder, $"12a-{language}-n{n}-{(dark ? "dark" : "light")}-{scale * 100:0}-{(hot ? "hot" : "rest")}.png"), scale);
                            window.Close();
                        }
                    }
                }
            }

            // The opening, caught when it is about half way and at its end.
            var (opening, donut) = await DonutViewTests.HostAsync(5, dark, animations: true);
            var half = false;
            donut.PropertyChanged += (_, e) =>
            {
                if (!half && e.Property == DonutView.RevealProperty && donut.Reveal is > 0.4 and < 0.9)
                {
                    half = true;
                    Save(opening, Path.Combine(folder, $"12a-opening-middle-{(dark ? "dark" : "light")}.png"), 2);
                }
            };
            await donut.OpenAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Save(opening, Path.Combine(folder, $"12a-opening-end-{(dark ? "dark" : "light")}.png"), 2);
            Assert.True(half, "no frame of the opening was caught");
            opening.Close();
        }
    });
}
