using Avalonia;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace Kalei.App;

/// <summary>What a drag carries, as far as the window is concerned (ticket 12b). Nothing is read from a file here: only the names the drag lists.</summary>
/// <param name="Path">The local path of the one file to take; null unless the drag is accepted.</param>
/// <param name="RefusalKey">The text key of the reason, when the drag is refused with a message; null when it is accepted or silently ignored.</param>
public sealed record DropCheck(string? Path, string? RefusalKey)
{
    public bool Accepted => Path is not null;

    public static readonly DropCheck Ignored = new(null, null);

    /// <summary>
    /// Only real files of the file system are taken, one at a time. Text, links on the web, virtual files (an Outlook attachment, something inside an open zip: they
    /// carry no file) and a file with no local path are ignored; several items, a folder and a shortcut are refused with a message. Symbolic links and junctions
    /// stay the Broker's business, as for every Source.
    /// </summary>
    public static DropCheck Of(IDataTransfer data)
    {
        if (!data.Contains(DataFormat.File) || data.TryGetFiles() is not { Length: > 0 } items)
        {
            return Ignored;
        }

        if (items.Length > 1)
        {
            return new(null, "drop.refused.many");
        }

        if (items[0] is IStorageFolder)
        {
            return new(null, "drop.refused.folder");
        }

        if (items[0].TryGetLocalPath() is not { Length: > 0 } path)
        {
            return Ignored;
        }

        var extension = System.IO.Path.GetExtension(path);
        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".url", StringComparison.OrdinalIgnoreCase)
            ? new(null, "drop.refused.shortcut")
            : new(path, null);
    }

    /// <summary>
    /// Where the top left corner of a square of <paramref name="side"/> goes so that it is centred on the cursor and whole inside the client area (DIP),
    /// <paramref name="margin"/> from every edge. A square that does not fit sits at the top left. Rounded to whole device pixels, so the 1 px outlines stay sharp.
    /// </summary>
    public static Point Place(Point cursor, double side, Size area, double margin, double scale)
    {
        double Fit(double centre, double room)
        {
            // The limits are rounded inwards to whole device pixels, so the rounded position can never leave them.
            var low = Math.Ceiling(margin * scale) / scale;
            var high = Math.Floor((room - side - margin) * scale) / scale;
            return high < low ? low : Math.Clamp(Math.Round((centre - (side / 2)) * scale) / scale, low, high);
        }

        return new Point(Fit(cursor.X, area.Width), Fit(cursor.Y, area.Height));
    }
}
