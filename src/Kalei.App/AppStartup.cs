using Kalei.Core.Broker;
using Kalei.Core.Modules;

namespace Kalei.App;

/// <summary>What the start-up found. A null catalog or a sandbox that is not ready means nothing can be converted; the window says so.</summary>
public sealed record StartupResult(ModuleCatalog? Catalog, bool SandboxReady, int Recovered);

/// <summary>
/// The work that must not delay the window (ticket 10a, criteria 8 and 9): clean up what a crashed Kalei left, load the manifests and
/// prepare the sandbox, all on a thread-pool thread. <see cref="Ready"/> ends when the three are done; every Probe, Preview and
/// Conversion awaits it, so none starts before the recovery has finished.
/// </summary>
public sealed class AppStartup
{
    public AppStartup(ConversionJournal journal, Func<ModuleCatalog> loadCatalog, Func<bool> prepareSandbox) =>
        Ready = Task.Run(() =>
        {
            var recovered = journal.Recover();
            ModuleCatalog? catalog;
            try
            {
                catalog = loadCatalog();
            }
            catch (Exception e) when (e is ManifestException or IOException or UnauthorizedAccessException)
            {
                catalog = null; // the message of the exception may hold a path (S10)
            }

            return new StartupResult(catalog, prepareSandbox(), recovered);
        });

    public Task<StartupResult> Ready { get; }
}
