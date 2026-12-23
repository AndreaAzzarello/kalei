using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Kalei.App;

/// <summary>
/// Time markers of the cold start (ticket 10a, criterion 8; the method of tickets 03c and W7). A mark is a name and the UTC time and costs nothing
/// that matters; the report is written once, after the last mark, only if the App was started with <c>--startup-marks &lt;file&gt;</c>, so the
/// binary that is measured is the binary that ships. Times are milliseconds from the creation of the process. "runtime" is the first managed code
/// (apphost, runtime start); "frame2" is the second frame after the window opened, the figure of W7; "ready" is the moment the recovery, the
/// manifests and the sandbox set-up are done and the first file may be inspected. No path, user name or computer name is ever written (S10).
/// </summary>
public static class StartupMarks
{
    public const string Argument = "--startup-marks";

    /// <summary>Ticket 12b, W10: the report of the first drag over the window goes to this file.</summary>
    public const string DragArgument = "--drag-marks";

    /// <summary>Ticket 15, for trying it by hand until Settings (ticket 24) has the selector: starts the App with the name clash mode "ask every time". Without it a taken name is renamed automatically.</summary>
    public const string AskOnConflictArgument = "--ask-on-conflict";

    /// <summary>Ticket 14b: the longest stops of the UI thread during a Batch go to this file (<see cref="GapProbe"/>). It combines with <see cref="AskOnConflictArgument"/>.</summary>
    public const string BatchArgument = "--batch-marks";

    private static readonly string[] Names = new string[16];
    private static readonly long[] Ticks = new long[16];
    private static int s_count;

    /// <summary>Where the report goes; null when the App was not asked to measure.</summary>
    public static string? OutputFile { get; set; }

    /// <summary>Where the report of the first drag goes; null when the App was not asked to measure it.</summary>
    public static string? DragFile { get; set; }

    /// <summary>Where the gaps of the UI thread go; null when the App was not asked to measure them.</summary>
    public static string? BatchFile { get; set; }

    /// <summary>True when the App was started with <see cref="AskOnConflictArgument"/>.</summary>
    public static bool AskOnConflict { get; set; }

    [ModuleInitializer]
    internal static void Init() => Mark("runtime");

    public static void Mark(string name)
    {
        var i = Interlocked.Increment(ref s_count) - 1;
        if (i < Names.Length)
        {
            Names[i] = name;
            Ticks[i] = DateTime.UtcNow.Ticks;
        }
    }

    /// <summary>Forgets the marks so far. For tests only: every window a test opens adds three, and the table holds 16.</summary>
    public static void Reset() => Interlocked.Exchange(ref s_count, 0);

    /// <summary>The file named after <c>--startup-marks</c>, or null if the arguments are anything else.</summary>
    public static string? FileFrom(string[] args) => args is [Argument, { Length: > 0 } file] ? file : null;

    /// <summary>True if <c>--ask-on-conflict</c> is among the arguments. It does not combine with <c>--drag-marks</c> or <c>--startup-marks</c>, which only match their own two arguments.</summary>
    public static bool AskOnConflictFrom(string[] args) => args.Contains(AskOnConflictArgument, StringComparer.Ordinal);

    /// <summary>The file named after <c>--drag-marks</c>, or null if the arguments are anything else.</summary>
    public static string? DragFileFrom(string[] args) => args is [DragArgument, { Length: > 0 } file] ? file : null;

    /// <summary>The file named after <c>--batch-marks</c>, wherever it stands among the arguments; null without one.</summary>
    public static string? BatchFileFrom(string[] args)
    {
        var at = Array.IndexOf(args, BatchArgument);
        return at >= 0 && at + 1 < args.Length && args[at + 1].Length > 0 ? args[at + 1] : null;
    }

    /// <summary>Appends one JSON line to <paramref name="target"/> (default <see cref="OutputFile"/>); false if there is nothing to write.</summary>
    public static bool WriteReport(string build, string? target = null)
    {
        if ((target ?? OutputFile) is not { } file)
        {
            return false;
        }

        var inv = CultureInfo.InvariantCulture;
        using var process = Process.GetCurrentProcess();
        var t0 = process.StartTime.ToUniversalTime().Ticks;
        var line = new StringBuilder(512);
        line.Append("{\"build\":\"").Append(build).Append("\",\"marks\":{");
        var n = Math.Min(s_count, Names.Length);
        for (var i = 0; i < n; i++)
        {
            line.Append(i > 0 ? "," : "").Append('"').Append(Names[i]).Append("\":").Append(((Ticks[i] - t0) / 10000.0).ToString("F1", inv));
        }

        line.Append("},\"assemblies\":").Append(AppDomain.CurrentDomain.GetAssemblies().Length.ToString(inv))
            .Append(",\"cpuMs\":").Append(process.TotalProcessorTime.TotalMilliseconds.ToString("F0", inv))
            .Append(",\"peakWorkingSetMB\":").Append((process.PeakWorkingSet64 / 1048576.0).ToString("F1", inv))
            .Append(",\"cpus\":").Append(Environment.ProcessorCount.ToString(inv)).Append("}\n");
        try
        {
            File.AppendAllText(file, line.ToString());
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return false; // a measure never stops the App
        }

        return true;
    }
}
