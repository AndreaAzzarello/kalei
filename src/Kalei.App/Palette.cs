using Avalonia.Media;

namespace Kalei.App;

/// <summary>The colour tokens of docs/design-brief.md. Every text pair is at least 4.5:1, every graphic at least 3:1 (tested).</summary>
public static class Palette
{
    public static Color Bg(bool dark) => dark ? Color.Parse("#151518") : Color.Parse("#F6F5F3");

    public static Color Surface(bool dark) => dark ? Color.Parse("#1F1F24") : Color.Parse("#FFFFFF");

    public static Color Text(bool dark) => dark ? Color.Parse("#EDEDF0") : Color.Parse("#1B1B1F");

    public static Color Muted(bool dark) => dark ? Color.Parse("#A3A3AD") : Color.Parse("#5B5B63");

    public static Color OnAccent(bool dark) => dark ? Color.Parse("#151518") : Color.Parse("#FFFFFF");

    /// <summary>The 1 px outline of a Donut Slice: a graphic at 3:1 or more on bg and on surface, never for text, never with opacity (design brief).</summary>
    public static Color Outline(bool dark) => dark ? Color.Parse("#6B6B74") : Color.Parse("#86868E");

    public static Color Error(bool dark) => dark ? Color.Parse("#FF8A80") : Color.Parse("#B3261E");

    /// <summary>The accent of a Category id (<c>image</c>, <c>document</c>, <c>spreadsheet</c>; anything else is <c>other</c>). Audio, video and archive come with their Modules.</summary>
    public static Color Accent(string category, bool dark) => (category, dark) switch
    {
        ("image", false) => Color.Parse("#6A45DE"),
        ("image", true) => Color.Parse("#AB95FF"),
        ("document", false) => Color.Parse("#1D5DBA"),
        ("document", true) => Color.Parse("#86B6FF"),
        ("spreadsheet", false) => Color.Parse("#1A7443"),
        ("spreadsheet", true) => Color.Parse("#62D493"),
        (_, false) => Color.Parse("#4E5D6B"),
        (_, true) => Color.Parse("#AAB6C2"),
    };

    /// <summary>WCAG 2.x contrast ratio of two colours.</summary>
    public static double Contrast(Color a, Color b)
    {
        var (hi, lo) = (Luminance(a), Luminance(b));
        if (hi < lo)
        {
            (hi, lo) = (lo, hi);
        }

        return (hi + 0.05) / (lo + 0.05);
    }

    private static double Luminance(Color c) => (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));

    private static double Linear(byte channel)
    {
        var s = channel / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
