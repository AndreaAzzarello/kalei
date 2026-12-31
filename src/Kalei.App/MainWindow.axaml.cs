using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Kalei.App;

public sealed partial class MainWindow : Window
{
    // Set by the full constructor, which is the only one that takes drags; the designer's and the tests' empty one reads nothing at start.
    private readonly Localizer _text = null!;
    private readonly Task<StartupResult> _ready = null!;
    private readonly string? _dragMarksFile;
    private readonly AccentTransition? _accent;
    private readonly Action? _firstFramesDone;
    private readonly Func<bool> _animations = () => true;
    private MainState _lastState;
    private bool _started, _stopped;

    // The designer and the headless tests build the window with no ViewModel; the real one always has it.
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <param name="firstFramesDone">Called once, after the second frame: the work that must not delay the window starts here.</param>
    /// <param name="text">The language of the texts the window makes itself (the Donut, the drag notes).</param>
    /// <param name="ready">The start-up result: the catalog that says which Formats a dragged file can become.</param>
    /// <param name="dragMarksFile">Where the marks of the first drag go (W10, <c>--drag-marks</c>); null: the window marks nothing.</param>
    public MainWindow(MainViewModel viewModel, Func<bool> animationsEnabled, Action? firstFramesDone, Localizer text, Task<StartupResult> ready, string? dragMarksFile = null)
        : this()
    {
        _text = text;
        _ready = ready;
        _dragMarksFile = dragMarksFile;
        DataContext = viewModel;
        viewModel.ClashPrompt = this;
        _firstFramesDone = firstFramesDone;
        _animations = animationsEnabled;
        _accent = new AccentTransition((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!, Bloom, animationsEnabled);
        DragDrop.AddDragEnterHandler(this, OnDragEnter);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDragLeaveHandler(this, OnDragLeave);
        DragDrop.AddDropHandler(this, OnDrop);
        AutomationProperties.SetName(CancelRing, text["progress.cancel"]);
        ToolTip.SetTip(CancelRing, text["progress.cancel"]);
        viewModel.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.Category):
                    _ = ApplyAccentAsync();
                    break;
                case nameof(MainViewModel.Rows) when viewModel.Rows.Count > 0:
                    // After layout and render: what the list cost counts in this line.
                    Dispatcher.UIThread.Post(() => Probe?.Write("loaded", viewModel.Rows.Count), DispatcherPriority.Background);
                    break;
                case nameof(MainViewModel.IsBatch):
                    // The free room goes to the list in a Batch, to the card and its actions otherwise.
                    Grid.SetRow(Scroller, viewModel.IsBatch ? 2 : 1);
                    Grid.SetRowSpan(Scroller, viewModel.IsBatch ? 1 : 2);
                    var cancels = viewModel.IsBatch ? viewModel.CancelLabel : text["progress.cancel"];
                    AutomationProperties.SetName(CancelRing, cancels);
                    ToolTip.SetTip(CancelRing, cancels);
                    break;
                case nameof(MainViewModel.State):
                    OnStateChanged(viewModel.State);
                    break;
                case nameof(MainViewModel.ProgressValue) or nameof(MainViewModel.IsIndeterminate):
                    UpdateProgress();
                    break;
                case nameof(MainViewModel.DropMessage):
                    UpdateRefusal();
                    break;
                case nameof(MainViewModel.OutputNote) when viewModel.OutputNote is not null:
                    // On a small window the card can be taller than the room: the line the user must read comes into view (it is also announced).
                    Dispatcher.UIThread.Post(OutputNoteLine.BringIntoView, DispatcherPriority.Background);
                    break;
            }
        };
        ActualThemeVariantChanged += (_, _) => _ = ApplyAccentAsync();
        ApplyOnAccent();
        _ = ApplyAccentAsync();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FitToScreen();
        if (!_started)
        {
            _started = true;
            StartupMarks.Mark("opened");
            // The second frame: start the recovery and the sandbox set-up only now, so they never delay the window.
            RequestAnimationFrame(_ =>
            {
                StartupMarks.Mark("frame1");
                RequestAnimationFrame(_ =>
                {
                    StartupMarks.Mark("frame2");
                    _firstFramesDone?.Invoke();
                });
            });
        }
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private MainViewModel? Model => DataContext as MainViewModel;

    /// <summary>Only with <c>--batch-marks</c>.</summary>
    internal GapProbe? Probe { get; set; }

    private void FitToScreen()
    {
        if (Screens.ScreenFromWindow(this) is not { } screen)
        {
            return;
        }

        var frame = FrameSize is { } outer ? new Size(outer.Width - ClientSize.Width, outer.Height - ClientSize.Height) : new Size(16, 40);
        var (width, height) = WindowSizing.Fit((screen.WorkingArea.Width / screen.Scaling) - frame.Width, (screen.WorkingArea.Height / screen.Scaling) - frame.Height);
        Width = Math.Min(Width, width); // only ever smaller than asked: a screen never makes the window bigger
        Height = Math.Min(Height, height);

        // The window was centred (CenterScreen) at its preferred size before it was reduced; centre it again at the new size, so its title
        // bar can never end up above the top of the work area.
        var area = screen.WorkingArea;
        var (x, y) = WindowSizing.Center(area.X, area.Y, area.Width, area.Height, (int)((Width + frame.Width) * screen.Scaling), (int)((Height + frame.Height) * screen.Scaling));
        Position = new PixelPoint(x, y);
    }

    private void ApplyOnAccent()
    {
        ((SolidColorBrush)Application.Current!.Resources["OnAccentBrush"]!).Color = Palette.OnAccent(IsDark);
        ((SolidColorBrush)Application.Current!.Resources["ErrorBrush"]!).Color = Palette.Error(IsDark);
    }

    /// <summary>The edge changes at once and never animates, so "Reduce animations" is honoured by construction.</summary>
    private void OnStateChanged(MainState state)
    {
        if (!DragActive)
        {
            ApplyEdge();
        }

        ClearRefusal();
        if (Model is { IsFinished: true } finished)
        {
            Probe?.Write("converted", finished.Rows.Count);
        }

        if (state is not (MainState.Converting or MainState.Cancelling))
        {
            _ringArmed = false; // the ring belongs to one Conversion started from the Donut
        }

        UpdateProgress();
        if (state == MainState.Done)
        {
            _ = _accent?.TurnAsync();
        }

        // Keyboard and screen-reader users must find themselves on the next thing to do.
        Control? target = state switch
        {
            MainState.Converting => CancelButton,
            MainState.Done => ShowFolderButton,
            MainState.Error => RetryButton,
            MainState.Empty when _lastState is MainState.Done or MainState.Converting or MainState.Cancelling => ChooseButton,
            MainState.TargetChosen when Model is { IsBatch: true } batch && _lastState is MainState.Converting or MainState.Cancelling =>
                batch.CanRetry ? RetryBatchButton : batch.CanShowOutputs ? ShowOutputsButton : ConvertButton,
            MainState.TargetChosen when Model is { IsBatch: true } && _lastState == MainState.FileDropped => TargetList,
            MainState.TargetChosen or MainState.FileDropped when _lastState == MainState.Error => TargetList,
            MainState.TargetChosen when _lastState is MainState.Converting or MainState.Cancelling => ConvertButton,
            _ => null,
        };
        _lastState = state;
        if (target is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // The list is not a tab stop, its items are: focus the chosen one (the list was hidden, so its items may not exist yet).
                if (target is ListBox list)
                {
                    list.UpdateLayout();
                    target = (Model?.SelectedTarget is { } chosen ? list.ContainerFromItem(chosen) : null) as Control ?? list;
                }

                target.Focus();
            });
        }
    }

    /// <summary>A drag that is followed owns the edge and the accent until it ends (<c>End</c> puts them back from the model): a load that finishes meanwhile must not touch them.</summary>
    private bool DragActive => _drag is { Check.Accepted: true };

    private void ApplyEdge() => EdgeBorder.BorderBrush = Model?.Edge switch
    {
        EdgeSignal.Done => (IBrush)Application.Current!.Resources["AccentBrush"]!,
        EdgeSignal.Error => (IBrush)Application.Current!.Resources["ErrorBrush"]!,
        _ => Brushes.Transparent,
    };

    /// <summary>With "Reduce animations" on there is no moving bar: a still, dimmed full bar and the words say "working".</summary>
    private void UpdateProgress()
    {
        if (Model is not { } model)
        {
            return;
        }

        var moving = _animations();
        Bar.IsIndeterminate = model.IsIndeterminate && moving;
        Bar.Value = model.IsIndeterminate ? (moving ? 0 : 100) : model.ProgressValue * 100;
        Bar.Opacity = model.IsIndeterminate && !moving ? 0.4 : 1;
        UpdateRing();
    }

    private async Task ApplyAccentAsync()
    {
        ApplyOnAccent();
        if (_accent is not null && !DragActive)
        {
            await _accent.ToAsync(Palette.Accent(Model?.Category ?? "other", IsDark));
        }
    }

    private async void OnChooseClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = model.PickerTitle, AllowMultiple = true });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 1)
        {
            await model.LoadAsync(paths[0]);
        }
        else if (paths.Count > 1)
        {
            Probe?.Write("chosen", 0);
            await model.LoadBatchAsync(paths);
        }
    }

    private async void OnChooseBatchFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = model.BatchPickerTitle, AllowMultiple = false });
        if (folders.Count == 0)
        {
            return;
        }

        if (folders[0].TryGetLocalPath() is { Length: > 0 } path)
        {
            Probe?.Write("chosen", 0);
            await model.LoadBatchAsync([path]);
        }
        else
        {
            model.Refuse("output.unsupported");
        }
    }

    private async void OnRetryBatchClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.RetryBatchAsync();
        }
    }

    // Closing while something is being converted: the window goes at once, the process only when the Core has ended its Workers and removed what was
    // half written. A shutdown of Windows is not held back: the journal cleans up at the next start.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || Model is not { } model)
        {
            return;
        }

        if (_drag is not null)
        {
            End(); // files still in the air: their search stops here
        }

        if (!_stopped)
        {
            Probe?.Write("closing", model.Rows.Count);
        }

        if (model.IsWorking && !_stopped && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
            Hide();
            _ = CloseWhenStoppedAsync(model);
        }
        else
        {
            model.Dispose(); // a search for files or an inspection in progress
        }
    }

    private async Task CloseWhenStoppedAsync(MainViewModel model)
    {
        await model.StopAsync();
        _stopped = true;
        Close();
    }

    private void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        Model?.Remove();
        ChooseButton.Focus();
    }

    private async void OnConvertClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
        {
            await model.ConvertAsync();
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Model?.Cancel();

    private void OnShowInFolderClick(object? sender, RoutedEventArgs e) => Model?.ShowInFolder(BatchList.SelectedItem as BatchRow);

    private void OnConvertAnotherClick(object? sender, RoutedEventArgs e) => Model?.ConvertAnother();

    private void OnDismissClick(object? sender, RoutedEventArgs e) => Model?.Dismiss();
}
