using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Kalei.Core.Conversions;

namespace Kalei.App;

/// <summary>
/// The name clash question of "ask every time" (app-flow, state 10): Keep both or Skip, and "Apply to all" when more files follow. There is no Replace.
/// Closing it any other way (X, Alt+F4, Esc) is Skip for this file only. Focus starts on Keep both; Tab goes checkbox, Keep both, Skip.
/// </summary>
public sealed partial class NameClashDialog : Window
{
    private ClashAnswer _answer = ClashAnswer.Skip;
    private bool _chosen;

    // For the designer and the XAML loader.
    public NameClashDialog()
    {
        InitializeComponent();
    }

    public NameClashDialog(Localizer text, ClashQuestion question)
        : this()
    {
        Title = text["clash.title"];
        TitleText.Text = Title;
        var message = text.Format("clash.message", question.OutputName, question.Folder);
        MessageText.Text = message;
        ToolTip.SetTip(MessageText, message);
        AutomationProperties.SetName(MessageText, message); // the whole text, not the trimmed one
        NoteText.Text = text["clash.note"];
        ApplyAllBox.Content = text["clash.all"];
        ApplyAllBox.IsVisible = question.MoreFiles;
        KeepButton.Content = text["clash.keep"];
        SkipButton.Content = text["clash.skip"];
        AutomationProperties.SetName(this, Title);
        Opened += (_, _) => KeepButton.Focus();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    /// <summary>What the user answered. Skip, for this file only, if the window was closed without a button.</summary>
    public ClashReply Reply => new(_answer, _chosen && ApplyAllBox.IsChecked == true);

    /// <summary>Shows the dialog over <paramref name="owner"/> and returns when it is closed. A cancelled token closes it and throws <see cref="OperationCanceledException"/>.</summary>
    public async Task<ClashReply> AskAsync(Window owner, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var _ = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible) // the answer may have closed it a moment before
            {
                Close();
            }
        }));
        await ShowDialog(owner);
        cancellationToken.ThrowIfCancellationRequested();
        return Reply;
    }

    private void OnKeepClick(object? sender, RoutedEventArgs e) => Answer(ClashAnswer.KeepBoth);

    private void OnSkipClick(object? sender, RoutedEventArgs e) => Answer(ClashAnswer.Skip);

    private void Answer(ClashAnswer answer)
    {
        (_answer, _chosen) = (answer, true);
        Close();
    }
}
