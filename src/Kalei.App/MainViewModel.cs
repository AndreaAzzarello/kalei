using System.Collections.ObjectModel;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Kalei.Core.Platform;

namespace Kalei.App;

/// <summary>The states of the main window for one file (app-flow.md, states 1, 2, 4, 6, 7 and 8).</summary>
public enum MainState
{
    /// <summary>No file: the Drop zone.</summary>
    Empty,

    /// <summary>The file card is shown, no target is chosen (none is offered, or the file cannot be converted).</summary>
    FileDropped,

    /// <summary>A target is chosen, so Convert is enabled.</summary>
    TargetChosen,

    /// <summary>The Worker is converting: progress and Cancel.</summary>
    Converting,

    /// <summary>Cancel was asked: the Worker is stopping (the Core kills it after the grace). The user sees "cancelled", never an error.</summary>
    Cancelling,

    /// <summary>The Output exists: its name and real size, Show in folder, Convert another.</summary>
    Done,

    /// <summary>A coded, plain-language error: Retry or Dismiss.</summary>
    Error,
}

/// <summary>What the window edge shows (design brief, "Window edge"). It changes instantly, never animates.</summary>
public enum EdgeSignal
{
    None,
    Done,
    Error,
}

/// <summary>One line of the target list.</summary>
public sealed record TargetItem(string Format, string Label);

/// <summary>Puts a name clash to the user (ticket 15). Called off the UI thread by the Core: the implementation shows its dialog on the UI thread and ends it when the token is cancelled.</summary>
public interface IClashPrompt
{
    Task<ClashReply> AskAsync(ClashQuestion question, CancellationToken cancellationToken);
}

