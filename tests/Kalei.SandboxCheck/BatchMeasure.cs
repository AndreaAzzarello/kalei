using System.Diagnostics;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Logging;
using Kalei.Core.Modules;
using Kalei.Platform.Windows.Sandbox;
using Kalei.Tests.Images;

namespace Kalei.SandboxCheck;

/// <summary>
/// Ticket 14a, criterion 6: a Batch with the real sandbox and the real Worker, measured from a process that does nothing else. The files are made by
/// a run of their own (<c>batch-files</c>), so that making them does not count in the peak working set.
/// </summary>
internal static class BatchMeasure
{
    public static int MakeFiles(string folder, int count, int side)
    {
        for (var i = 0; i < count; i++)
        {
            var sub = Path.Combine(folder, $"{i / 1000:00}");
            Directory.CreateDirectory(sub);
            PngEncoder.Write(Path.Combine(sub, $"{i:00000}.png"), side, side);
        }

        Console.WriteLine($"made {count} PNG files of {side} x {side} in {folder}");
        return 0;
    }

    public static async Task<object> RunAsync(string workerFolder, string profile, string files, string work)
    {
        var limits = new ConversionLimits();
        var catalog = ModuleCatalog.LoadFolder(Path.Combine(workerFolder, "modules"));
        var launcher = new WindowsSandboxLauncher(new SandboxSetup(profile, workerFolder), Path.Combine(workerFolder, "Kalei.Worker.Builtin.exe"));
        var output = Path.Combine(work, "output");
        var journal = Path.Combine(work, "journal");
        Directory.CreateDirectory(output);
        var parallel = limits.ParallelWorkers(Environment.ProcessorCount);
        var converter = new ConversionRunner(launcher, catalog, new NoLog(), new ConversionJournal(journal), limits);

        var clock = Stopwatch.StartNew();
        var scan = BatchScanner.Scan([files], catalog, limits, CancellationToken.None);
        var scanSeconds = clock.Elapsed.TotalSeconds;
        if (scan.Error is { } refused)
        {
            return new { refused = refused.ToString() };
        }

        using var over = new CancellationTokenSource();
        var workerPeak = 0L;
        var sampler = Task.Run(async () =>
        {
            while (!over.IsCancellationRequested)
            {
                foreach (var worker in Process.GetProcessesByName("Kalei.Worker.Builtin"))
                {
                    using (worker)
                    {
                        try
                        {
                            workerPeak = Math.Max(workerPeak, worker.PeakWorkingSet64);
                        }
                        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                        {
                            // it ended between the two calls
                        }
                    }
                }

                await Task.Delay(100);
            }
        });

        clock.Restart();
        var outcomes = await new BatchRunner(converter, parallel).RunAsync(scan.Items, "webp", output, null, new Counter(scan.Items.Count), CancellationToken.None);
        var runSeconds = clock.Elapsed.TotalSeconds;
        await over.CancelAsync();
        await sampler;

        using var me = Process.GetCurrentProcess();
        return new
        {
            os = Environment.OSVersion.VersionString,
            processors = Environment.ProcessorCount,
            parallel,
            files = scan.Items.Count,
            results = outcomes.GroupBy(o => $"{o.Status} {o.Error}".Trim()).ToDictionary(g => g.Key, g => g.Count()),
            scanSeconds = Math.Round(scanSeconds, 1),
            runSeconds = Math.Round(runSeconds, 1),
            millisecondsPerFile = Math.Round(runSeconds * 1000 / scan.Items.Count, 1),
            corePeakWorkingSetMB = me.PeakWorkingSet64 / (1024 * 1024),
            workerPeakWorkingSetMB = workerPeak / (1024 * 1024),
            journalEntriesLeft = Directory.Exists(journal) ? Directory.GetFiles(journal).Length : 0,
            temporaryFilesLeft = Directory.GetFiles(output, "*.tmp", SearchOption.AllDirectories).Length,
        };
    }

    // One line every 500 files, on stderr, so the run can be followed and stdout stays the JSON.
    private sealed class Counter(int total) : IProgress<BatchUpdate>
    {
        private int _finished;

        public void Report(BatchUpdate value)
        {
            if (value.Outcome.Status is not (BatchStatus.Queued or BatchStatus.Converting) && Interlocked.Increment(ref _finished) % 500 == 0)
            {
                Console.Error.WriteLine($"{DateTime.Now:HH:mm:ss}  {_finished} of {total}");
            }
        }
    }

    private sealed class NoLog : IKaleiLog
    {
        public void Write(LogEvent logEvent)
        {
        }
    }
}
