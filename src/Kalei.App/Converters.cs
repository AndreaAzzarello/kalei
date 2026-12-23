using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Kalei.Core.Conversions;

namespace Kalei.App;

/// <summary>Value converters of the window. The Preview is drawn from raw BGRA pixels the Worker made: the App has no image decoder (S3).</summary>
public static class Converters
{
    public static readonly FuncValueConverter<PreviewImage?, IImage?> Preview = new(ToBitmap);

    /// <summary>The line icon of a Category. The name is always shown next to it (the colour is never the only signal).</summary>
    public static readonly FuncValueConverter<string?, Geometry?> Glyph = new(category => Geometry.Parse(category switch
    {
        "image" => "M3,5 H21 V19 H3 Z M3,16 L9,10 L13,14 L16,11 L21,16",
        "document" => "M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19 M9,13 H16 M9,17 H16",
        "spreadsheet" => "M3,5 H21 V19 H3 Z M3,10 H21 M3,15 H21 M9,5 V19 M15,5 V19",
        _ => "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,8 V13 M12,16 V16.5",
    }));

    /// <summary>The line icon of the status of a Batch row. The status is always written next to it.</summary>
    public static readonly FuncValueConverter<BatchStatus, Geometry?> Status = new(status => Geometry.Parse(status switch
    {
        BatchStatus.Converting => "M5,12 H19 M13,6 L19,12 L13,18",
        BatchStatus.Done => "M5,12.5 L10,17.5 L19,7",
        BatchStatus.Failed => "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,7.5 V13 M12,16.5 V17",
        BatchStatus.Cancelled => "M6,6 L18,18 M18,6 L6,18",
        BatchStatus.Skipped => "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M8,12 H16",
        _ => "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,7.5 V12 L15,14",
    }));

    private static WriteableBitmap? ToBitmap(PreviewImage? preview)
    {
        if (preview is null)
        {
            return null;
        }

        var bitmap = new WriteableBitmap(new PixelSize(preview.Width, preview.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < preview.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(preview.Bgra, y * preview.Width * 4, buffer.Address + (y * buffer.RowBytes), preview.Width * 4);
        }

        return bitmap;
    }
}
