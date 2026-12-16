using System.Text.Json;
using Kalei.Core.Broker;
using Kalei.Core.Detection;
using Kalei.Core.Ipc;
using Kalei.Core.Logging;
using Kalei.Core.Modules;
using Kalei.Core.Platform;

namespace Kalei.Core.Conversions;

/// <summary>The one thing a window needs from the Conversion: run it, report progress, stop it on cancel.</summary>
public interface IFileConverter
{
    Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken);
}

/// <summary>What a user may be told next to a finished Conversion. It never stops one.</summary>
public enum ConversionNotice
{
    /// <summary>The content is not what the extension says (the content wins).</summary>
    Mismatch,

    /// <summary>The Source has several frames or pages; only the first was converted.</summary>
    FirstFrameOnly,

    /// <summary>Some characters could not be kept.</summary>
    LossyEncoding,
}

/// <summary>How one Conversion ended. <see cref="OutputPath"/> is set only on success; a failure leaves no partial Output file.</summary>
public sealed record ConversionResult
{
    public ErrorCode? Error { get; init; }

    public ProtocolReason? Reason { get; init; }

    public string? OutputPath { get; init; }

    public IReadOnlyList<ConversionNotice> Notices { get; init; } = [];

    public bool Succeeded => Error is null;
}

/// <summary>
/// One Conversion from a Source file to an Output file, through the Core API only (architecture, "Conversion lifecycle", steps 1 to 6):
/// the Format is read from the header, the pair must be in a manifest, the Broker opens both files, one sandboxed Worker converts,
/// and the Output gets its final name only if the Worker said it succeeded. The Queue (ticket 14a) will call this once per file.
/// </summary>
public sealed class ConversionRunner(ISandboxLauncher launcher, ModuleCatalog catalog, IKaleiLog log, ConversionJournal journal, ConversionLimits limits) : IFileConverter
{
    public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken) =>
        ConvertAsync(sourcePath, outputFolder, targetFormat, new Dictionary<string, JsonElement>(), cancellationToken, progress);

    public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, CancellationToken cancellationToken) =>
        ConvertAsync(sourcePath, outputFolder, targetFormat, new Dictionary<string, JsonElement>(), cancellationToken);

    /// <param name="options">The values the user set for this pair; a value out of range ends with <c>E_UNSUPPORTED_OPTION</c> before any file is opened. Defaults are the Worker's business.</param>
    /// <param name="progress">Receives the Worker's <c>Progress</c> frames as they arrive (on the calling thread's context if <see cref="Progress{T}"/>); the values are the Worker's, so the receiver must not trust them.</param>
    public async Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IReadOnlyDictionary<string, JsonElement> options, CancellationToken cancellationToken, IProgress<ProgressMessage>? progress = null)
    {
        DetectionResult detected;
        long length;
        try
        {
            (detected, length) = FileInspector.ReadHeader(sourcePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new ConversionResult { Error = ErrorCode.Io };
        }

        if (detected.Format is not { } from || catalog.ModuleFor(from, targetFormat) is not { } module)
        {
            return new ConversionResult { Error = ErrorCode.Format };
        }

        if (OptionValidator.Resolve(module, from, targetFormat, options) is null)
        {
            return new ConversionResult { Error = ErrorCode.UnsupportedOption };
        }

        if (length > Math.Min(limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes))
        {
            return new ConversionResult { Error = ErrorCode.Size };
        }

        List<ConversionNotice> notices = detected.ExtensionMismatch ? [ConversionNotice.Mismatch] : [];
        BrokeredConversion job;
        try
        {
            job = new FileBroker(journal).Open(sourcePath, outputFolder, from, targetFormat);
        }
        catch (BrokerException e)
        {
            return new ConversionResult { Error = e.Code, Notices = notices };
        }

        using (job)
        {
            var request = new ConvertMessage
            {
                From = from,
                To = targetFormat,
                Source = (int)job.Source.DangerousGetHandle(),
                Output = (int)job.Output.DangerousGetHandle(),
                Options = new Dictionary<string, JsonElement>(options),
                Limits = new ConvertLimits
                {
                    Pixels = Math.Min(limits.MaxPixels, ConversionLimits.HardMaxPixels),
                    Depth = 64,
                    YamlAliases = 100,
                    ExpansionRatio = 100,
                    UncompressedBytes = 1_073_741_824,
                },
            };
            var session = new WorkerSession(launcher, catalog, log, WatchdogTimes.Default);
            var outcome = await session.RunAsync(
                request,
                new RequestOptions
                {
                    Timeout = limits.TimeoutFor(length),
                    SourceSize = job.SourceLength,
                    Handles = [job.Source, job.Output],
                    MemoryLimitBytes = Math.Min(limits.WorkerMemoryBytes, ConversionLimits.HardMaxWorkerMemoryBytes),
                },
                progress,
                cancellationToken).ConfigureAwait(false);

            if (!outcome.Succeeded)
            {
                job.Abort(); // the Worker is gone (the session ends it): the partial file and the journal entry are removed
                return new ConversionResult { Error = outcome.Error, Reason = outcome.Reason, Notices = notices };
            }

            var result = (ResultMessage)outcome.Answer!;
            foreach (var warning in result.Warnings ?? [])
            {
                notices.Add(warning == Notice.FirstFrameOnly ? ConversionNotice.FirstFrameOnly : ConversionNotice.LossyEncoding);
            }

            try
            {
                return new ConversionResult { OutputPath = job.Commit(result.OutputBytes), Notices = notices };
            }
            catch (BrokerException e)
            {
                return new ConversionResult { Error = e.Code, Notices = notices };
            }
        }
    }
}
