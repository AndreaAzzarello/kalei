using Kalei.Core.Conversions;

namespace Kalei.App;

/// <summary>One line of the Batch list. It holds what the window shows; the ViewModel writes the words. The name never reaches a log (S10).</summary>
public sealed class BatchRow(BatchItem item) : ViewModelBase
{
    private BatchStatus _status;
    private string _text = "";
    private string _accessibleName = "";

    public BatchItem Item { get; } = item;

    /// <summary>The file name, with the dropped folder and its subfolders in front.</summary>
    public string Name { get; } = Path.Combine(item.Subfolder, Path.GetFileName(item.Path));

    public BatchStatus Status { get => _status; private set { Set(ref _status, value); Raise(nameof(IsFailed)); } }

    public bool IsFailed => Status == BatchStatus.Failed;

    /// <summary>The status in words, and why when skipped or failed.</summary>
    public string Text { get => _text; private set => Set(ref _text, value); }

    /// <summary>Name, status and reason in one: what a screen reader says for the row.</summary>
    public string AccessibleName { get => _accessibleName; private set => Set(ref _accessibleName, value); }

    public string? OutputPath { get; private set; }

    /// <summary>True from "queued" to the end of this row, in the run in progress.</summary>
    internal bool InRun { get; set; }

    /// <param name="shown">The reason as the row writes it; empty without one.</param>
    /// <param name="spoken">The same reason as a sentence, for a screen reader and the tooltip.</param>
    internal void Show(BatchStatus status, string word, string shown, string spoken, string? outputPath)
    {
        OutputPath = outputPath;
        Status = status;
        Text = shown.Length == 0 ? word : $"{word} · {shown}";
        AccessibleName = spoken.Length == 0 ? $"{Name}, {word}" : $"{Name}, {word}, {spoken}";
    }
}
