using Avalonia;
using Kalei.Platform.Windows;
using Kalei.Platform.Windows.Sandbox;

namespace Kalei.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        StartupMarks.Mark("main");
        StartupMarks.OutputFile = StartupMarks.FileFrom(args);
        StartupMarks.DragFile = StartupMarks.DragFileFrom(args);
        StartupMarks.AskOnConflict = StartupMarks.AskOnConflictFrom(args);
        StartupMarks.BatchFile = StartupMarks.BatchFileFrom(args);

        // The clean-up command runs before anything else and opens no window (Windows only: the sandbox adapters of
        // the other systems come with their own spikes, ADR 0010). With any other arguments nothing is built or read here: the window comes first.
        if (OperatingSystem.IsWindows() && args is [SandboxCommandLine.RemoveSandbox]
            && SandboxCommandLine.TryRun(args, SandboxSetup.ForBuiltinWorker(new WindowsInstallerLayout(AppContext.BaseDirectory).WorkerDirectory)) is { } exitCode)
        {
            return exitCode;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();
}
