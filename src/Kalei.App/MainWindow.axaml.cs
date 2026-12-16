using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace Kalei.App;

public sealed partial class MainWindow : Window
{
    private readonly AccentTransition? _accent;
    private readonly Action? _firstFramesDone;
    private readonly Func<bool> _animations = () => true;
    private MainState _lastState;
    private bool _started;

    // The designer and the headless tests build the window with no ViewModel; the real one always has it.
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <param name="firstFramesDone">Called once, after the second frame: the work that must not delay the window starts here.</param>
    public MainWindow(MainViewModel viewModel, Func<bool> animationsEnabled, Action? firstFramesDone)
        : this()
    {
        DataContext = viewModel;
        _firstFramesDone = firstFramesDone;
        _animations = animationsEnabled;
        _accent = new AccentTransition((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!, Bloom, animationsEnabled);
        DragDrop.AddDropHandler(DropZone, OnDrop);
        DragDrop.AddDragOverHandler(DropZone, OnDragOver);
        DragDrop.AddDragEnterHandler(DropZone, (_, _) => DropEdge.StrokeThickness = 3);
        DragDrop.AddDragLeaveHandler(DropZone, (_, _) => DropEdge.StrokeThickness = 2);
        viewModel.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.Category):
                    _ = ApplyAccentAsync();
                    break;
                case nameof(MainViewModel.State):
                    OnStateChanged(viewModel.State);
                    break;
                case nameof(MainViewModel.ProgressValue) or nameof(MainViewModel.IsIndeterminate):
                    UpdateProgress();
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
        EdgeBorder.BorderBrush = Model?.Edge switch
        {
            EdgeSignal.Done => (IBrush)Application.Current!.Resources["AccentBrush"]!,
            EdgeSignal.Error => (IBrush)Application.Current!.Resources["ErrorBrush"]!,
            _ => Brushes.Transparent,
        };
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
    }

    private async Task ApplyAccentAsync()
    {
        ApplyOnAccent();
        if (_accent is not null)
        {
            await _accent.ToAsync(Palette.Accent(Model?.Category ?? "other", IsDark));
        }
    }

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropEdge.StrokeThickness = 2;
        if (e.DataTransfer.TryGetFiles() is { Length: > 0 } files && files[0].TryGetLocalPath() is { } path && Model is { } model)
        {
            await model.LoadAsync(path);
        }
    }

    private async void OnChooseClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = model.PickerTitle, AllowMultiple = false });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            await model.LoadAsync(path);
        }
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

    private void OnShowInFolderClick(object? sender, RoutedEventArgs e) => Model?.ShowInFolder();

    private void OnConvertAnotherClick(object? sender, RoutedEventArgs e) => Model?.ConvertAnother();

    private void OnDismissClick(object? sender, RoutedEventArgs e) => Model?.Dismiss();
}
