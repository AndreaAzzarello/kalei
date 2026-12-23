using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kalei.Core.Conversions;
using Kalei.Donut;

namespace Kalei.App;

/// <summary>
/// Ticket 12b: files dragged over the window. One drag at a time is followed by <see cref="_drag"/>. The Donut opens at the point where the drag came in
/// (it does not follow the cursor, or no Slice could be reached), the window edge and the accent take the Category once the header has said which it is, and
/// a release on a Slice starts the Conversion. The Donut is created at the first drag, not at start-up. Nothing in DragOver reads a file.
/// </summary>
public sealed partial class MainWindow
{
    private const double EdgeGap = 4;
    private const double RingSide = 48;

    private DonutView? _donut;
    private Drag? _drag;

    /// <summary>The header read and the filling of the Slices of the last drag: tests wait for it instead of a timer.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <summary>The header read of a file in the air; tests hold it to see the window before the Format is known.</summary>
    internal Func<string, Kalei.Core.Detection.DetectionResult?> Sniffer { get; set; } = FileInspector.Sniff;

    private int _leaveToken, _dropIds;
    private bool _refusalShown, _ringArmed, _dragMarked;

    /// <summary>What the window knows of the drag in progress.</summary>
    private sealed class Drag(DropCheck check)
    {
        public DropCheck Check { get; } = check;

        /// <summary>The Format the header says, once known: the Slices were laid out for it.</summary>
        public string? Format { get; set; }

        public DonutFace? Face { get; set; }
    }

