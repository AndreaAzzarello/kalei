using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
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
        var model = new MainViewModel(inspector, ready.Task, new Localizer(System.Globalization.CultureInfo.CurrentUICulture.Name));

        return new MainWindow(model, WindowsAnimations.Enabled, () =>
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
        });
    }

    /// <summary>Builds the real inspector once the manifests are known.</summary>
    private sealed class LateInspector(Task<StartupResult> ready, Func<ModuleCatalog?, FileInspector> create) : IFileInspector
    {
        public async Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken) =>
            await create((await ready.ConfigureAwait(false)).Catalog).InspectAsync(path, cancellationToken).ConfigureAwait(false);
    }

    // The log file writer is ticket 26; until then nothing is written (and so, by construction, nothing with a path, S10).
    private sealed class NoLog : IKaleiLog
    {
        public void Write(LogEvent logEvent)
        {
        }
    }
}
