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
/// Ticket 14b: several loose files are looked for while they are in the air, and the Donut opens when what they can all become is known.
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

    /// <summary>The search for the files of a drag of several; tests hold it.</summary>
    internal Func<MainViewModel, IReadOnlyList<string>, CancellationToken, Task<BatchFound?>> Searcher { get; set; } =
        static (model, paths, token) => model.FindBatchAsync(paths, token);

    private int _leaveToken, _dropIds;
    private bool _refusalShown, _ringArmed, _dragMarked;

    /// <summary>What the window knows of the drag in progress.</summary>
    private sealed class Drag(DropCheck check)
    {
        public DropCheck Check { get; } = check;

        /// <summary>The Format the header says, once known: the Slices were laid out for it.</summary>
        public string? Format { get; set; }

        public DonutFace? Face { get; set; }

        /// <summary>The search for the files of a Batch, and what ends it. <c>End</c> releases the source, unless a Drop has taken it over.</summary>
        public Task<BatchFound?>? Search { get; set; }

        public CancellationTokenSource? Cancel { get; set; }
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
        var cancel = drag?.Cancel;
        if (drag is not null)
        {
            drag.Cancel = null; // taken over: End must not stop the search the drop is going to use
        }

        End(restoreAccent: !taken); // a file about to load keeps the accent of the drag: putting the old one back would flash it before the fade to the new one

        // The platform may deliver a Drop after a DragOver said no, and a Drop may come with no Enter before it: look at the drag again.
        var check = model.IsBusy ? new DropCheck(null, "drop.refused.busy") : drag?.Check ?? DropCheck.Of(e.DataTransfer);
        e.DragEffects = check.Accepted && CanCopy(e) ? DragDropEffects.Copy : DragDropEffects.None; // always a copy: the Source is never moved (S4)
        if (!check.Accepted || e.DragEffects == DragDropEffects.None)
        {
            Release(cancel);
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
            var search = drag?.Search;
            if (search is not { IsCompletedSuccessfully: true, Result: not null })
            {
                SetLookBack(); // now: the search for the files may be long, and the drag is over
            }

            await model.LoadBatchAsync(check.Batch!, search, cancel);
            if (_drag is null)
            {
                SetLookBack();
            }

            if (id == _dropIds && chosen is not null && model.IsBatch && model.Targets.FirstOrDefault(t => t.Format == chosen) is { } offered)
            {
                await ConvertFromDonutAsync(model, offered, at);
            }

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

        await ConvertFromDonutAsync(model, target, at);
    }

    private async Task ConvertFromDonutAsync(MainViewModel model, TargetItem target, Point at)
    {
        model.SelectedTarget = target;
        _ringArmed = true;
        CancelRing.Margin = RingMargin(at);
        await model.ConvertAsync();
        _ringArmed = false;
    }

    private static void Release(CancellationTokenSource? cancel)
    {
        cancel?.Cancel();
        cancel?.Dispose();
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
            // A folder, or more files than a Batch takes: nothing is looked at until the drop.
            if (!check.HasFolder && check.Batch!.Count <= model.MaxBatchFiles)
            {
                ShowNote(_text["drop.analysing"], e.GetPosition(DragOverlay), null);
                var cancel = drag.Cancel = new CancellationTokenSource();
                drag.Search = SearchAsync(model, check.Batch, cancel.Token);
                Reading = OfferAsync(drag, drag.Search);
            }

            return;
        }

        if (DropCheck.IsCloudOnly(path))
        {
            return; // not read before the drop: no Donut
        }

        var at = PlaceDonut(e.GetPosition(DragOverlay), null);
        ShowNote(_text["drop.analysing"], null, at);
        Reading = ReadAsync(drag, path);
    }

    /// <summary>Opens the Donut at the cursor, with a Face or with the Hub alone ("analysing"); gives back where it is.</summary>
    private Rect PlaceDonut(Point cursor, DonutFace? face)
    {
        var donut = _donut ??= NewDonut();
        donut.IsVisible = true;
        donut.Face = face;
        donut.Measure(Size.Infinity);
        var at = DropCheck.Place(cursor, donut.DesiredSize.Width, Root.Bounds.Size, EdgeGap, RenderScaling);
        Canvas.SetLeft(donut, at.X);
        Canvas.SetTop(donut, at.Y);
        DragOverlay.IsVisible = true;
        _ = donut.OpenAsync();
        return new Rect(at, donut.DesiredSize);
    }

    /// <summary>Null when a file is only in the cloud: then no header is read before the drop.</summary>
    private async Task<BatchFound?> SearchAsync(MainViewModel model, IReadOnlyList<string> paths, CancellationToken token)
    {
        var cloud = await Task.Run(
            () => paths.Any(p =>
            {
                token.ThrowIfCancellationRequested();
                return DropCheck.IsCloudOnly(p);
            }),
            token).ConfigureAwait(true);
        return cloud ? null : await Searcher(model, paths, token).ConfigureAwait(true);
    }

    /// <summary>The Donut of a Batch, once the files are known. An answer for a drag that is over touches nothing.</summary>
    private async Task OfferAsync(Drag drag, Task<BatchFound?> search)
    {
        BatchFound? found;
        try
        {
            found = await search.ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            found = null; // cancelled, or a failure that the drop will meet again and report
        }

        if (_drag != drag)
        {
            return;
        }

        DragNote.IsVisible = false;
        if (found is null || found.Scan.Items.Count == 0)
        {
            return;
        }

        SetLook(found.Category);
        var cursor = this.TranslatePoint(_lastPoint, DragOverlay) ?? _lastPoint;
        if (found.Offer.Count == 0)
        {
            ShowNote(_text[found.Scan.Items.Any(i => i.Skip is null) ? "batch.nocommon" : "batch.nothing"], cursor, null);
        }
        else if (DonutFace.Layout(found.Offer, DonutView.Shape) is { Outcome: DonutOutcome.Ready } face)
        {
            drag.Face = face;
            PlaceDonut(cursor, face);
        }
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
        Release(_drag?.Cancel);
        _drag = null;
        if (_donut is not null)
        {
            _donut.IsVisible = false; // or the next note would show it again
        }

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
