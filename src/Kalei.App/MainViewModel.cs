using System.Collections.ObjectModel;
using Kalei.Core.Conversions;
using Kalei.Core.Ipc;

namespace Kalei.App;

/// <summary>The states of the main window for one file (app-flow.md, states 1, 2 and 4). Converting, Done and Error are ticket 10b.</summary>
public enum MainState
{
    /// <summary>No file: the Drop zone.</summary>
    Empty,

    /// <summary>The file card is shown, no target is chosen (none is offered, or the file cannot be converted).</summary>
    FileDropped,

    /// <summary>A target is chosen, so Convert is enabled.</summary>
    TargetChosen,
}

/// <summary>One line of the target list.</summary>
public sealed record TargetItem(string Format, string Label);

/// <summary>
/// What the main window shows and does for a single file. No window code: it is tested without one. The file is read only by the
/// <see cref="IFileInspector"/> (header in the Core, picture in a Worker); this class never decodes anything (S3).
/// </summary>
public sealed class MainViewModel(IFileInspector inspector, Task<StartupResult> ready, Localizer text) : ViewModelBase, IDisposable
{
    private readonly ObservableCollection<TargetItem> _targets = [];
    private CancellationTokenSource? _current;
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

    public MainState State { get => _state; private set { Set(ref _state, value); Raise(nameof(IsEmpty)); Raise(nameof(HasFile)); } }

    public bool IsEmpty => State == MainState.Empty;

    public bool HasFile => State != MainState.Empty;

    public bool HasTargets => _targets.Count > 0;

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
            State = _state == MainState.Empty ? MainState.Empty : value is null ? MainState.FileDropped : MainState.TargetChosen;
            Raise(nameof(CanConvert));
        }
    }

    public bool CanConvert => State == MainState.TargetChosen && _ready && SelectedTarget is not null;

    public string TargetLabel => text["target.label"];

    public string ConvertLabel => text["action.convert"];

    public string DropTitle => text["state.empty.title"];

    public string ChooseLabel => text["state.empty.choose"];

    public string DropA11y => text["state.empty.a11y"];

    public string RemoveLabel => text["card.remove"];

    public string SizeLabel => text["card.size"];

    public string PreviewA11y => text["card.preview.a11y"];

    public string PreviewNone => text["card.preview.none"];

    public string TargetListA11y => text["target.list.a11y"];

    public string SettingsLabel => text["settings.open"];

    public string PickerTitle => text["picker.title"];

    /// <summary>Reads a dropped or chosen file. A newer drop replaces an older one still being read.</summary>
    public async Task LoadAsync(string path)
    {
        Stop();
        var mine = _current = new CancellationTokenSource();
        var start = await ready.ConfigureAwait(true);
        if (mine.IsCancellationRequested)
        {
            return;
        }

        var info = await inspector.InspectAsync(path, mine.Token).ConfigureAwait(true);
        if (mine.IsCancellationRequested)
        {
            return;
        }

        _ready = start.Catalog is not null && start.SandboxReady;
        Show(info, start);
    }

    /// <summary>Back to the Drop zone.</summary>
    public void Remove()
    {
        Stop();
        _ready = false;
        _targets.Clear();
        Raise(nameof(HasTargets));
        FileName = FormatName = SizeText = "";
        Notices = [];
        Message = null;
        Preview = null;
        Category = "other";
        State = MainState.Empty;
        SelectedTarget = null;
    }

    public void Dispose() => Stop();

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
        FormatName = info.Format?.ToUpperInvariant() ?? "";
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
            Message = text["card.error.size"];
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
                _targets.Add(new TargetItem(format, format.ToUpperInvariant()));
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
                ? text.Format("notice.mismatch", info.Format.ToUpperInvariant(), claimed.ToUpperInvariant())
                : text.Format("notice.mismatch.unknown", info.Format.ToUpperInvariant()));
        }

        if (info.FirstFrameOnly)
        {
            notes.Add(text["notice.firstframe"]);
        }

        return notes;
    }
}
