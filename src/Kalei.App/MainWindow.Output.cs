using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kalei.Core.Conversions;

namespace Kalei.App;

/// <summary>The Output folder row and the name clash question (ticket 15).</summary>
public sealed partial class MainWindow : IClashPrompt
{
    private bool _asking;

    /// <summary>Asked by the Core, off the UI thread, before any Worker runs. The dialog is modal: the window behind it takes no click, key or drop, and the Cancel ring is hidden while it is open.</summary>
    public Task<ClashReply> AskAsync(ClashQuestion question, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(() => AskOnUiAsync(question, cancellationToken));

    private async Task<ClashReply> AskOnUiAsync(ClashQuestion question, CancellationToken cancellationToken)
    {
        _asking = true;
        UpdateRing();
        try
        {
            return await new NameClashDialog(_text, question).AskAsync(this, cancellationToken);
        }
        finally
        {
            _asking = false;
            UpdateRing();
        }
    }

    private async void OnChooseFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = model.OutputPickerTitle, AllowMultiple = false });
        if (folders.Count > 0)
        {
            model.ChooseOutputFolder(folders[0].TryGetLocalPath()); // a folder with no local path is refused by the model, with a line on the card
        }
    }

    private void OnSourceFolderClick(object? sender, RoutedEventArgs e) => Model?.UseSourceFolder();
}
