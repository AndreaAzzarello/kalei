using Kalei.Core.Broker;
using Kalei.Core.Detection;
using Kalei.Core.Ipc;
using Kalei.Core.Logging;
using Kalei.Core.Modules;
using Kalei.Core.Platform;

namespace Kalei.Core.Conversions;

/// <summary>The raw BGRA pixels of a Preview. Width x height x 4 bytes; the Core checked the length (IPC v1), the App only draws them (S3).</summary>
public sealed record PreviewImage(int Width, int Height, byte[] Bgra);

/// <summary>What the file card shows. A path never leaves the Core in a log; the display name does not either (S10).</summary>
public sealed record InspectedFile
{
    public required string Name { get; init; }

    public long Length { get; init; }

    /// <summary>The real Format from the header, null if unknown.</summary>
    public string? Format { get; init; }

    public string Category { get; init; } = "other";

    /// <summary>The MISMATCH notice: the extension claims <see cref="ExtensionFormat"/> (null if it names no Format Kalei knows) but the content is <see cref="Format"/>.</summary>
    public bool ExtensionMismatch { get; init; }

    public string? ExtensionFormat { get; init; }

    /// <summary>More than one frame or page: the Conversion keeps the first.</summary>
    public bool FirstFrameOnly { get; init; }

    /// <summary>Null if there is no Preview (not a picture, or the Worker could not make one: a neutral icon, not an error).</summary>
    public PreviewImage? Preview { get; init; }

    /// <summary>Set when the file could not be read at all.</summary>
    public ErrorCode? Error { get; init; }
}

/// <summary>What a Source looked like when it was read: the window compares two of them before a Conversion (UX only; the Broker stays the authority).</summary>
public sealed record SourceStamp(long Length, DateTime LastWriteUtc, string? Format);

public interface IFileInspector
{
    Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken);

    /// <summary>Length, last write and Format from the header (blocking file read: call it off the UI thread). Null if the file cannot be read.</summary>
    SourceStamp? Stamp(string path);
}

/// <summary>
/// What the main window learns about a dropped file (architecture, "Conversion lifecycle", steps 1 and 2): the Format from the header in the Core,
/// the frame count by a Probe and the picture by a Preview, both in a sandboxed Worker. The App never decodes anything.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The SemaphoreSlim never has AvailableWaitHandle read, so it holds no operating-system resource; the inspector lives as long as the window.")]
public sealed class FileInspector(ISandboxLauncher launcher, ModuleCatalog catalog, IKaleiLog log, ConversionLimits? limits = null, WatchdogTimes? times = null) : IFileInspector
{
    private readonly ConversionLimits _limits = limits ?? new ConversionLimits();

    /// <summary>The most Workers (Probe and Preview) alive at once for the whole window; the other requests wait (ticket 13). A Conversion has its own Worker and is not counted.</summary>
    public const int MaxWorkers = 2;

    /// <summary>
    /// From Cancel to the kill for a Probe or a Preview. A Conversion gives its Worker 3 s to clean up a half-written Output; these two requests only read
    /// and write nothing, so there is nothing to clean up, and a file dropped over an older one must not wait for the older Worker to answer.
    /// </summary>
    public static readonly TimeSpan CancelGrace = TimeSpan.FromMilliseconds(500);

    private readonly WatchdogTimes _times = times ?? WatchdogTimes.Default with { CancelGrace = CancelGrace };
    private readonly SemaphoreSlim _slots = new(MaxWorkers);

    /// <summary>Longest side of the Preview, in pixels (the limit of the IPC is 512).</summary>
    public const int PreviewSize = 256;

    public async Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(path);
        DetectionResult detected;
        long length;
        try
        {
            (detected, length) = ReadHeader(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new InspectedFile { Name = name, Error = ErrorCode.Io };
        }

        var info = new InspectedFile
        {
            Name = name,
            Length = length,
            Format = detected.Format,
            Category = detected.Category,
            ExtensionMismatch = detected.ExtensionMismatch,
            ExtensionFormat = detected.ExtensionMismatch ? FormatDetection.FormatOfExtension(Path.GetExtension(path)) : null,
        };
        if (length > Math.Min(_limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes))
        {
            return info with { Error = ErrorCode.Size }; // the same limit as a Conversion: no Worker is started for a file that could not be converted
        }

        if (detected.Format is null)
        {
            return info;
        }

        var probe = await AskAsync(path, h => new ProbeMessage { Source = h, Candidate = detected.Format }, IpcLimits.ProbeTimeout, cancellationToken).ConfigureAwait(false);
        var frames = (probe?.Answer as ProbeResultMessage)?.Properties.Frames;
        var preview = await AskAsync(path, h => new PreviewMessage { Source = h, MaxSize = PreviewSize }, IpcLimits.PreviewTimeout, cancellationToken).ConfigureAwait(false);
        return info with
        {
            FirstFrameOnly = frames > 1,
            Preview = preview is { Answer: PreviewDataMessage d, Pixels: { } pixels } ? new PreviewImage(d.Width, d.Height, pixels) : null,
        };
    }

    public SourceStamp? Stamp(string path) => ReadStamp(path);

    /// <inheritdoc cref="IFileInspector.Stamp"/>
    public static SourceStamp? ReadStamp(string path)
    {
        try
        {
            var (detected, length) = ReadHeader(path);
            return new SourceStamp(length, File.GetLastWriteTimeUtc(path), detected.Format);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The Format of a file from its first 64 KB at most (S3), for a file the user is still dragging (ticket 12b): opened read-only with every share
    /// allowed and closed at once, so nothing stays locked while the drag goes on. Null if the file cannot be read (locked, denied, gone, a share that does
    /// not answer): the Donut then offers nothing, and the drop takes the normal way. Blocking: call it off the UI thread.
    /// </summary>
    public static DetectionResult? Sniff(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);
            var header = new byte[HeaderDetector.MaxHeaderBytes];
            var read = HeaderReader.Read(stream, header);
            return FormatDetection.Classify(header.AsSpan(0, read), Path.GetExtension(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>The Format and the size of a Source from its first 64 KB at most (S3). Shared with the Conversion.</summary>
    internal static (DetectionResult Detected, long Length) ReadHeader(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
        var header = new byte[HeaderDetector.MaxHeaderBytes];
        var read = HeaderReader.Read(stream, header);
        return (FormatDetection.Classify(header.AsSpan(0, read), Path.GetExtension(path)), stream.Length);
    }

    // A fresh handle for each request: a Worker's read moves the offset that the inherited handle shares (see the Broker).
    // The slot is given back only when RunAsync returns, that is after the Worker has been ended, so the limit counts live processes. A request that is
    // cancelled while it waits (or before) starts nothing.
    private async Task<RequestOutcome?> AskAsync(string path, Func<int, IpcMessage> request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            using var source = FileBroker.OpenForInspection(path);
            var outcome = await new WorkerSession(launcher, catalog, log, _times).RunAsync(
                request((int)source.DangerousGetHandle()),
                new RequestOptions { Timeout = timeout, Handles = [source], MemoryLimitBytes = Math.Min(_limits.WorkerMemoryBytes, ConversionLimits.HardMaxWorkerMemoryBytes) },
                null,
                cancellationToken).ConfigureAwait(false);
            return outcome.Succeeded ? outcome : null;
        }
        catch (BrokerException)
        {
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }
}
