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

    /// <summary>Ticket 10b: Idle, Converting, Cancelling, Done and Error in both languages (light, 560x640).</summary>
    [Fact]
    public Task Convert_shots() => HeadlessApp.RunAsync(async () =>
    {
        if (Environment.GetEnvironmentVariable("KALEI_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var output = Path.Combine(Directory.CreateTempSubdirectory("kalei-shot-").FullName, "holiday.webp");
        File.WriteAllBytes(output, new byte[1_153_434]);
        foreach (var language in (string[])["en", "it"])
        {
            foreach (var state in (string[])["idle", "converting", "cancelling", "done", "error"])
            {
                var converter = new WindowFixture.ManualConverter();
                var (window, model) = await WindowFixture.OpenAsync(560, 640, language, WindowFixture.Plain(), converter: converter);
                Task? running = null;
                if (state != "idle")
                {
                    running = model.ConvertAsync();
                    await converter.Called;
                }

                switch (state)
                {
                    case "converting":
                        converter.Progress!.Report(new Kalei.Core.Ipc.ProgressMessage { Fraction = 0.42 });
                        break;
                    case "cancelling":
                        model.Cancel();
                        break;
                    case "done":
                        converter.Answer.SetResult(new Kalei.Core.Conversions.ConversionResult { OutputPath = output });
                        await running!;
                        break;
                    case "error":
                        converter.Answer.SetResult(new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Corrupt });
                        await running!;
                        break;
                }

                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var target = new RenderTargetBitmap(new PixelSize(560, 640), new Vector(96, 96));
                target.Render(window);
                target.Save(Path.Combine(folder, $"10b-{language}-{state}.png"));
                if (state is "converting" or "cancelling")
                {
                    converter.Answer.SetResult(new Kalei.Core.Conversions.ConversionResult { Error = Kalei.Core.Ipc.ErrorCode.Cancelled });
                    await running!;
                }

                window.Close();
            }
        }
    });

    private static void Save(Avalonia.Controls.TopLevel window, string path)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var target = new RenderTargetBitmap(new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height), new Vector(96, 96));
        target.Render(window);
        target.Save(path);
    }

    /// <summary>Ticket 15: the Output row (next to the source, a chosen folder, a very long one, the skip line) and the name clash dialog, in both themes and languages.</summary>
    [Fact]
    public Task Clash_shots() => HeadlessApp.RunAsync(async () =>
    {
        if (Environment.GetEnvironmentVariable("KALEI_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var longName = new string('n', 150) + ".webp";
        foreach (var dark in (bool[])[false, true])
        {
            foreach (var language in (string[])["en", "it"])
            {
                var theme = dark ? "dark" : "light";
                var (window, model) = await WindowFixture.OpenAsync(560, 640, language, WindowFixture.Plain(), dark);
                model.SelectedTarget = model.Targets.First(t => t.Format == "webp");
                Save(window, Path.Combine(folder, $"15-{theme}-{language}-row-source.png"));

                model.ChooseOutputFolder("C:\\Users\\Sam\\Pictures\\Converted");
                Save(window, Path.Combine(folder, $"15-{theme}-{language}-row-chosen.png"));

                model.ChooseOutputFolder("C:\\" + new string('f', 120));
                Save(window, Path.Combine(folder, $"15-{theme}-{language}-row-long.png"));

                foreach (var (name, question) in ((string, Kalei.Core.Conversions.ClashQuestion)[])[
                    ("dialog", new("holiday.webp", "C:\\Users\\Sam\\Pictures", true)),
                    ("dialog-long", new(longName, "C:\\" + string.Join("\\", Enumerable.Repeat(new string('f', 40), 4)), true))])
                {
                    var dialog = new Kalei.App.NameClashDialog(new Kalei.App.Localizer(language), question);
                    using var cancel = new CancellationTokenSource();
                    var reply = dialog.AskAsync(window, cancel.Token);
                    HeadlessApp.Settle(dialog);
                    Save(dialog, Path.Combine(folder, $"15-{theme}-{language}-{name}.png"));
                    dialog.Close();
                    await reply;
                }

                window.Close();
            }
        }
    });
}
