using System.Globalization;
using Avalonia.Threading;

namespace Kalei.App;

/// <summary>
/// Ticket 14b, criterion 2: how long the UI thread was away at worst. A timer ticks on it; the longest time between two ticks is what a user would
/// feel as a frozen window. Only with <c>--batch-marks &lt;file&gt;</c>. A line is added at each step of a Batch and at closing, with the worst gap
/// since the line before; it holds numbers and the name of the step, never a path or a name (S10).
/// </summary>
internal sealed class GapProbe
{
    /// <summary>Asked for every 10 ms; Windows gives about 16.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(10);

    private readonly string _file;
    private readonly TimeProvider _clock;
    private long _last;
    private TimeSpan _worst;

    public GapProbe(string file, TimeProvider? clock = null)
    {
        _file = file;
        _clock = clock ?? TimeProvider.System;
        _last = _clock.GetTimestamp();
        new DispatcherTimer(Every, DispatcherPriority.Normal, (_, _) => Tick()).Start();
    }

    internal void Tick()
    {
        var now = _clock.GetTimestamp();
        var gap = _clock.GetElapsedTime(_last, now);
        _last = now;
        if (gap > _worst)
        {
            _worst = gap;
        }
    }

    public void Write(string step, int rows)
    {
        Tick(); // a block that is still going on counts in this line
        try
        {
            File.AppendAllText(_file, string.Create(CultureInfo.InvariantCulture, $"{{\"step\":\"{step}\",\"rows\":{rows},\"maxGapMs\":{_worst.TotalMilliseconds:F0}}}\n"));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The line is lost: a measure never stops the App.
        }

        _worst = TimeSpan.Zero;
        _last = _clock.GetTimestamp(); // not the writing of the line itself
    }
}
