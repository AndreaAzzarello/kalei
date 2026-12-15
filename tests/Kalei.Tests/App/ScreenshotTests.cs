using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
#pragma warning disable CS0618 // the encoder options overload is not needed for a plain PNG
using Xunit;

namespace Kalei.Tests.App;

/// <summary>
/// Writes PNGs of the window for the owner to look at. It does nothing unless <c>KALEI_SHOTS</c> names a folder, so a normal run writes no file.
/// The "200%" shots are the same window at the work area of a 1920x1080 screen at 200% (960x540 DIP), rendered at twice the pixels.
/// </summary>
public sealed class ScreenshotTests
{
    private static readonly (string, double, double)[] Sizes = [("100", 560.0, 640.0), ("200", 560.0, 460.0)];
    private static readonly (string, Kalei.Core.Conversions.InspectedFile?)[] States = [("empty", null), ("png", WindowFixture.Plain()), ("worst", WindowFixture.Worst("en"))];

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
            foreach (var (name, width, height) in Sizes)
            {
                foreach (var (state, file) in States)
                {
                    var (window, _) = await WindowFixture.OpenAsync(width, height, "en", file, dark);
                    var file200 = name == "200";
                    var target = file200
                        ? new RenderTargetBitmap(new PixelSize((int)(width * 2), (int)(height * 2)), new Vector(192, 192))
                        : new RenderTargetBitmap(new PixelSize((int)width, (int)height), new Vector(96, 96));
                    target.Render(window); // at 200% the same layout is drawn at twice the pixels
                    target.Save(Path.Combine(folder, $"{(dark ? "dark" : "light")}-{name}-{state}.png"));
                    window.Close();
                }
            }
        }
    });
}