/// <summary>
/// What the main window shows and does for a single file. No window code: it is tested without one. The file is read only by the
/// <see cref="IFileInspector"/> (header in the Core, picture in a Worker); this class never decodes anything (S3). A Conversion runs
/// through <see cref="IFileConverter"/>; the file, the journal and the Worker are the Core's business, never this class's.
/// </summary>
/// <param name="limits">The same instance the converter was built with, so a limit shown is the limit enforced.</param>
/// <param name="clock">Only for the progress throttle; tests pass their own.</param>
public sealed partial class MainViewModel(IFileInspector inspector, Task<StartupResult> ready, Localizer text, IFileConverter? converter = null,
    IShellReveal? reveal = null, ConversionLimits? limits = null, TimeProvider? clock = null) : ViewModelBase, IDisposable
{
    /// <summary>A burst of drops waits this long without a newer drop before the last file is read (ticket 13).</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(150);

    private static readonly TimeSpan MinProgressGap = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan MaxProgressGap = TimeSpan.FromSeconds(1);

    private readonly ConversionLimits _limits = limits ?? new ConversionLimits();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private CancellationTokenSource? _run;
    private Task? _running; // the Conversion or the Batch in progress: what closing the window waits for
    private string? _path;
    private SourceStamp? _stamp;
    private long _length;
    private string? _outputPath;
    private ErrorCode? _error;
    private double _progress;
    private bool _hasProgress;
    private long _progressAt;
    private string? _dropMessage;
    private string _doneName = "";
    private string _doneSize = "";
    private readonly ObservableCollection<TargetItem> _targets = [];
    private CancellationTokenSource? _current;
    private int _inspections; // reads in flight, including older ones that were cancelled and are still unwinding
    private long? _lastLoad;
    private MainState _state;
    private string _category = "other";
    private string _fileName = "";
    private string _formatName = "";
    private string _sizeText = "";
    private string? _message;
    private PreviewImage? _preview;
    private TargetItem? _selected;
    private IReadOnlyList<string> _notices = [];
    private bool _ready;
    private string? _outputFolder;
    private string? _outputNote;

    /// <summary>"Ask every time" for a name that is taken. Off means the automatic <c>name (1).ext</c>. No Settings control yet (ticket 24): the test-only start argument <c>--ask-on-conflict</c> sets it.</summary>
    public bool AskOnClash { get; set; }

    /// <summary>Set by the window, which owns the dialog.</summary>
    public IClashPrompt? ClashPrompt { get; set; }

    /// <summary>The folder the user chose for the Outputs, or null for "next to the source file". Kept while Kalei runs (ticket 24 will store it).</summary>
    public string? OutputFolder => _outputFolder;

    public bool HasChosenFolder => _outputFolder is not null;

    /// <summary>The way back to the source folder: a button with its words on the card, an icon in a Batch.</summary>
    public bool CanResetOutput => HasChosenFolder && !IsBatch;

    public bool CanResetBatchOutput => HasChosenFolder && IsBatch;

    /// <summary>What the Output row says: the name of the chosen folder, or "Next to the source file".</summary>
    public string OutputFolderLabel => _outputFolder is { } folder ? FolderName(folder) : text["output.source"];

    /// <summary>For a screen reader and the tooltip: the whole path of the chosen folder.</summary>
    public string OutputFolderA11y => text.Format("output.a11y", _outputFolder ?? text["output.source"]);

    public string OutputLabel => text["output.label"];

    public string OutputChooseLabel => text["output.choose"];

    public string OutputResetLabel => text["output.reset"];

    public string OutputPickerTitle => text["picker.output.title"];

    /// <summary>A line on the card, read aloud: a skipped clash or a folder that cannot be used. Goes at the next Convert, change of folder or file.</summary>
    public string? OutputNote { get => _outputNote; private set => Set(ref _outputNote, value); }

    /// <summary>The folder from the picker, as a local path. A folder with no local path (or a relative one) is refused with a line on the card and nothing changes.</summary>
    public bool ChooseOutputFolder(string? localPath)
    {
        if (IsBusy)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(localPath) || !Path.IsPathFullyQualified(localPath))
        {
            OutputNote = text["output.unsupported"];
            return false;
        }

        SetOutputFolder(localPath);
        return true;
    }

    /// <summary>Back to "next to the source file".</summary>
    public void UseSourceFolder()
    {
        if (!IsBusy)
        {
            SetOutputFolder(null);
        }
    }

    private void SetOutputFolder(string? folder)
    {
        _outputFolder = folder;
        OutputNote = null;
        Raise(nameof(OutputFolder));
        Raise(nameof(HasChosenFolder));
        Raise(nameof(CanResetOutput));
        Raise(nameof(CanResetBatchOutput));
        Raise(nameof(OutputFolderLabel));
        Raise(nameof(OutputFolderA11y));
    }

    private static string FolderName(string folder)
    {
        var name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return name.Length > 0 ? name : folder; // a drive root has no name: show it whole
    }

    public MainState State
    {
        get => _state;
        private set
        {
            Set(ref _state, value);
            foreach (var name in StateDependent)
            {
                Raise(name);
            }
        }
    }

    private static readonly string[] StateDependent =
    [
        nameof(IsEmpty), nameof(HasFile), nameof(IsIdle), nameof(IsConverting), nameof(IsCancelling), nameof(IsDone), nameof(IsError),
        nameof(IsBusy), nameof(TargetsVisible), nameof(CanConvert), nameof(CanCancel), nameof(Edge), nameof(StatusText),
        nameof(PoliteAnnouncement), nameof(AssertiveAnnouncement), nameof(IsBatch), nameof(IsCard), nameof(IsFinished), nameof(HasFailures),
        nameof(HasSuccess), nameof(Summary), nameof(CanRetry), nameof(RetryBatchLabel), nameof(CanShowOutputs),
        nameof(ConvertLabel), nameof(CancelLabel), nameof(CanResetOutput), nameof(CanResetBatchOutput),
    ];

    public bool IsEmpty => State == MainState.Empty;

    public bool HasFile => State != MainState.Empty;

    public bool HasTargets => _targets.Count > 0;

    /// <summary>The card with its target list and Convert (states 2 and 4); not while a Conversion runs or shows its result.</summary>
    public bool IsIdle => State is MainState.FileDropped or MainState.TargetChosen;

    public bool IsConverting => State is MainState.Converting or MainState.Cancelling;

    public bool IsCancelling => State == MainState.Cancelling;

    public bool IsDone => State == MainState.Done;

    public bool IsError => State == MainState.Error;

    /// <summary>The file cannot be removed or replaced while a Conversion runs.</summary>
    public bool IsBusy => IsConverting;

    public bool TargetsVisible => IsIdle && HasTargets;

    public bool CanCancel => State == MainState.Converting;

    public EdgeSignal Edge => IsBatch ? BatchEdge : State switch { MainState.Done => EdgeSignal.Done, MainState.Error => EdgeSignal.Error, _ => EdgeSignal.None };

    /// <summary>A plain sentence in the Drop zone: why the file was sent back (it changed or moved).</summary>
    public string? DropMessage { get => _dropMessage; private set => Set(ref _dropMessage, value); }

    /// <summary>Between 0 and 1; only meaningful while <see cref="IsIndeterminate"/> is false.</summary>
    public double ProgressValue { get => _progress; private set => Set(ref _progress, value); }

    /// <summary>No fraction has arrived: the bar says "working" without a number. Images report none today.</summary>
    public bool IsIndeterminate => !_hasProgress;

    public string StatusText => State switch
    {
        MainState.Converting when IsBatch => text.Format("batch.progress", _runFinished, _runTotal),
        MainState.Converting => text["status.converting"],
        MainState.Cancelling => text["status.cancelling"],
        MainState.Done => text["status.done"],
        MainState.Error => text["status.error"],
        _ => "",
    };

    /// <summary>Said by a screen reader (polite): the progress states and Done with the name and size. Empty otherwise.</summary>
    public string PoliteAnnouncement => State switch
    {
        MainState.Converting when IsBatch => text["status.converting"], // not the count: it would be read at every file
        MainState.Converting or MainState.Cancelling => StatusText,
        _ when HasFailures => "",
        _ when IsFinished => Summary,
        MainState.FileDropped or MainState.TargetChosen when IsBatch => Message ?? BatchCount,
        MainState.Done => $"{StatusText}. {DoneName}. {DoneSize}",
        _ => "",
    };

    /// <summary>Said at once (assertive): the error and its code.</summary>
    public string AssertiveAnnouncement => State == MainState.Error ? $"{StatusText}. {ErrorMessage} {ErrorCodeText}" : HasFailures ? Summary : "";

    public string DoneName { get => _doneName; private set { Set(ref _doneName, value); Raise(nameof(PoliteAnnouncement)); } }

    public string DoneSize { get => _doneSize; private set { Set(ref _doneSize, value); Raise(nameof(PoliteAnnouncement)); } }

    /// <summary>The plain-language message of the error, from its code alone (never from the Worker, never a path).</summary>
    public string ErrorMessage => _error is { } code ? ErrorText(code, SelectedTarget?.Label ?? "", _length) : "";

    /// <summary>The short code of the catalogue, for example <c>E_CORRUPT</c>, with its label.</summary>
    public string ErrorCodeText => _error is { } code ? text.Format("error.code", WireName(code)) : "";

    /// <summary>The Category id of the file: it picks the accent. <c>other</c> while there is no file or the file is unknown.</summary>
    public string Category { get => _category; private set { Set(ref _category, value); Raise(nameof(CategoryName)); } }

    public string CategoryName => text[$"category.{Category}"];

    public string FileName { get => _fileName; private set => Set(ref _fileName, value); }

    public string FormatName { get => _formatName; private set => Set(ref _formatName, value); }

    public string SizeText { get => _sizeText; private set => Set(ref _sizeText, value); }

    public IReadOnlyList<string> Notices { get => _notices; private set => Set(ref _notices, value); }

    /// <summary>A plain sentence in place of the target list, or null.</summary>
    public string? Message { get => _message; private set => Set(ref _message, value); }

    public PreviewImage? Preview { get => _preview; private set { Set(ref _preview, value); Raise(nameof(HasPreview)); } }

    public bool HasPreview => Preview is not null;

    public ReadOnlyObservableCollection<TargetItem> Targets => field ??= new(_targets);

    public TargetItem? SelectedTarget
    {
        get => _selected;
        set
        {
            Set(ref _selected, value);
            if (IsIdle)
            {
                State = value is null ? MainState.FileDropped : MainState.TargetChosen;
            }

            Raise(nameof(CanConvert));
        }
    }

    public bool CanConvert => State == MainState.TargetChosen && _ready && SelectedTarget is not null;

    public string TargetLabel => text["target.label"];

    public string ConvertLabel => text[IsBatch ? "batch.convert" : "action.convert"];

    public string DropTitle => text["state.empty.title"];

    public string ChooseLabel => text["state.empty.choose"];

    public string DropA11y => text["state.empty.a11y"];

    public string RemoveLabel => text["card.remove"];

    public string SizeLabel => text["card.size"];

    public string PreviewA11y => text["card.preview.a11y"];

    public string PreviewNone => text["card.preview.none"];

    public string TargetListA11y => text["target.list.a11y"];

    public string SettingsLabel => text["settings.open"];

    public string CancelLabel => text[IsBatch ? "batch.cancel" : "action.cancel"];

    public string ShowInFolderLabel => text["action.showinfolder"];

    public string ConvertAnotherLabel => text["action.convertanother"];

    public string RetryLabel => text["action.retry"];

    public string DismissLabel => text["action.dismiss"];

    public string ProgressA11y => text["progress.a11y"];

    public string SavedAsLabel => text["done.saved"];

    public string PickerTitle => text["picker.title"];

    /// <summary>
    /// Reads a dropped or chosen file. A newer drop replaces an older one still being read: the older one is cancelled at once, which closes its Workers.
    /// The first drop is read with no delay. A drop that comes while another is being read, or within <see cref="Debounce"/> of the last one (a burst),
    /// waits until that long has passed with no newer drop, so only the last file is read. <paramref name="chosen"/> (a release on a Slice) is an explicit
    /// choice and never waits.
    /// </summary>
    public async Task LoadAsync(string path, bool chosen = false)
    {
        if (IsBusy)
        {
            return;
        }

        var now = _clock.GetTimestamp();
        var burst = _inspections > 0 || (_lastLoad is { } last && _clock.GetElapsedTime(last, now) < Debounce);
        _lastLoad = now;
        Stop();
        var mine = _current = new CancellationTokenSource();
        if (burst && !chosen)
        {
            try
            {
                await Task.Delay(Debounce, _clock, mine.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return; // a newer drop, or Remove
            }
        }

        var start = await ready.ConfigureAwait(true);
        if (mine.IsCancellationRequested || IsBusy) // a Conversion may have started on the old card while this drop waited
        {
            return;
        }

        _inspections++;
        try
        {
            // The inspector reads the header of the file before its first await: off the UI thread, so a slow disk or share never freezes the window.
            // The stamp is taken while the inspection runs, not after it: a file that changes meanwhile is then noticed before the Conversion.
            var token = mine.Token; // read now: a newer drop disposes the source, and the lambda below runs later on a pool thread
            var inspecting = Task.Run(() => inspector.InspectAsync(path, token), CancellationToken.None);
            var stamp = await Task.Run(() => inspector.Stamp(path), CancellationToken.None).ConfigureAwait(true);
            var info = await inspecting.ConfigureAwait(true);
            if (mine.IsCancellationRequested || IsBusy)
            {
                return;
            }

            _ready = start.Catalog is not null && start.SandboxReady;
            _path = path;
            _stamp = stamp;
            _length = info.Length;
            DropMessage = null;
            LeaveBatch();
            Show(info, start);
        }
        finally
        {
            _inspections--;
        }
    }

    /// <summary>A drag was refused (ticket 12b): says why in plain words. The state and the card stay as they are. <c>null</c> takes the sentence away.</summary>
    public void Refuse(string? key) => DropMessage = key is null ? null : text[key];

    /// <summary>Back to the Drop zone.</summary>
    public void Remove()
    {
        if (!IsBusy)
        {
            Reset();
            DropMessage = null;
        }
    }

    /// <summary>Done: the window returns to the Drop zone for the next file.</summary>
    public void ConvertAnother() => Remove();

    /// <summary>Error: back to the card, the chosen format still selected.</summary>
    public void Dismiss()
    {
        if (State == MainState.Error)
        {
            ClearResult();
            State = SelectedTarget is null ? MainState.FileDropped : MainState.TargetChosen;
        }
    }

    /// <summary>Starts the Conversion of the file with the chosen format (also Retry). Returns when it has ended.</summary>
    public async Task ConvertAsync()
    {
        if (IsBatch)
        {
            await ConvertBatchAsync(previous: null).ConfigureAwait(true);
            return;
        }

        if (converter is null || _path is not { } path || SelectedTarget is not { } target || !_ready
            || State is not (MainState.TargetChosen or MainState.Error))
        {
            return;
        }

        ClearResult();
        ProgressValue = 0;
        _hasProgress = false;
        Raise(nameof(IsIndeterminate));
        var run = _run = new CancellationTokenSource();
        State = MainState.Converting; // at once: the re-check below reads the file, and a second click must find the button gone

        // UX only: the Broker opens and checks the file again whatever this says. Read off the UI thread.
        if (await Task.Run(() => inspector.Stamp(path), CancellationToken.None).ConfigureAwait(true) != _stamp)
        {
            _run = null;
            run.Dispose();
            Reset();
            DropMessage = text["card.changed"];
            return;
        }

        if (run.IsCancellationRequested)
        {
            _run = null;
            run.Dispose();
            State = TargetChosenOrDropped();
            return;
        }

        ConversionResult result;
        var changedWhileAsking = false;
        try
        {
            // One rule per Convert: "Apply to all" will cover a Batch (ticket 14a) and never outlives it.
            // The answer can take minutes. The check before Convert (stamp) is no longer true after it: if the file changed or went, Keep both becomes Skip
            // and the window does what it does for a file that changed (back to the Drop zone), not a Conversion of something the card no longer shows.
            var rule = AskOnClash && ClashPrompt is { } prompt
                ? new ClashRule(async (question, token) =>
                {
                    var reply = await prompt.AskAsync(question, token).ConfigureAwait(false);
                    if (reply.Answer == ClashAnswer.KeepBoth && inspector.Stamp(path) != _stamp)
                    {
                        changedWhileAsking = true;
                        return new ClashReply(ClashAnswer.Skip, ApplyToAll: false);
                    }

                    return reply;
                })
                : null;
            var converting = converter.ConvertAsync(path, _outputFolder ?? Path.GetDirectoryName(path) ?? "", target.Format, new UiProgress(this), run.Token, rule);
            _running = converting;
            result = await converting.ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Whatever the Core threw, the window must not stay in Converting for ever. The text of the exception may hold a path: it is never shown (S10).
            result = new ConversionResult { Error = run.IsCancellationRequested ? ErrorCode.Cancelled : e is IOException or UnauthorizedAccessException ? ErrorCode.Io : ErrorCode.Crash };
        }

        var cancelled = run.IsCancellationRequested;
        _run = null;
        run.Dispose();
        if (result.Succeeded)
        {
            await ShowDoneAsync(result.OutputPath!).ConfigureAwait(true);
        }
        else if (result.Skipped && changedWhileAsking)
        {
            Reset();
            DropMessage = text["card.changed"];
        }
        else if (result.Skipped)
        {
            OutputNote = text.Format("card.skipped", FileBroker.FirstName(path, target.Format)); // not an error: back to the card, the format still chosen
            State = TargetChosenOrDropped();
        }
        else if (cancelled || result.Error == ErrorCode.Cancelled)
        {
            State = TargetChosenOrDropped(); // killed or stopped, the user asked for it: no error, nothing left behind (the Core removed it)
        }
        else
        {
            _error = result.Error;
            Raise(nameof(ErrorMessage));
            Raise(nameof(ErrorCodeText));
            State = MainState.Error;
        }
    }

    /// <summary>Asks the Worker to stop. The Core ends it after its grace and removes the partial Output.</summary>
    public void Cancel()
    {
        if (State == MainState.Converting && _run is { } run)
        {
            State = MainState.Cancelling;
            run.Cancel();
        }
    }

    /// <summary>Show in folder: only a path a Conversion returned goes to the shell. In a Batch, the one of the chosen row, or else the first.</summary>
    public void ShowInFolder(BatchRow? chosen = null)
    {
        var path = IsBatch
            ? IsFinished ? chosen?.OutputPath ?? Rows.FirstOrDefault(r => r.OutputPath is not null)?.OutputPath : null
            : State == MainState.Done ? _outputPath : null;
        if (path is not null)
        {
            reveal?.Reveal(path);
        }
    }

    /// <summary>
    /// The window is closing: stops the search for files and the Conversions, and waits until the Core has ended its Workers and removed what was
    /// half written. The limit only keeps a Core that never answers from holding a hidden process; the journal then cleans up at the next start.
    /// </summary>
    public async Task StopAsync()
    {
        Stop();
        _run?.Cancel();
        if (_running is { IsCompleted: false } running)
        {
            await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(10))).ConfigureAwait(true);
        }
    }

    public bool IsWorking => _running is { IsCompleted: false };

    private MainState TargetChosenOrDropped() => SelectedTarget is null ? MainState.FileDropped : MainState.TargetChosen;

    private async Task ShowDoneAsync(string outputPath)
    {
        _outputPath = outputPath;
        DoneName = Path.GetFileName(outputPath);
        // The real size of the file the Core made (a stat, off the UI thread). A file that cannot be read shows no size, not an error.
        var size = await Task.Run(() => { try { return new FileInfo(outputPath).Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return -1L; } }).ConfigureAwait(true);
        DoneSize = size >= 0 ? text.Size(size) : "";
        _hasProgress = true;
        ProgressValue = 1;
        Raise(nameof(IsIndeterminate));
        State = MainState.Done;
    }

    private void ClearResult()
    {
        _error = null;
        _outputPath = null;
        OutputNote = null;
        DoneName = DoneSize = "";
        Raise(nameof(ErrorMessage));
        Raise(nameof(ErrorCodeText));
    }

    /// <summary>The Worker's values are untrusted: clamped, never backwards, never more than ten a second, at least one a second while they move.</summary>
    private void OnProgress(ProgressMessage frame)
    {
        if (State != MainState.Converting)
        {
            return;
        }

        var value = frame.Fraction ?? (frame.Bytes is { } bytes && _length > 0 ? (double)bytes / _length : (double?)null);
        if (value is not { } raw || !double.IsFinite(raw))
        {
            return;
        }

        var fraction = Math.Clamp(raw, 0, 1);
        var now = _clock.GetTimestamp();
        var since = _clock.GetElapsedTime(_progressAt, now);
        if (_hasProgress && (fraction <= _progress || since < MinProgressGap || ((int)(fraction * 100) == (int)(_progress * 100) && since < MaxProgressGap)))
        {
            return;
        }

        _progressAt = now;
        _hasProgress = true;
        ProgressValue = fraction;
        Raise(nameof(IsIndeterminate));
    }

    /// <summary>Reports on the thread that made it (the window's), or at once when there is none (tests).</summary>
    private sealed class UiProgress(MainViewModel owner) : IProgress<ProgressMessage>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;

        public void Report(ProgressMessage value)
        {
            if (_context is null)
            {
                owner.OnProgress(value);
            }
            else
            {
                _context.Post(static state => ((Action)state!)(), () => owner.OnProgress(value));
            }
        }
    }

    private string ErrorText(ErrorCode code, string target, long length)
    {
        var shown = Math.Min(_limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes);
        var limit = code switch
        {
            ErrorCode.Size => text.Size(shown),
            ErrorCode.Pixels => (Math.Min(_limits.MaxPixels, ConversionLimits.HardMaxPixels) / 1_000_000).ToString(text.Culture),
            ErrorCode.Mem => text.Size(Math.Min(_limits.WorkerMemoryBytes, ConversionLimits.HardMaxWorkerMemoryBytes)),
            ErrorCode.Time => Math.Ceiling(_limits.TimeoutFor(length).TotalMinutes).ToString(text.Culture),
            _ => "",
        };
        return text.Format("error." + WireName(code), limit, target);
    }

    /// <summary>The name of a code in the catalogue. Written out: reading the attribute names would not survive trimming.</summary>
    public static string WireName(ErrorCode code) => code switch
    {
        ErrorCode.Format => "E_FORMAT",
        ErrorCode.Corrupt => "E_CORRUPT",
        ErrorCode.Size => "E_SIZE",
        ErrorCode.Pixels => "E_PIXELS",
        ErrorCode.Count => "E_COUNT",
        ErrorCode.Depth => "E_DEPTH",
        ErrorCode.Mem => "E_MEM",
        ErrorCode.Time => "E_TIME",
        ErrorCode.Bomb => "E_BOMB",
        ErrorCode.Complex => "E_COMPLEX",
        ErrorCode.UnsupportedOption => "E_UNSUPPORTED_OPTION",
        ErrorCode.NoCodec => "E_NO_CODEC",
        ErrorCode.Sandbox => "E_SANDBOX",
        ErrorCode.Protocol => "E_PROTOCOL",
        ErrorCode.Crash => "E_CRASH",
        ErrorCode.Cancelled => "E_CANCELLED",
        _ => "E_IO",
    };

    private void Reset(bool keepCategory = false)
    {
        Stop();
        LeaveBatch();
        _path = null;
        _stamp = null;
        _length = 0;
        ClearResult();
        _ready = false;
        _targets.Clear();
        Raise(nameof(HasTargets));
        FileName = FormatName = SizeText = "";
        Notices = [];
        Message = null;
        Preview = null;
        if (!keepCategory)
        {
            Category = "other";
        }

        State = MainState.Empty;
        SelectedTarget = null;
    }

    public void Dispose()
    {
        Stop();
        _run?.Cancel();
    }

    private void Stop()
    {
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
    }

    private void Show(InspectedFile info, StartupResult start)
    {
        _targets.Clear();
        FileName = info.Name;
        FormatName = info.Format is { } sourceFormat ? Localizer.FormatName(sourceFormat) : "";
        SizeText = text.Size(info.Length);
        Preview = info.Preview;
        Category = info.Category;
        Notices = Notes(info);
        State = MainState.FileDropped;

        string? target = null;
        if (info.Error == ErrorCode.Io)
        {
            Message = text["card.error.io"];
        }
        else if (info.Error == ErrorCode.Size)
        {
            Message = text.Format("card.error.size", text.Size(Math.Min(_limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes)));
        }
        else if (info.Format is null)
        {
            Message = text["card.unsupported"];
        }
        else if (start.Catalog is null)
        {
            Message = text["startup.modules"];
        }
        else if (!start.SandboxReady)
        {
            Message = text["startup.sandbox"];
        }
        else
        {
            Message = null;
            foreach (var format in TargetFormats.For(start.Catalog, info.Format))
            {
                _targets.Add(new TargetItem(format, Localizer.FormatName(format)));
            }

            target = TargetFormats.Preselected(start.Catalog, info.Format);
        }

        Raise(nameof(HasTargets));
        SelectedTarget = _targets.FirstOrDefault(t => t.Format == target);
    }

    private List<string> Notes(InspectedFile info)
    {
        List<string> notes = [];
        if (info.ExtensionMismatch && info.Format is not null)
        {
            notes.Add(info.ExtensionFormat is { } claimed
                ? text.Format("notice.mismatch", Localizer.FormatName(info.Format), Localizer.FormatName(claimed))
                : text.Format("notice.mismatch.unknown", Localizer.FormatName(info.Format)));
        }

        if (info.FirstFrameOnly)
        {
            notes.Add(text["notice.firstframe"]);
        }

        return notes;
    }
}
