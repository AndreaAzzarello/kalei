using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Core.Platform;
using Kalei.Tests.Modules;

namespace Kalei.Tests.App;

/// <summary>Builds the real window with a ViewModel in each state of ticket 10a.</summary>
internal static class WindowFixture
{
    public static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    private sealed class FixedInspector(InspectedFile file, Task? gate) : IFileInspector
    {
        public SourceStamp? Stamp(string path) => null;

        public async Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken)
        {
            if (gate is not null)
            {
                await gate; // a load that the test finishes by hand
            }

            return file;
        }
    }

    /// <summary>A converter that the test finishes by hand, so a window can be held in any state of ticket 10b with no timer.</summary>
    public sealed class ManualConverter : IFileConverter
    {
        private readonly TaskCompletionSource _called = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<ConversionResult> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IProgress<ProgressMessage>? Progress { get; private set; }

        public CancellationToken Token { get; private set; }

        public string? TargetFormat { get; private set; }

        /// <summary>The rule the window passed (ticket 15); null when it is not in "ask" mode.</summary>
        public ClashRule? Clash { get; private set; }

        /// <summary>Completes once the window has reached the converter (it re-reads the file first).</summary>
        public Task Called => _called.Task.WaitAsync(TimeSpan.FromSeconds(60));

        public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            Progress = progress;
            TargetFormat = targetFormat;
            Token = cancellationToken;
            Clash = clash;
            _called.TrySetResult();
            return Answer.Task;
        }
    }

    public sealed class RecordingReveal : IShellReveal
    {
        public List<string> Paths { get; } = [];

        public void Reveal(string path) => Paths.Add(path);
    }

    public static InspectedFile Worst(string language) => new()
    {
        // The worst case: a 200-character name, the mismatch notice and the first-frame note together, and a preview.
        Name = new string('x', 196) + ".gif",
        Length = 1_572_864_000,
        Format = "gif",
        Category = "image",
        ExtensionMismatch = true,
        ExtensionFormat = language == "it" ? "jpg" : "png",
        FirstFrameOnly = true,
        Preview = new PreviewImage(64, 48, new byte[64 * 48 * 4]),
    };

    public static InspectedFile Plain() => new()
    {
        Name = "holiday.png",
        Length = 482_000,
        Format = "png",
        Category = "image",
        Preview = MakePreview(),
    };

    // A little gradient, so that a captured frame shows that the preview is drawn.
    private static PreviewImage MakePreview()
    {
        var pixels = new byte[96 * 64 * 4];
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 96; x++)
            {
                var i = ((y * 96) + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(40 + (x * 2)), (byte)(90 + y), (byte)(200 - x), 255);
            }
        }

        return new PreviewImage(96, 64, pixels);
    }

    /// <summary>Opens the window at the given client size, with the file loaded (null: the empty state), and lets layout and the first frames finish.</summary>
    public static async Task<(MainWindow Window, MainViewModel Model)> OpenAsync(double width, double height, string language, InspectedFile? file, bool dark = false, bool animations = false,
        IFileConverter? converter = null, IShellReveal? reveal = null, Task<StartupResult>? ready = null, InspectedFile? inspected = null, string? dragMarks = null, Task? inspectGate = null,
        TimeProvider? clock = null)
    {
        var text = new Localizer(language);
        var start = ready ?? Task.FromResult(new StartupResult(Catalog, true, 0));
        var model = new MainViewModel(new FixedInspector(file ?? inspected ?? new InspectedFile { Name = "" }, inspectGate), start, text, converter, reveal, clock: clock);
        var window = new MainWindow(model, () => animations, null, text, start, dragMarks) { Width = width, Height = height, WindowStartupLocation = WindowStartupLocation.Manual };
        Application.Current!.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        window.Show();
        if (file is not null)
        {
            await model.LoadAsync("C:\\samples\\file");
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, model);
    }
}
