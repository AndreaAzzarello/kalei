using Kalei.Core.Ipc;
using Kalei.Donut;

namespace Kalei.Core.Conversions;

public enum BatchStatus
{
    Queued,
    Converting,
    Done,
    Failed,

    /// <summary>Stopped by Cancel all (E_CANCELLED): not a failure, and Retry takes it up again.</summary>
    Cancelled,

    Skipped,
}

/// <summary>Where one row of a Batch stands. <see cref="Skip"/> is set only when it was skipped, <see cref="Error"/> when it failed or was cancelled.</summary>
public sealed record BatchOutcome(BatchStatus Status)
{
    public SkipReason? Skip { get; init; }

    public ErrorCode? Error { get; init; }

    public string? OutputPath { get; init; }

    public IReadOnlyList<ConversionNotice> Notices { get; init; } = [];
}

/// <param name="Index">The position of the row in the items of the run.</param>
public sealed record BatchUpdate(int Index, BatchOutcome Outcome);

/// <summary>The Conversions of a Batch (architecture, "Queue"): in order, <paramref name="parallel"/> at once, one result per row.</summary>
public sealed class BatchRunner(IFileConverter converter, int parallel)
{
    /// <summary>The targets of the Batch: the Format rule (ticket 11) on the files that can be converted. Empty: they have no format in common.</summary>
    public static IReadOnlyList<string> Offer(IReadOnlyList<BatchItem> items)
    {
        var files = items.Where(i => i.Skip is null).Select(i => new FileFormats(i.Format!, i.Targets)).ToList();
        return files.Count == 0 ? [] : FormatRule.For(files, TargetFormats.FaceOrder).Formats;
    }

    /// <summary>
    /// Converts every row that can be. One failing file never stops the others, and cancelling ends each remaining one as cancelled instead of throwing.
    /// </summary>
    /// <param name="outputFolder">The chosen folder, under which the dropped folders are recreated; null writes beside each Source.</param>
    /// <param name="ask">"Ask every time": the question of a name clash. Each run has a rule of its own, so "Apply to all" never outlives it.</param>
    /// <param name="progress">Called from several threads at once.</param>
    /// <param name="previous">Retry: the outcomes of an earlier run of the same items and target. Only the failed and cancelled rows run again.</param>
    /// <exception cref="ArgumentException">The target is not one <see cref="Offer"/> gives, or <paramref name="previous"/> is of other items.</exception>
    public async Task<IReadOnlyList<BatchOutcome>> RunAsync(IReadOnlyList<BatchItem> items, string target, string? outputFolder,
        Func<ClashQuestion, CancellationToken, Task<ClashReply>>? ask, IProgress<BatchUpdate>? progress, CancellationToken cancellationToken,
        IReadOnlyList<BatchOutcome>? previous = null)
    {
        if (!Offer(items).Contains(target))
        {
            throw new ArgumentException("The Format is not offered for these files.", nameof(target));
        }

        if (previous is not null && previous.Count != items.Count)
        {
            throw new ArgumentException("The outcomes are not of these files.", nameof(previous));
        }

        var outcomes = new BatchOutcome[items.Count];
        var pending = new List<int>();
        void Set(int index, BatchOutcome outcome)
        {
            outcomes[index] = outcome;
            progress?.Report(new BatchUpdate(index, outcome));
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (previous?[i] is { Status: BatchStatus.Done or BatchStatus.Skipped } kept)
            {
                outcomes[i] = kept;
            }
            else if (item.Skip is { } reason)
            {
                Set(i, new BatchOutcome(BatchStatus.Skipped) { Skip = reason });
            }
            else if (item.Format == target && !item.Targets.Contains(target)) // the targets first: TXT to TXT is a Conversion
            {
                Set(i, new BatchOutcome(BatchStatus.Skipped) { Skip = SkipReason.AlreadyInFormat });
            }
            else
            {
                Set(i, new BatchOutcome(BatchStatus.Queued));
                pending.Add(i);
            }
        }

        // "Apply to all" means something while another file is not finished, the ones running included: two clashes at once on the last files both have it.
        var rule = ask is null ? null : new ClashRule(ask) { Remaining = pending.Count - 1 };
        var unfinished = pending.Count;
        var count = new Lock();

        // No token here: it would end the loop with rows that have no outcome. Each body looks at it.
        await Parallel.ForEachAsync(pending, new ParallelOptions { MaxDegreeOfParallelism = parallel }, async (i, _) =>
        {
            BatchOutcome outcome;
            if (cancellationToken.IsCancellationRequested)
            {
                outcome = new BatchOutcome(BatchStatus.Cancelled) { Error = ErrorCode.Cancelled };
            }
            else
            {
                Set(i, new BatchOutcome(BatchStatus.Converting));
                outcome = await ConvertAsync(items[i], target, outputFolder, rule, cancellationToken).ConfigureAwait(false);
            }

            if (rule is not null)
            {
                lock (count)
                {
                    rule.Remaining = --unfinished - 1;
                }
            }

            Set(i, outcome);
        }).ConfigureAwait(false);

        return outcomes;
    }

    private async Task<BatchOutcome> ConvertAsync(BatchItem item, string target, string? chosen, ClashRule? rule, CancellationToken cancellationToken)
    {
        ConversionResult result;
        try
        {
            result = OutputFolderOf(item, chosen) is { } folder
                ? await converter.ConvertAsync(item.Path, folder, target, null, cancellationToken, rule).ConfigureAwait(false)
                : new ConversionResult { Error = ErrorCode.Io };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The text of the exception may hold a path: it is never kept (S10).
            result = new ConversionResult { Error = e is IOException or UnauthorizedAccessException ? ErrorCode.Io : ErrorCode.Crash };
        }

        if (result.Succeeded)
        {
            return new BatchOutcome(BatchStatus.Done) { OutputPath = result.OutputPath, Notices = result.Notices };
        }

        if (result.Skipped)
        {
            return new BatchOutcome(BatchStatus.Skipped) { Skip = SkipReason.ClashDeclined, Notices = result.Notices };
        }

        return cancellationToken.IsCancellationRequested || result.Error == ErrorCode.Cancelled
            ? new BatchOutcome(BatchStatus.Cancelled) { Error = ErrorCode.Cancelled, Notices = result.Notices }
            : new BatchOutcome(BatchStatus.Failed) { Error = result.Error, Notices = result.Notices };
    }

    // Creates the part of the dropped tree this file needs, just before it is converted. Null when that cannot be done without creating the chosen folder
    // again or going through a link that is already there (the Broker's rule: a name inside the Output folder is never followed).
    private static string? OutputFolderOf(BatchItem item, string? chosen)
    {
        if (chosen is null)
        {
            return Path.GetDirectoryName(Path.GetFullPath(item.Path));
        }

        if (item.Subfolder.Length == 0)
        {
            return chosen; // a folder that is gone is the Broker's to report
        }

        if (!Directory.Exists(chosen))
        {
            return null;
        }

        var folder = chosen;
        foreach (var name in item.Subfolder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            folder = Path.Combine(folder, name);
            if (new DirectoryInfo(folder).LinkTarget is not null)
            {
                return null;
            }

            Directory.CreateDirectory(folder); // a file in the way throws: E_IO
        }

        return folder;
    }
}
