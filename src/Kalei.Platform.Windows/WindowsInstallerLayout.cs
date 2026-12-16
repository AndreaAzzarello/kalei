using Kalei.Core.Platform;

namespace Kalei.Platform.Windows;

/// <summary>Portable when a <c>kalei.portable</c> marker file sits next to the executable (settings.md).</summary>
public sealed class WindowsInstallerLayout : IInstallerLayout
{
    public const string PortableMarker = "kalei.portable";

    public WindowsInstallerLayout(string applicationDirectory)
    {
        ApplicationDirectory = applicationDirectory;
        Mode = File.Exists(Path.Combine(applicationDirectory, PortableMarker)) ? InstallMode.Portable : InstallMode.Installed;
    }

    public InstallMode Mode { get; }

    public string ApplicationDirectory { get; }

    /// <summary>
    /// Where the built-in Worker lives: its own folder next to the App. The App and the Worker are both published self-contained and trimmed, and
    /// each trimming keeps only what its own program uses, so they cannot share one folder (the second publish would overwrite the first's
    /// libraries). The sandbox access is granted on this folder only, never on the App's. Ticket 30 builds this layout; ticket 31 grants the access.
    /// </summary>
    public string WorkerDirectory => Path.Combine(ApplicationDirectory, "worker");
}
