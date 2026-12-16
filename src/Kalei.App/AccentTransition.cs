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

        // The end value is set first and the animations only draw the way there (FillMode.None): nothing is held after they end, so a later
        // instant change (Reduce animations turned on) or a change that overlaps this one cannot be hidden by an animation value.
        var from = accent.Color;
        var fromAngle = bloom.Angle;
        accent.Color = target;
        bloom.Angle = (fromAngle + 120) % 360;
        var fade = new Animation
        {
            Duration = Duration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.None,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(SolidColorBrush.ColorProperty, from) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(SolidColorBrush.ColorProperty, target) } },
            },
        };
        await Task.WhenAll(fade.RunAsync(accent), Turn(fromAngle).RunAsync(bloom));
    }

    /// <summary>The Done signal (design brief): one 120 degree step of the Bloom, instant with Windows "Reduce animations" on.</summary>
    public async Task TurnAsync()
    {
        var fromAngle = bloom.Angle;
        bloom.Angle = (fromAngle + 120) % 360;
        if (animationsEnabled())
        {
            await Turn(fromAngle).RunAsync(bloom);
        }
    }

    private static Animation Turn(double fromAngle) => new()
    {
        Duration = Duration,
        Easing = new CubicEaseOut(),
        FillMode = FillMode.None,
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(BloomIcon.AngleProperty, fromAngle) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(BloomIcon.AngleProperty, fromAngle + 120) } },
        },
    };
}
