using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Logging;
using Kalei.Core.Modules;
using Kalei.Platform.Windows;
using Kalei.Platform.Windows.Sandbox;

namespace Kalei.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        StartupMarks.Mark("frameworkReady");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && OperatingSystem.IsWindows())
        {
            desktop.MainWindow = CreateWindow(desktop);
            StartupMarks.Mark("windowCreated");
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Windows only until the other systems have their adapters (ADR 0010). The window comes first; the recovery, the manifests and the
    // sandbox set-up start after its second frame (AppStartup), and nothing is inspected or converted before they are done.
    [SupportedOSPlatform("windows")]
    private static MainWindow CreateWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var layout = new WindowsInstallerLayout(AppContext.BaseDirectory);
        var folder = layout.WorkerDirectory;
        var setup = SandboxSetup.ForBuiltinWorker(folder);
        var ready = new TaskCompletionSource<StartupResult>();
        var journal = ConversionJournal.In(WindowsPlatformPaths.ForCurrentUser(layout));
        var launcher = new WindowsSandboxLauncher(setup, Path.Combine(folder, "Kalei.Worker.Builtin.exe"));
        var inspector = new LateInspector(ready.Task, catalog => new FileInspector(launcher, catalog ?? new ModuleCatalog([]), new NoLog()));
        var limits = new ConversionLimits(); // one instance: the limit the window names is the limit the Conversion enforces
        var converter = new LateConverter(ready.Task, catalog => new ConversionRunner(launcher, catalog, new NoLog(), journal, limits));
        var text = new Localizer(System.Globalization.CultureInfo.CurrentUICulture.Name);
        var model = new MainViewModel(inspector, ready.Task, text, converter, new WindowsShellReveal(), limits) { AskOnClash = StartupMarks.AskOnConflict };

        var window = new MainWindow(model, WindowsAnimations.Enabled, () =>
        {
            var startup = new AppStartup(journal, () => ModuleCatalog.LoadFolder(Path.Combine(folder, "modules")), () => setup.Prepare() == SandboxSetupStatus.Ready);
            _ = startup.Ready.ContinueWith(t =>
            {
                StartupMarks.Mark("ready");
                ready.TrySetResult(t.IsCompletedSuccessfully ? t.Result : new StartupResult(null, false, 0));
                if (StartupMarks.OutputFile is not null)
                {
                    // Measuring: the report is written once everything is up, then the App closes by itself.
                    StartupMarks.WriteReport("shipped");
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
                }
            }, TaskScheduler.Default);
        }, text, ready.Task, StartupMarks.DragFile);
        window.Probe = StartupMarks.BatchFile is { } marks ? new GapProbe(marks) : null;
        return window;
    }

    /// <summary>Builds the real inspector once the manifests are known, and keeps that one: the limit of two inspection Workers lives in it, so a new inspector for each file would limit nothing.</summary>
    internal sealed class LateInspector(Task<StartupResult> ready, Func<ModuleCatalog?, FileInspector> create) : IFileInspector
    {
        private FileInspector? _inspector;

        public async Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken)
        {
            var catalog = (await ready.ConfigureAwait(false)).Catalog;
            return await LazyInitializer.EnsureInitialized(ref _inspector, () => create(catalog)).InspectAsync(path, cancellationToken).ConfigureAwait(false);
        }

        // The stamp needs no catalog: the window compares two of them before a Conversion (no default body in the interface, so this cannot be forgotten).
        public SourceStamp? Stamp(string path) => FileInspector.ReadStamp(path);
    }

    /// <summary>Builds the runner on the first Convert, so nothing about a Conversion is loaded at start-up.</summary>
    private sealed class LateConverter(Task<StartupResult> ready, Func<ModuleCatalog, ConversionRunner> create) : IFileConverter
    {
        public async Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null)
        {
            var start = await ready.ConfigureAwait(false);
            if (start.Catalog is not { } catalog || !start.SandboxReady)
            {
                return new ConversionResult { Error = ErrorCode.Sandbox };
            }

            // The runner reads the header and opens both files before its first await: that must not run on the UI thread.
            return await Task.Run(() => create(catalog).ConvertAsync(sourcePath, outputFolder, targetFormat, progress, cancellationToken, clash), CancellationToken.None).ConfigureAwait(false);
        }
    }

    // The log file writer is ticket 26; until then nothing is written (and so, by construction, nothing with a path, S10).
    private sealed class NoLog : IKaleiLog
    {
        public void Write(LogEvent logEvent)
        {
        }
    }
}
