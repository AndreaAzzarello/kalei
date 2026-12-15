using Kalei.Core.Platform;

namespace Kalei.Core.Conversions;

/// <summary>The Limits that apply to one Conversion (docs/architecture.md, "Limits"). Defaults are the table's; Settings → Limits changes them later (ticket 28).</summary>
public sealed record ConversionLimits
{
    /// <summary>The hard maximum of the table: what Settings can never raise a limit above, and what a Worker uses when it has no <c>limits</c> (a Preview).</summary>
    public const long HardMaxPixels = 500_000_000;

    public const long HardMaxImageBytes = 4L * 1024 * 1024 * 1024;

    public const long HardMaxWorkerMemoryBytes = 4L * 1024 * 1024 * 1024;

    /// <summary>Source file size, images (E_SIZE).</summary>
    public long MaxImageBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Pixels per image (E_PIXELS).</summary>
    public long MaxPixels { get; init; } = 250_000_000;

    /// <summary>Memory of one Worker (E_MEM).</summary>
    public long WorkerMemoryBytes { get; init; } = WorkerStart.DefaultMemoryLimitBytes;

    /// <summary>The cap of the timeout: 15 minutes by default, 30 at most.</summary>
    public TimeSpan MaxTimeout { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>2 minutes plus 1 minute per 100 MB of Source, at most <see cref="MaxTimeout"/>.</summary>
    public TimeSpan TimeoutFor(long sourceBytes)
    {
        var perHundredMegabytes = sourceBytes / (100L * 1024 * 1024);
        var total = TimeSpan.FromMinutes(2) + TimeSpan.FromMinutes(perHundredMegabytes);
        return total < MaxTimeout ? total : MaxTimeout;
    }
}
