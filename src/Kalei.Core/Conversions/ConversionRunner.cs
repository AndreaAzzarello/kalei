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
    /// <param name="clash">"Ask every time": the rule that decides a name clash before anything is written. Null renames automatically.</param>
    Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null);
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

    /// <summary>The user answered a name clash with Skip: nothing was converted and nothing written. Not an error, so it has no code (IPC unchanged).</summary>
    public bool Skipped { get; init; }

    public bool Succeeded => Error is null && !Skipped;
}

/// <summary>
/// One Conversion from a Source file to an Output file, through the Core API only (architecture, "Conversion lifecycle", steps 1 to 6):
/// the Format is read from the header, the pair must be in a manifest, the Broker opens both files, one sandboxed Worker converts,
/// and the Output gets its final name only if the Worker said it succeeded. The Queue (ticket 14a) will call this once per file.
/// </summary>
public sealed class ConversionRunner(ISandboxLauncher launcher, ModuleCatalog catalog, IKaleiLog log, ConversionJournal journal, ConversionLimits limits) : IFileConverter
{
    public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IProgress<ProgressMessage>? progress, CancellationToken cancellationToken, ClashRule? clash = null) =>
        ConvertAsync(sourcePath, outputFolder, targetFormat, new Dictionary<string, JsonElement>(), cancellationToken, progress, clash);

    public Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, CancellationToken cancellationToken) =>
        ConvertAsync(sourcePath, outputFolder, targetFormat, new Dictionary<string, JsonElement>(), cancellationToken);

    /// <param name="options">The values the user set for this pair; a value out of range ends with <c>E_UNSUPPORTED_OPTION</c> before any file is opened. Defaults are the Worker's business.</param>
    /// <param name="progress">Receives the Worker's <c>Progress</c> frames as they arrive (on the calling thread's context if <see cref="Progress{T}"/>); the values are the Worker's, so the receiver must not trust them.</param>
    /// <param name="clash">With a rule, a taken name is put to the user after the first checks and before the Broker opens anything; Skip ends here. Then the checks run again, because the file may have changed while the question was open.</param>
    public async Task<ConversionResult> ConvertAsync(string sourcePath, string outputFolder, string targetFormat, IReadOnlyDictionary<string, JsonElement> options, CancellationToken cancellationToken, IProgress<ProgressMessage>? progress = null, ClashRule? clash = null)
    {
        if (Check(sourcePath, targetFormat, options, out var from, out var length, out var notices) is { } refused)
        {
            return refused;
        }

        if (clash is not null && FileBroker.NameTaken(outputFolder, sourcePath, targetFormat))
        {
            try
            {
                if (await clash.DecideAsync(FileBroker.FirstName(sourcePath, targetFormat), outputFolder, cancellationToken).ConfigureAwait(false) == ClashAnswer.Skip)
                {
                    return new ConversionResult { Skipped = true, Notices = notices };
                }
            }
            catch (OperationCanceledException)
            {
                return new ConversionResult { Error = ErrorCode.Cancelled };
            }

            // The answer may have taken minutes: what was checked before is not true any more. Look again (a moved, deleted, changed or grown file ends here).
            if (Check(sourcePath, targetFormat, options, out from, out length, out notices) is { } changed)
            {
                return changed;
            }
        }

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

    /// <summary>Header, pair, options and size: everything that can be refused before a file is opened. Null if the Conversion may go on.</summary>
    private ConversionResult? Check(string sourcePath, string targetFormat, IReadOnlyDictionary<string, JsonElement> options, out string from, out long length, out List<ConversionNotice> notices)
    {
        from = "";
        length = 0;
        notices = [];
        DetectionResult detected;
        try
        {
            (detected, length) = FileInspector.ReadHeader(sourcePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new ConversionResult { Error = ErrorCode.Io };
        }

        if (detected.Format is not { } format || catalog.ModuleFor(format, targetFormat) is not { } module)
        {
            return new ConversionResult { Error = ErrorCode.Format };
        }

        from = format;
        if (OptionValidator.Resolve(module, from, targetFormat, options) is null)
        {
            return new ConversionResult { Error = ErrorCode.UnsupportedOption };
        }

        if (length > Math.Min(limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes))
        {
            return new ConversionResult { Error = ErrorCode.Size };
        }

        notices = detected.ExtensionMismatch ? [ConversionNotice.Mismatch] : [];
        return null;
    }
}
