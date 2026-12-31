using System.Collections.Concurrent;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;

namespace Kalei.App;

/// <summary>What the search for the files of a Batch found.</summary>
internal sealed record BatchFound(BatchScan Scan, BatchRow[] Rows, IReadOnlyList<string> Offer, string Category);

/// <summary>
/// The Batch (ticket 14b, app-flow state 9): several files or folders, one row each, one target. It uses the states of the single file
/// (<see cref="MainState.TargetChosen"/> also after a run, so that the target can be changed and run again) with <see cref="IsBatch"/> on.
/// The files are found by <see cref="BatchScanner"/> and converted by <see cref="BatchRunner"/>.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>How often the progress of a run is brought to the window: a Batch reports far more often than it is worth drawing.</summary>
    public static readonly TimeSpan DrainEvery = TimeSpan.FromMilliseconds(100);

    private bool _isBatch;
    private IReadOnlyList<BatchItem> _items = [];
    private IReadOnlyList<BatchRow> _rows = [];
    private IReadOnlyList<BatchOutcome>? _outcomes; // of the last run that ended; null before it and while one runs
    private string? _ranTarget;
    private int _runTotal, _runFinished, _done, _failed, _cancelled, _skipped;

    public bool IsBatch => _isBatch;

    /// <summary>The card of a single file.</summary>
    public bool IsCard => HasFile && !IsBatch;

    /// <summary>Assigned whole, never added to one by one: 10,000 rows are one change for the list.</summary>
    public IReadOnlyList<BatchRow> Rows
    {
        get => _rows;
        private set
        {
            Set(ref _rows, value);
            Raise(nameof(BatchCount));
        }
    }

    public string BatchCount => Rows.Count == 0 ? "" : text.Format("batch.count", Rows.Count);

    public string BatchListA11y => text["batch.list.a11y"];

    public string BatchClearLabel => text["batch.clear"];

    public string ChooseFolderLabel => text["state.empty.folder"];

    public string BatchPickerTitle => text["picker.folder.title"];

    /// <summary>A run has ended and nothing changed since.</summary>
    public bool IsFinished => IsBatch && IsIdle && _outcomes is not null;

    public bool HasFailures => IsFinished && _failed > 0;

    public bool HasSuccess => IsFinished && _failed == 0 && _cancelled == 0 && _done > 0;

    /// <summary>Converted or "No file converted", then what else happened. Never a file name.</summary>
    public string Summary
    {
        get
        {
            if (!IsFinished)
            {
                return "";
            }

            List<string> parts = [_done > 0 ? text.Format("batch.done", _done) : text["batch.none"]];
            if (_failed > 0)
            {
                parts.Add(text.Format("batch.failed", _failed));
            }

            if (_cancelled > 0)
            {
                parts.Add(text.Format("batch.cancelled", _cancelled));
            }

            if (_skipped > 0)
            {
                parts.Add(text.Format("batch.skipped", _skipped));
            }

            return string.Join(". ", parts);
        }
    }

    /// <summary>Retry is the same run for the failed and cancelled rows: only while the target is the one that ran.</summary>
    public bool CanRetry => IsFinished && _ranTarget == SelectedTarget?.Format && _failed + _cancelled > 0;

    public string RetryBatchLabel => text.Format("batch.retry", _failed + _cancelled);

    public bool CanShowOutputs => IsFinished && _done > 0;

    private EdgeSignal BatchEdge => !IsFinished ? EdgeSignal.None
        : _failed > 0 ? EdgeSignal.Error
        : _cancelled > 0 ? EdgeSignal.None
        : EdgeSignal.Done;

    internal int MaxBatchFiles => Math.Min(_limits.MaxBatchFiles, ConversionLimits.HardMaxBatchFiles);

    /// <summary>The files, their rows and what they can all become: headers only, off the UI thread. Null while Kalei cannot convert.</summary>
    internal async Task<BatchFound?> FindBatchAsync(IReadOnlyList<string> paths, CancellationToken token)
    {
        var start = await ready.WaitAsync(token).ConfigureAwait(true);
        if (start.Catalog is not { } catalog || !start.SandboxReady)
        {
            return null;
        }

        return await Task.Run(
            () =>
            {
                var scan = BatchScanner.Scan(paths, catalog, _limits, token);
                var rows = scan.Items.Select(i => new BatchRow(i)).ToArray();
                foreach (var row in rows)
                {
                    Describe(row, new BatchOutcome(row.Item.Skip is null ? BatchStatus.Queued : BatchStatus.Skipped) { Skip = row.Item.Skip }, "");
                }

                var categories = scan.Items.Where(i => i.Skip is null).Select(i => i.Category).Distinct().ToList();
                return new BatchFound(scan, rows, BatchRunner.Offer(scan.Items), categories.Count == 1 ? categories[0] : "other");
            },
            token).ConfigureAwait(true);
    }

    /// <summary>Several files or folders, dropped or chosen. A newer drop or Remove ends the search for the files.</summary>
    public Task LoadBatchAsync(IReadOnlyList<string> paths) => LoadBatchAsync(paths, null, null);

    /// <param name="search">The search a drag already started (its result, null if it did not look): it is not made twice.</param>
    /// <param name="cancel">The source of that search: it is this method's from here on.</param>
    internal async Task LoadBatchAsync(IReadOnlyList<string> paths, Task<BatchFound?>? search, CancellationTokenSource? cancel)
    {
        if (IsBusy)
        {
            cancel?.Cancel();
            cancel?.Dispose();
            return;
        }

        // A search already done brings its Category at once: going through "other" would flash the accent of the drag.
        Reset(keepCategory: search is { IsCompletedSuccessfully: true, Result: not null });
        DropMessage = null;
        var mine = _current = cancel ?? new CancellationTokenSource();
        var token = mine.Token;
        var start = await ready.ConfigureAwait(true);
        if (token.IsCancellationRequested || IsBusy)
        {
            return;
        }

        if (start.Catalog is not { } catalog || !start.SandboxReady)
        {
            DropMessage = text[start.Catalog is null ? "startup.modules" : "startup.sandbox"];
            return;
        }

        _isBatch = true;
        Message = text["drop.analysing"];
        State = MainState.FileDropped;

        BatchFound found;
        try
        {
            var looked = search is null ? null : await search.ConfigureAwait(true);
            found = looked ?? (await FindBatchAsync(paths, token).ConfigureAwait(true))!; // ready and able to convert: checked above
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!token.IsCancellationRequested)
            {
                Reset();
                DropMessage = text["card.error.io"]; // the text of the exception may hold a path (S10)
            }

            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        var (scan, rows, offer, category) = found;
        if (scan.Error is not null || scan.Items.Count == 0)
        {
            Reset();
            DropMessage = scan.Error is null ? text["batch.empty"] : text.Format("batch.toomany", MaxBatchFiles);
            return;
        }

        _ready = true;
        _items = scan.Items;
        Rows = rows;
        Category = category;
        Message = offer.Count > 0 ? null
            : text[scan.Items.Any(i => i.Skip is null) ? "batch.nocommon" : "batch.nothing"];
        foreach (var format in offer)
        {
            _targets.Add(new TargetItem(format, Localizer.FormatName(format)));
        }

        Raise(nameof(HasTargets));
        SelectedTarget = _targets.FirstOrDefault();
    }

    /// <summary>The failed and cancelled rows again, with the same target.</summary>
    public Task RetryBatchAsync() => CanRetry ? ConvertBatchAsync(_outcomes) : Task.CompletedTask;

    private async Task ConvertBatchAsync(IReadOnlyList<BatchOutcome>? previous)
    {
        if (converter is null || SelectedTarget is not { } target || !_ready || State != MainState.TargetChosen)
        {
            return;
        }

        var (items, rows, folder) = (_items, _rows, _outputFolder);
        var queue = new QueuedProgress();
        var run = _run = new CancellationTokenSource();
        var token = run.Token;
        _outcomes = null;
        _runTotal = _runFinished = 0;
        OutputNote = null;
        ProgressValue = 0;
        _hasProgress = true;
        Raise(nameof(IsIndeterminate));
        State = MainState.Converting;

        var ask = AskOnClash && ClashPrompt is { } prompt ? prompt.AskAsync : (Func<ClashQuestion, CancellationToken, Task<ClashReply>>?)null;
        var runner = new BatchRunner(converter, _limits.ParallelWorkers(Environment.ProcessorCount));
        // In Task.Run: the runner reports every row before its first await, and Cancel all reports them all again.
        var running = Task.Run(() => runner.RunAsync(items, target.Format, folder, ask, queue, token, previous), CancellationToken.None);
        _running = running;
        while (!running.IsCompleted)
        {
            await Task.WhenAny(running, Task.Delay(DrainEvery, _clock)).ConfigureAwait(true);
            Drain(queue.Updates, rows, target.Label);
        }

        IReadOnlyList<BatchOutcome> outcomes;
        try
        {
            outcomes = await running.ConfigureAwait(true);
            Drain(queue.Updates, rows, target.Label);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Whatever the Core threw, the window must not stay in Converting: what did not finish has failed.
            Drain(queue.Updates, rows, target.Label);
            outcomes = [.. rows.Select(r => r.Status is BatchStatus.Queued or BatchStatus.Converting
                ? new BatchOutcome(BatchStatus.Failed) { Error = ErrorCode.Crash }
                : new BatchOutcome(r.Status) { OutputPath = r.OutputPath })];
            for (var i = 0; i < rows.Count; i++)
            {
                if (outcomes[i].Error is not null)
                {
                    Describe(rows[i], outcomes[i], target.Label);
                }
            }
        }

        // E_TIME names the minutes, which depend on the size of the file: read it, off the UI thread.
        for (var i = 0; i < rows.Count; i++)
        {
            if (outcomes[i].Error == ErrorCode.Time)
            {
                var path = rows[i].Item.Path;
                var length = await Task.Run(() => { try { return new FileInfo(path).Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0L; } }).ConfigureAwait(true);
                Describe(rows[i], outcomes[i], target.Label, length);
            }
        }

        _run = null;
        run.Dispose();
        _outcomes = outcomes;
        _ranTarget = target.Format;
        _done = outcomes.Count(o => o.Status == BatchStatus.Done);
        _failed = outcomes.Count(o => o.Status == BatchStatus.Failed);
        _cancelled = outcomes.Count(o => o.Status == BatchStatus.Cancelled);
        _skipped = outcomes.Count(o => o.Status == BatchStatus.Skipped);
        State = MainState.TargetChosen;
    }

    // Only the rows that changed are touched: the list is never gone through here.
    private void Drain(ConcurrentQueue<BatchUpdate> updates, IReadOnlyList<BatchRow> rows, string target)
    {
        var changed = false;
        while (updates.TryDequeue(out var update))
        {
            var row = rows[update.Index];
            Describe(row, update.Outcome, target);
            if (update.Outcome.Status == BatchStatus.Queued)
            {
                row.InRun = true;
                _runTotal++;
            }
            else if (row.InRun && update.Outcome.Status != BatchStatus.Converting)
            {
                row.InRun = false;
                _runFinished++;
            }

            changed = true;
        }

        if (changed)
        {
            ProgressValue = _runTotal == 0 ? 0 : (double)_runFinished / _runTotal;
            Raise(nameof(StatusText));
        }
    }

    private void Describe(BatchRow row, BatchOutcome outcome, string target, long length = 0)
    {
        var (shown, spoken) = ("", "");
        if (outcome.Status == BatchStatus.Skipped && outcome.Skip is { } reason)
        {
            shown = spoken = text["skip." + reason.ToString().ToLowerInvariant()];
        }
        else if (outcome.Status == BatchStatus.Failed && outcome.Error is { } code)
        {
            var message = ErrorText(code, target, length);
            shown = $"{WireName(code)} · {message}"; // the code first: the end of a row is what gets cut
            spoken = $"{message} {text.Format("error.code", WireName(code))}";
        }

        row.Show(outcome.Status, text["batch.status." + outcome.Status.ToString().ToLowerInvariant()], shown, spoken, outcome.OutputPath);
    }

    private void LeaveBatch()
    {
        if (!_isBatch)
        {
            return;
        }

        _isBatch = false;
        _items = [];
        _outcomes = null;
        _ranTarget = null;
        Rows = [];
        _targets.Clear(); // the offer of the Batch, never the list of a file that follows
        Raise(nameof(HasTargets));
        Raise(nameof(IsBatch));
        Raise(nameof(IsCard));
    }

    // Reports come from several threads at once: they only queue up, and the window takes them when it is ready.
    private sealed class QueuedProgress : IProgress<BatchUpdate>
    {
        public ConcurrentQueue<BatchUpdate> Updates { get; } = new();

        public void Report(BatchUpdate value) => Updates.Enqueue(value);
    }
}
