using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Xunit;
#pragma warning disable CS0618 // the encoder options overload is not needed for a plain PNG

namespace Kalei.Tests.App;

/// <summary>
/// Ticket 12b: PNGs of the hosted Donut for the owner to look at. It does nothing unless <c>KALEI_SHOTS</c> names a folder. English and Italian, both themes:
/// analysing, a Slice hot, a refused drag, and the ring with and without a progress.
/// </summary>
public sealed class DragShotsTests
{
    private static void Save(Window window, string folder, string name)
    {
        var target = new RenderTargetBitmap(new PixelSize((int)window.Width, (int)window.Height), new Vector(96, 96));
        target.Render(window);
        target.Save(Path.Combine(folder, name + ".png"));
    }

    [Fact]
    public Task Shots() => HeadlessApp.RunAsync(async () =>
    {
        if (Environment.GetEnvironmentVariable("KALEI_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var file = Path.Combine(Directory.CreateTempSubdirectory("kalei-shots-").FullName, "holiday.png");
        File.Copy(Samples.Path("png/valid.png"), file);
        foreach (var dark in (bool[])[false, true])
        {
            foreach (var language in (string[])["en", "it"])
            {
                var tag = $"12b-{language}-{(dark ? "dark" : "light")}";
                var accent = ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color;

                void Send(Window w, RawDragEventType type, Point at, IDataTransfer data)
                {
                    w.DragDrop(at, type, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    w.UpdateLayout();
                }

                // Analysing: Kalei is not ready yet.
                var pending = new TaskCompletionSource<StartupResult>();
                var converter = new WindowFixture.ManualConverter();
                var (window, model) = await WindowFixture.OpenAsync(560, 640, language, null, dark, false, converter, null, pending.Task, WindowFixture.Plain());
                var one = FakeStorage.Drag(await FakeStorage.FileAsync(window, file));
                Send(window, RawDragEventType.DragEnter, new Point(280, 340), one);
                Save(window, folder, tag + "-analysing");

                // A Slice hot.
                pending.SetResult(new StartupResult(WindowFixture.Catalog, true, 0));
                await window.Reading;
                Dispatcher.UIThread.RunJobs();
                var donut = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<DonutView>().First();
                Send(window, RawDragEventType.DragOver, donut.TranslatePoint(DonutViewTests.Middle(donut.Face!, 0, 86), window)!.Value, one);
                Save(window, folder, tag + "-hot");

                // The ring, without a progress and with one.
                Send(window, RawDragEventType.Drop, donut.TranslatePoint(DonutViewTests.Middle(donut.Face!, 0, 86), window)!.Value, one);
                await converter.Called;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Save(window, folder, tag + "-ring-unknown");
                converter.Progress!.Report(new ProgressMessage { Fraction = 0.4 });
                Dispatcher.UIThread.RunJobs();
                Save(window, folder, tag + "-ring-progress");
                converter.Answer.SetResult(new ConversionResult { Error = ErrorCode.Cancelled });
                window.Close();
                ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = accent;

                // A refused drag.
                var (refused, _) = await WindowFixture.OpenAsync(560, 640, language, null, dark, false, null, null, null, WindowFixture.Plain());
                var two = FakeStorage.Drag(await FakeStorage.FileAsync(refused, file), await FakeStorage.FileAsync(refused, file));
                Send(refused, RawDragEventType.DragEnter, new Point(280, 340), two);
                Save(refused, folder, tag + "-refused");
                refused.Close();
                ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = accent;
                _ = model;
            }
        }
    });
}
