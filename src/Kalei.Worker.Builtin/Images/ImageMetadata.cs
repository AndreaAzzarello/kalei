using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using NetVips;

namespace Kalei.Worker.Builtin.Images;

/// <summary>
/// What an Output may keep of the metadata of its Source (owner decision of ticket 09b, a whitelist): the EXIF dates and the colour profile.
/// Everything else goes. The EXIF block of the Source is never copied: a new one is built from the three dates, each checked to be a date, so
/// that no GPS (in the EXIF, the XMP, a maker note, the thumbnail or a text chunk) and no free text can ride along.
/// </summary>
internal static partial class ImageMetadata
{
    private const string DateTime = "exif-ifd0-DateTime";
    private const string Original = "exif-ifd2-DateTimeOriginal";
    private const string Digitized = "exif-ifd2-DateTimeDigitized";

    /// <summary>EXIF date format, exactly 19 characters, ASCII digits only (<c>\d</c> would accept other scripts).</summary>
    [GeneratedRegex(@"^[0-9]{4}:[0-9]{2}:[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex DateFormat();

    /// <summary>
    /// The picture with only the whitelisted metadata: no EXIF, XMP, IPTC, Photoshop block or text, an orientation of 1 (the pixels are already
    /// upright), the colour profile untouched, and a fresh EXIF block with the dates the Source had (none, if it had none).
    /// </summary>
    public static Image Whitelisted(Image image)
    {
        var dates = new[] { DateTime, Original, Digitized }.Select(name => (Name: name, Value: DateOf(image, name))).Where(d => d.Value is not null).ToList();
        return image.Mutate(m =>
        {
            foreach (var field in m.GetFields().Where(IsRemoved))
            {
                m.Remove(field);
            }

            m.Set(GValue.GIntType, "orientation", 1);
            if (dates.Count > 0)
            {
                m.Set(GValue.BlobType, "exif-data", ExifBlock(dates.ToDictionary(d => d.Name, d => d.Value!)));
            }
        });
    }

    private static bool IsRemoved(string field) =>
        field.StartsWith("exif-", StringComparison.Ordinal) || field.StartsWith("png-comment-", StringComparison.Ordinal)
        || field is "xmp-data" or "iptc-data" or "photoshop-data";

    /// <summary>libvips shows a date as "2024:05:17 10:20:30 (description, ASCII, 20 components...)": the first 19 characters are the value.</summary>
    private static string? DateOf(Image image, string name)
    {
        if (!image.Contains(name) || image.Get(name) is not string text || text.Length < 19)
        {
            return null;
        }

        var value = text[..19];
        return DateFormat().IsMatch(value) ? value : null;
    }

    /// <summary>A little-endian EXIF block: IFD0 with DateTime and a pointer to an EXIF IFD with DateTimeOriginal and DateTimeDigitized (the ones that exist).</summary>
    private static byte[] ExifBlock(Dictionary<string, string> dates)
    {
        var inner = new List<(ushort Tag, string Value)>();
        if (dates.TryGetValue(Original, out var original))
        {
            inner.Add((0x9003, original));
        }

        if (dates.TryGetValue(Digitized, out var digitized))
        {
            inner.Add((0x9004, digitized));
        }

        var outer = new List<(ushort Tag, string? Value)>();
        if (dates.TryGetValue(DateTime, out var date))
        {
            outer.Add((0x0132, date));
        }

        // Layout: header (8) | IFD0 | its dates | EXIF IFD | its dates. Every date is 20 bytes, so out of line.
        var outerEntries = outer.Count + (inner.Count > 0 ? 1 : 0);
        var outerSize = 2 + (12 * outerEntries) + 4 + (20 * outer.Count);
        using var stream = new MemoryStream();
        stream.Write("II*\0"u8);
        WriteUInt32(stream, 8);
        WriteUInt16(stream, outerEntries);
        var dataAt = 8 + 2 + (12 * outerEntries) + 4;
        foreach (var (tag, _) in outer)
        {
            WriteEntry(stream, tag, 2, 20, (uint)dataAt);
            dataAt += 20;
        }

        if (inner.Count > 0)
        {
            WriteEntry(stream, 0x8769, 4, 1, (uint)(8 + outerSize)); // pointer to the EXIF IFD
        }

        WriteUInt32(stream, 0);
        foreach (var (_, value) in outer)
        {
            stream.Write(Encoding.ASCII.GetBytes(value!));
            stream.WriteByte(0);
        }

        if (inner.Count > 0)
        {
            WriteUInt16(stream, inner.Count);
            var innerData = (int)stream.Position + (12 * inner.Count) + 4;
            foreach (var (tag, _) in inner)
            {
                WriteEntry(stream, tag, 2, 20, (uint)innerData);
                innerData += 20;
            }

            WriteUInt32(stream, 0);
            foreach (var (_, value) in inner)
            {
                stream.Write(Encoding.ASCII.GetBytes(value));
                stream.WriteByte(0);
            }
        }

        return stream.ToArray();
    }

    private static void WriteEntry(Stream stream, ushort tag, ushort type, uint count, uint value)
    {
        WriteUInt16(stream, tag);
        WriteUInt16(stream, type);
        WriteUInt32(stream, count);
        WriteUInt32(stream, value);
    }

    private static void WriteUInt16(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        stream.Write(bytes);
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }
}