    // OLE raises Leave and Enter again every time the cursor goes from one element of the window to another, so each of the three events starts here
    // (an Enter or an Over while a drag is followed just goes on with it) and a Leave only counts if nothing follows it before the next turn of the dispatcher.
    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        MarkFirstDrag();
        Follow(e);
    }

    private void OnDragOver(object? sender, DragEventArgs e) => Follow(e);

    private void Follow(DragEventArgs e)
    {
        _leaveToken++;
        _lastPoint = e.GetPosition(this);
        if (_drag is null)
        {
            Begin(e);
            return;
        }

        e.DragEffects = _drag.Check.Accepted && CanCopy(e) ? DragDropEffects.Copy : DragDropEffects.None;
        if (_drag.Face is not null)
        {
            _donut?.PointAt(e.GetPosition(_donut));
        }
    }

    // Esc and the cursor leaving the window both arrive as a Leave: the drag ends without any effect, and a refused one tells why.
    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        var token = ++_leaveToken;
        Dispatcher.UIThread.Post(() =>
        {
            if (token == _leaveToken && _drag is { } drag)
            {
                End();
                if (drag.Check.RefusalKey is { } key)
                {
                    Refuse(key);
                }
            }
        }, DispatcherPriority.Background);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        _leaveToken++;
        if (Model is not { } model)
        {
            return;
        }

        var drag = _drag;
        string? chosen = null;
        if (drag?.Face is { } face && _donut is { } donut)
        {
            donut.PointAt(e.GetPosition(donut));
            chosen = donut.HotIndex is { } hot ? face.Slices[hot].Format : null;
        }

        var taken = drag?.Check.Accepted == true && !model.IsBusy;
        End(restoreAccent: !taken); // a file about to load keeps the accent of the drag: putting the old one back would flash it before the fade to the new one

        // The platform may deliver a Drop after a DragOver said no, and a Drop may come with no Enter before it: look at the drag again.
        var check = model.IsBusy ? new DropCheck(null, "drop.refused.busy") : drag?.Check ?? DropCheck.Of(e.DataTransfer);
        e.DragEffects = check.Accepted && CanCopy(e) ? DragDropEffects.Copy : DragDropEffects.None; // always a copy: the Source is never moved (S4)
        if (!check.Accepted || e.DragEffects == DragDropEffects.None)
        {
            if (check.RefusalKey is { } key)
            {
                Refuse(key);
            }

            return;
        }

        Probe?.Write("dropped", 0); // what reading the names of a large drag cost
        var at = e.GetPosition(Root);
        var id = ++_dropIds;
        if (check.Path is not { } path)
        {
            SetLookBack(); // now: the search for the files may be long, and the drag is over
            await model.LoadBatchAsync(check.Batch!);
            return;
        }

        await model.LoadAsync(path, chosen is not null); // a release on a Slice is a choice: no debounce
        if (_drag is null)
        {
            SetLookBack(); // the card's own Category now (the same colour in the usual case, so nothing moves; the neutral one if the file did not load)
        }

        // A Slice was chosen: only if the file is still what the Slices were made for, and the card has the target. Otherwise the drop is just a drop.
        if (id != _dropIds || chosen is null || drag?.Format is not { } sniffed || model.State is not (MainState.FileDropped or MainState.TargetChosen)
            || model.Message is not null || model.FormatName != Localizer.FormatName(sniffed) || model.Targets.FirstOrDefault(t => t.Format == chosen) is not { } target)
        {
            return;
        }

        model.SelectedTarget = target;
        _ringArmed = true;
        CancelRing.Margin = RingMargin(at);
        await model.ConvertAsync();
        _ringArmed = false;
    }

    private static bool CanCopy(DragEventArgs e) => e.DragEffects.HasFlag(DragDropEffects.Copy);

    private void Begin(DragEventArgs e)
    {
        if (Model is not { } model)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        ClearRefusal();
        Probe?.Write("enter", 0); // the start line: what follows counts from the drag, not from the start of the App
        var check = model.IsBusy ? new DropCheck(null, "drop.refused.busy") : DropCheck.Of(e.DataTransfer);
        var drag = _drag = new Drag(check);
        if (!check.Accepted || !CanCopy(e))
        {
            e.DragEffects = DragDropEffects.None;
            if (check.RefusalKey is { } key)
            {
                ShowNote(_text[key], e.GetPosition(DragOverlay), null);
            }

            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        DropEdge.StrokeThickness = 3;
        SetLook("other"); // until the header has been read: never the Category from the name
        if (check.Path is not { } path)
        {
            return; // a Batch: nothing is looked at while it is in the air, and there is no Donut yet
        }

        var donut = _donut ??= NewDonut();
        donut.Face = null; // the Hub alone: "analysing"
        donut.Measure(Size.Infinity);
        var at = DropCheck.Place(e.GetPosition(DragOverlay), donut.DesiredSize.Width, Root.Bounds.Size, EdgeGap, RenderScaling);
        Canvas.SetLeft(donut, at.X);
        Canvas.SetTop(donut, at.Y);
        DragOverlay.IsVisible = true;
        ShowNote(_text["drop.analysing"], null, new Rect(at, donut.DesiredSize));
        _ = donut.OpenAsync();
        Reading = ReadAsync(drag, path);
    }

    /// <summary>The header off the UI thread, then the catalog: the Slices fill in. A newer drag, a Leave or a Drop makes the answer worthless and it is dropped.</summary>
    private async Task ReadAsync(Drag drag, string path)
    {
        var found = await Task.Run(() => Sniffer(path)).ConfigureAwait(true);
        if (_drag != drag)
        {
            return;
        }

        SetLook(found?.Category ?? "other");
        var start = await _ready.ConfigureAwait(true);
        if (_drag != drag || _donut is not { } donut)
        {
            return;
        }

        drag.Format = found?.Format;
        if (found?.Format is { } format && start.Catalog is { } catalog && start.SandboxReady
            && DonutFace.Layout(TargetFormats.For(catalog, format), DonutView.Shape) is { Outcome: DonutOutcome.Ready } face)
        {
            drag.Face = donut.Face = face;
            DragNote.IsVisible = false;
            if (this.TranslatePoint(_lastPoint, donut) is { } local)
            {
                donut.PointAt(local);
            }
        }
        else
        {
            DragNoteText.Text = _text["card.unsupported"]; // no Format, or nothing to convert to: the drop will show why on the card
        }
    }

    private Point _lastPoint;

    private DonutView NewDonut()
    {
        var donut = new DonutView(_text, _animations);
        DragOverlay.Children.Insert(0, donut);
        return donut;
    }

    private void ShowNote(string text, Point? near, Rect? below)
    {
        DragNoteText.Text = text;
        DragNote.IsVisible = true;
        DragOverlay.IsVisible = true;
        DragNote.Measure(new Size(DragNote.MaxWidth, double.PositiveInfinity));
        var size = DragNote.DesiredSize;
        var anchor = below is { } r ? new Point(r.Center.X, r.Bottom + 8) : (near ?? default) + new Point(0, 24);
        var x = Math.Clamp(anchor.X - (size.Width / 2), EdgeGap, Math.Max(EdgeGap, Root.Bounds.Width - size.Width - EdgeGap));
        var y = Math.Clamp(anchor.Y, EdgeGap, Math.Max(EdgeGap, Root.Bounds.Height - size.Height - EdgeGap));
        Canvas.SetLeft(DragNote, x);
        Canvas.SetTop(DragNote, y);
    }

    /// <summary>Instant, never through <see cref="AccentTransition"/>: a drag that comes to nothing must leave nothing behind (the Bloom does not turn).</summary>
    private void SetLook(string category)
    {
        ApplyOnAccent();
        ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = Palette.Accent(category, IsDark);
        EdgeBorder.BorderBrush = (IBrush)Application.Current!.Resources["AccentBrush"]!;
    }

    private void End(bool restoreAccent = true)
    {
        _drag = null;
        DragOverlay.IsVisible = false;
        DragNote.IsVisible = false;
        DropEdge.StrokeThickness = 2;
        _donut?.PointAt(null);
        if (restoreAccent)
        {
            SetLookBack();
        }
        else
        {
            ApplyEdge();
        }
    }

    private void SetLookBack()
    {
        ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = Palette.Accent(Model?.Category ?? "other", IsDark);
        ApplyEdge();
    }

    private void Refuse(string key)
    {
        Model?.Refuse(key);
        _refusalShown = true;
        UpdateRefusal();
    }

    private void ClearRefusal()
    {
        if (_refusalShown)
        {
            _refusalShown = false;
            Model?.Refuse(null);
        }
    }

    private void UpdateRefusal()
    {
        RefusalLine.Text = Model?.DropMessage;
        RefusalLine.IsVisible = Model is { IsEmpty: false, DropMessage: not null }; // in the first state the Drop zone shows it
    }

    private Thickness RingMargin(Point centre)
    {
        var at = DropCheck.Place(centre, RingSide, Root.Bounds.Size, EdgeGap, RenderScaling);
        return new Thickness(at.X, at.Y, 0, 0);
    }

    private void UpdateRing()
    {
        CancelRing.IsVisible = _ringArmed && !_asking && Model?.IsConverting == true;
        Ring.Value = Model is { IsIndeterminate: false } model ? model.ProgressValue : -1;
    }

    /// <summary>W10 (ticket 04), only when the App was started with <c>--drag-marks</c>: the first drag-enter and the two frames after it.</summary>
    private void MarkFirstDrag()
    {
        if (_dragMarksFile is not { } file || _dragMarked)
        {
            return;
        }

        _dragMarked = true;
        StartupMarks.Mark("dragEnter");
        RequestAnimationFrame(_ =>
        {
            StartupMarks.Mark("dragFrame1");
            RequestAnimationFrame(_ =>
            {
                StartupMarks.Mark("dragFrame2");
                StartupMarks.WriteReport("shipped-drag", file);
            });
        });
    }
}
