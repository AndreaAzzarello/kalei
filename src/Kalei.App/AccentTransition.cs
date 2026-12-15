using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Styling;

namespace Kalei.App;

/// <summary>
/// The change of accent when a file arrives (design brief, "Accent transition"): 240 ms, ease-out, a cross-fade of the accent colour
/// while the Bloom takes one step of 120 degrees. With Windows "Reduce animations" on, the colour changes at once and no animation is created.
/// The setting is read at each change, not remembered.
/// </summary>
public sealed class AccentTransition(SolidColorBrush accent, BloomIcon bloom, Func<bool> animationsEnabled)
{
    public static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(240);

    public async Task ToAsync(Color target)
    {
        if (accent.Color == target)
        {
            return;
        }

        if (!animationsEnabled())
        {
            accent.Color = target;
            return;
        }

        var fade = new Animation
        {
            Duration = Duration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(SolidColorBrush.ColorProperty, accent.Color) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(SolidColorBrush.ColorProperty, target) } },
            },
        };
        var turn = new Animation
        {
            Duration = Duration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(BloomIcon.AngleProperty, bloom.Angle) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(BloomIcon.AngleProperty, bloom.Angle + 120) } },
            },
        };
        var to = bloom.Angle + 120;
        await Task.WhenAll(fade.RunAsync(accent), turn.RunAsync(bloom));
        accent.Color = target;
        bloom.Angle = to % 360;
    }
}
