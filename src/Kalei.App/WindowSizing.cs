namespace Kalei.App;

/// <summary>The window opens at its preferred size, reduced to the work area of the screen (design brief, "Shape, space, motion").</summary>
public static class WindowSizing
{
    public const double PreferredWidth = 560;
    public const double PreferredHeight = 640;
    public const double MinWidth = 480;
    public const double MinHeight = 440;

    /// <param name="availableWidth">Width of the work area in DIP, less the frame of the window.</param>
    /// <param name="availableHeight">Height of the work area in DIP, less the frame (title bar included).</param>
    public static (double Width, double Height) Fit(double availableWidth, double availableHeight) =>
        (Math.Min(PreferredWidth, Math.Max(MinWidth, availableWidth)), Math.Min(PreferredHeight, Math.Max(MinHeight, availableHeight)));

    /// <summary>Top-left corner (physical pixels) that centres a window of <paramref name="outer"/> size inside the work area; never above or left of it.</summary>
    public static (int X, int Y) Center(int areaX, int areaY, int areaWidth, int areaHeight, int outerWidth, int outerHeight) =>
        (areaX + Math.Max(0, (areaWidth - outerWidth) / 2), areaY + Math.Max(0, (areaHeight - outerHeight) / 2));
}
