namespace Kalei.Core.Detection;

/// <summary>
/// What the Core knows about a file after the header stage. <paramref name="Format"/> is null when the file cannot be determined:
/// the Category is then "other" and no conversion is offered. <paramref name="ExtensionMismatch"/> is the MISMATCH notice of
/// docs/ipc-spec.md ("Notices"): raised by the Core, never an error, and the content always wins.
/// </summary>
public sealed record DetectionResult(string? Format, string Category, bool ExtensionMismatch);

public static class FormatDetection
{
    public static DetectionResult Classify(ReadOnlySpan<byte> header, string? extension)
    {
        var format = HeaderDetector.Detect(header);
        if (format is null)
        {
            return new DetectionResult(null, "other", false);
        }

        return new DetectionResult(format, "image", !string.IsNullOrEmpty(extension) && !Matches(format, extension));
    }

    /// <summary>The Format an extension claims, or null if Kalei does not know it. A hint for the MISMATCH notice only (S3): never used to decide anything.</summary>
    public static string? FormatOfExtension(string? extension)
    {
        var ext = extension.AsSpan().TrimStart('.');
        foreach (var (format, accepted) in Extensions)
        {
            foreach (var a in accepted)
            {
                if (ext.Equals(a, StringComparison.OrdinalIgnoreCase))
                {
                    return format;
                }
            }
        }

        return null;
    }

    private static readonly (string Format, string[] Accepted)[] Extensions =
    [
        ("png", ["png"]),
        ("jpg", ["jpg", "jpeg", "jpe", "jfif"]),
        ("gif", ["gif"]),
        ("webp", ["webp"]),
        ("bmp", ["bmp", "dib"]),
        ("tiff", ["tif", "tiff"]),
        ("ico", ["ico"]),
        ("avif", ["avif", "avifs"]),
        ("heic", ["heic", "heif"]),
    ];

    private static bool Matches(string format, string extension) => FormatOfExtension(extension) == format;
}
