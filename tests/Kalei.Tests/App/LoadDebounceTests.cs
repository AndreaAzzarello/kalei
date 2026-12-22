using Avalonia.Threading;
using Kalei.App;
using Kalei.Core.Conversions;
using Kalei.Core.Modules;
using Kalei.Tests.Modules;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>
/// Ticket 13, criterion 5: the first drop is inspected at once; a drop that comes while another is being inspected, or within 150 ms of the last one, waits
/// until 150 ms pass with no newer drop, and only the last file is inspected. The clock is a <see cref="FakeTimeProvider"/>: a timer that has not been moved
/// cannot have fired, so "not started yet" is proved without waiting for anything.
/// </summary>
public sealed class LoadDebounceTests
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60); // only for a broken build; nothing waits for it
    private static readonly ModuleCatalog Catalog = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules);

    private static readonly InspectedFile Png = new() { Name = "photo.png", Length = 100, Format = "png", Category = "image" };

    /// <summary>Each call stays open until the test finishes it or its token is cancelled; the test sees every call and the thread it ran on.</summary>
    private sealed class GatedInspector : IFileInspector
    {
        private readonly Lock _gate = new();
        private readonly List<(string Path, CancellationToken Token, TaskCompletionSource<InspectedFile> Answer, bool OnUiThread)> _calls = [];
        private readonly Dictionary<int, TaskCompletionSource> _started = [];

        public IReadOnlyList<string> Paths
        {
            get
            {
                lock (_gate)
                {
                    return [.. _calls.Select(c => c.Path)];
                }
            }
        }

        public bool AnyOnUiThread
        {
            get
            {
                lock (_gate)
                {
                    return _calls.Exists(c => c.OnUiThread);
                }
            }
        }

        public SourceStamp? Stamp(string path) => null;

        /// <summary>Completes when the n-th inspection (1-based) has been asked for.</summary>
        public Task StartOf(int n)
        {
            lock (_gate)
            {
                return Started(n).Task;
            }
        }

        public bool IsCancelled(int n)
        {
            lock (_gate)
            {
                return _calls[n - 1].Token.IsCancellationRequested;
            }
        }

        public void Finish(int n, InspectedFile file)
        {
            lock (_gate)
            {
                _calls[n - 1].Answer.TrySetResult(file);
            }
        }

        public Task<InspectedFile> InspectAsync(string path, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                var answer = new TaskCompletionSource<InspectedFile>(TaskCreationOptions.RunContinuationsAsynchronously);
                cancellationToken.Register(() => answer.TrySetResult(Png)); // like the real inspector: a cancelled inspection returns quietly
                _calls.Add((path, cancellationToken, answer, Dispatcher.UIThread.CheckAccess()));
                Started(_calls.Count).TrySetResult();
                return answer.Task;
            }
        }

        private TaskCompletionSource Started(int n) =>
            _started.TryGetValue(n, out var signal) ? signal : _started[n] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static (MainViewModel Model, GatedInspector Inspector, FakeTimeProvider Clock) Make()
    {
        var inspector = new GatedInspector();
        var clock = new FakeTimeProvider();
        return (new MainViewModel(inspector, Task.FromResult(new StartupResult(Catalog, true, 0)), new Localizer("en"), clock: clock), inspector, clock);
    }

    private static Task Within(Task task) => task.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_single_drop_is_inspected_at_once_with_no_clock_movement()
    {
        var (model, inspector, _) = Make();

        var load = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));
        inspector.Finish(1, Png);
        await Within(load);

        Assert.Equal(["a.png"], inspector.Paths);
        Assert.Equal(MainState.TargetChosen, model.State);
    }

    [Fact]
    public async Task A_drop_during_an_inspection_waits_150_ms_and_ends_the_older_inspection()
    {
        var (model, inspector, clock) = Make();
        var first = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));

        var second = model.LoadAsync("b.png");
        Assert.True(inspector.IsCancelled(1)); // at once: its Workers are closed while the new drop waits

        clock.Advance(TimeSpan.FromMilliseconds(149));
        Assert.Equal(["a.png"], inspector.Paths); // the timer has not fired
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await Within(inspector.StartOf(2));
        inspector.Finish(2, Png);
        await Within(Task.WhenAll(first, second));

        Assert.Equal(["a.png", "b.png"], inspector.Paths);
        Assert.Equal("photo.png", model.FileName);
    }

    [Fact]
    public async Task A_burst_inspects_the_first_and_the_last_file_only()
    {
        var (model, inspector, clock) = Make();
        var a = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));

        var b = model.LoadAsync("b.png");
        clock.Advance(TimeSpan.FromMilliseconds(100)); // not enough: and c restarts the wait
        var c = model.LoadAsync("c.png");
        clock.Advance(TimeSpan.FromMilliseconds(149));
        Assert.Equal(["a.png"], inspector.Paths);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await Within(inspector.StartOf(2));
        inspector.Finish(2, Png);
        await Within(Task.WhenAll(a, b, c));

        Assert.Equal(["a.png", "c.png"], inspector.Paths);
    }

    [Fact]
    public async Task A_drop_after_150_ms_of_quiet_is_inspected_at_once()
    {
        var (model, inspector, clock) = Make();
        var a = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));
        inspector.Finish(1, Png);
        await Within(a);

        clock.Advance(TimeSpan.FromMilliseconds(150));
        var b = model.LoadAsync("b.png");
        await Within(inspector.StartOf(2)); // with no clock movement
        inspector.Finish(2, Png);
        await Within(b);
    }

    [Fact]
    public async Task A_drop_within_150_ms_of_the_last_one_waits_even_if_the_last_inspection_has_ended()
    {
        var (model, inspector, clock) = Make();
        var a = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));
        inspector.Finish(1, Png);
        await Within(a);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        var b = model.LoadAsync("b.png");
        clock.Advance(TimeSpan.FromMilliseconds(149));
        Assert.Equal(["a.png"], inspector.Paths);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await Within(inspector.StartOf(2));
        inspector.Finish(2, Png);
        await Within(b);
    }

    [Fact]
    public async Task A_release_on_a_Slice_never_waits_for_the_debounce()
    {
        var (model, inspector, _) = Make();
        var first = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));

        var chosen = model.LoadAsync("b.png", chosen: true);
        await Within(inspector.StartOf(2)); // with no clock movement
        Assert.True(inspector.IsCancelled(1));
        inspector.Finish(2, Png);
        await Within(Task.WhenAll(first, chosen));

        Assert.Equal(["a.png", "b.png"], inspector.Paths);
    }

    [Fact]
    public async Task Removing_the_file_while_a_drop_waits_inspects_nothing_and_does_not_throw()
    {
        var (model, inspector, clock) = Make();
        var first = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));
        var second = model.LoadAsync("b.png");

        model.Remove();
        clock.Advance(TimeSpan.FromSeconds(1));
        await Within(Task.WhenAll(first, second));

        Assert.Equal(["a.png"], inspector.Paths);
        Assert.Equal(MainState.Empty, model.State);
    }

    [Fact]
    public Task The_inspection_is_asked_for_off_the_UI_thread() => HeadlessApp.RunAsync(async () =>
    {
        var (model, inspector, _) = Make();

        var load = model.LoadAsync("a.png");
        await Within(inspector.StartOf(1));
        inspector.Finish(1, Png);
        await Within(load);

        Assert.False(inspector.AnyOnUiThread); // the header of the file is read in that call: it must not freeze the window
    });
}
