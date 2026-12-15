using System.Buffers.Binary;
using System.Text;

namespace Kalei.Tests.Images;

/// <summary>What goes into a hand-built EXIF block. Nothing here is made by libvips: the samples must not share a bug with the code under test.</summary>
/// <param name="DateValue">The text of every date tag; the default is <see cref="ExifSamples.DateText"/>. A hostile test puts something else there.</param>
/// <param name="Tiff">Width and height of a 8-bit grey picture to build into the structure, which makes it a whole TIFF file (a native GPS IFD, no libvips).</param>
internal sealed record ExifSpec(bool BigEndian = false, int? Orientation = null, bool Date = false, bool Make = false, bool Gps = false, string? DateValue = null, (int Width, int Height)? Tiff = null);

/// <summary>
/// Hand-made EXIF (a TIFF structure: IFD0, an EXIF IFD with the dates, a GPS IFD) and the places it is spliced into, plus the canary
/// patterns the GPS tests look for in every Output (ticket 09b).
/// </summary>
internal static class ExifSamples
{
    public const string DateText = "2024:05:17 10:20:30";
    public const string MakeText = "KaleiCam9000";

    /// <summary>Text that only the XMP packet of the samples holds.</summary>
    public const string XmpSecret = "KaleiXmpSecret";

    // 44 deg 7 min 24.4416 sec N, 11 deg 22 min 38.7654 sec E: the seconds are rationals that no other data contains.
    private static readonly (uint Num, uint Den)[] s_latitude = [(44, 1), (7, 1), (244416, 10000)];
    private static readonly (uint Num, uint Den)[] s_longitude = [(11, 1), (22, 1), (387654, 10000)];

    /// <summary>The bytes of the two GPS second-values in both byte orders, as they appear in a binary EXIF, and the text of the XMP position.</summary>
    public static IEnumerable<byte[]> GpsPatterns()
    {
        foreach (var (num, den) in new[] { (244416u, 10000u), (387654u, 10000u) })
        {
            var big = new byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(big, num);
            BinaryPrimitives.WriteUInt32BigEndian(big.AsSpan(4), den);
            var little = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(little, num);
            BinaryPrimitives.WriteUInt32LittleEndian(little.AsSpan(4), den);
            yield return big;
            yield return little;
        }

        yield return Encoding.ASCII.GetBytes("44,7.40736");
        yield return Encoding.ASCII.GetBytes("11,22.64609");
    }

    private sealed record Entry(ushort Tag, ushort Type, uint Count, byte[] Data);

    public static byte[] Build(ExifSpec spec)
    {
        var big = spec.BigEndian;
        byte[] U16(int v) { var b = new byte[2]; if (big) { BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)v); } else { BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)v); } return b; }
        byte[] U32(uint v) { var b = new byte[4]; if (big) { BinaryPrimitives.WriteUInt32BigEndian(b, v); } else { BinaryPrimitives.WriteUInt32LittleEndian(b, v); } return b; }
        Entry Ascii(ushort tag, string text) => new(tag, 2, (uint)text.Length + 1, [.. Encoding.ASCII.GetBytes(text), 0]);
        Entry Short(ushort tag, int v) => new(tag, 3, 1, U16(v));
        Entry Long(ushort tag, uint v) => new(tag, 4, 1, U32(v));
        Entry Rationals(ushort tag, (uint Num, uint Den)[] values) => new(tag, 5, (uint)values.Length, [.. values.SelectMany(v => U32(v.Num).Concat(U32(v.Den)))]);

        static int Size(List<Entry> entries) => 2 + (12 * entries.Count) + 4 + entries.Where(e => e.Data.Length > 4).Sum(e => (e.Data.Length + 1) & ~1);

        byte[] Ifd(List<Entry> entries, int start)
        {
            using var stream = new MemoryStream();
            stream.Write(U16(entries.Count));
            var dataOffset = start + 2 + (12 * entries.Count) + 4;
            using var data = new MemoryStream();
            foreach (var e in entries.OrderBy(e => e.Tag))
            {
                stream.Write(U16(e.Tag));
                stream.Write(U16(e.Type));
                stream.Write(U32(e.Count));
                if (e.Data.Length <= 4)
                {
                    stream.Write(e.Data);
                    stream.Write(new byte[4 - e.Data.Length]);
                }
                else
                {
                    stream.Write(U32((uint)(dataOffset + data.Length)));
                    data.Write(e.Data);
                    if (e.Data.Length % 2 == 1)
                    {
                        data.WriteByte(0);
                    }
                }
            }

            stream.Write(U32(0)); // no next IFD
            data.WriteTo(stream);
            return stream.ToArray();
        }

        var dateText = spec.DateValue ?? DateText;
        List<Entry> exif = spec.Date ? [Ascii(0x9003, dateText), Ascii(0x9004, dateText)] : [];
        List<Entry> gps = spec.Gps
            ? [Ascii(1, "N"), Rationals(2, s_latitude), Ascii(3, "E"), Rationals(4, s_longitude)]
            : [];
        List<Entry> zero = [];
        if (spec.Make)
        {
            zero.Add(Ascii(0x010F, MakeText));
        }

        if (spec.Orientation is { } orientation)
        {
            zero.Add(Short(0x0112, orientation));
        }

        if (spec.Date)
        {
            zero.Add(Ascii(0x0132, dateText));
        }

        var pixelAt = 0;
        if (spec.Tiff is { } picture)
        {
            zero.AddRange([Long(0x0100, (uint)picture.Width), Long(0x0101, (uint)picture.Height), Short(0x0102, 8), Short(0x0103, 1), Short(0x0106, 1),
                Short(0x0115, 1), Long(0x0116, (uint)picture.Height), Long(0x0117, (uint)(picture.Width * picture.Height))]);
            zero.Add(Long(0x0111, 0)); // StripOffsets, filled in below
        }

        // Layout: header (8) | IFD0 | EXIF IFD | GPS IFD | the pixels of a TIFF. The pointers are LONG entries, so the size of IFD0 does not depend on their values.
        var exifAt = 8 + Size([.. zero, .. (spec.Date ? new[] { Long(0x8769, 0) } : []), .. (spec.Gps ? new[] { Long(0x8825, 0) } : [])]);
        var gpsAt = exifAt + (spec.Date ? Size(exif) : 0);
        if (spec.Tiff is not null)
        {
            pixelAt = gpsAt + (spec.Gps ? Size(gps) : 0);
            zero.RemoveAll(e => e.Tag == 0x0111);
            zero.Add(Long(0x0111, (uint)pixelAt));
        }

        if (spec.Date)
        {
            zero.Add(Long(0x8769, (uint)exifAt));
        }

        if (spec.Gps)
        {
            zero.Add(Long(0x8825, (uint)gpsAt));
        }

        using var result = new MemoryStream();
        result.Write(big ? "MM\0*"u8 : "II*\0"u8);
        result.Write(U32(8));
        result.Write(Ifd(zero, 8));
        if (spec.Date)
        {
            result.Write(Ifd(exif, exifAt));
        }

        if (spec.Gps)
        {
            result.Write(Ifd(gps, gpsAt));
        }

        if (spec.Tiff is { } grey)
        {
            result.Write(Enumerable.Range(0, grey.Width * grey.Height).Select(i => (byte)(i * 7)).ToArray());
        }

        return result.ToArray();
    }

    /// <summary>The JPEG with an APP1 "Exif" segment (and optionally an XMP segment) put after the JFIF header, if there is one.</summary>
    public static string SpliceIntoJpeg(string jpegPath, string outputPath, ExifSpec spec, bool xmp = false)
    {
        var jpeg = File.ReadAllBytes(jpegPath);
        var at = 2;
        if (jpeg[2] == 0xFF && jpeg[3] == 0xE0)
        {
            at = 4 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4));
        }

        using var stream = new MemoryStream();
        stream.Write(jpeg.AsSpan(0, at));
        WriteSegment(stream, [.. "Exif\0\0"u8, .. Build(spec)]);
        if (xmp)
        {
            WriteSegment(stream, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. XmpPacket()]);
        }

        stream.Write(jpeg.AsSpan(at));
        File.WriteAllBytes(outputPath, stream.ToArray());
        return outputPath;
    }

    /// <summary>The PNG with an <c>eXIf</c> chunk after the header.</summary>
    public static string SpliceIntoPng(string pngPath, string outputPath, ExifSpec spec)
    {
        var png = File.ReadAllBytes(pngPath);
        var at = 8 + 12 + 13; // signature, then the IHDR chunk (length, type, 13 bytes, CRC)
        using var stream = new MemoryStream();
        stream.Write(png.AsSpan(0, at));
        PngEncoder.WriteChunk(stream, "eXIf", Build(spec));
        stream.Write(png.AsSpan(at));
        File.WriteAllBytes(outputPath, stream.ToArray());
        return outputPath;
    }

    /// <summary>A PNG with GPS in every way a PNG can carry it: <c>eXIf</c>, an XMP <c>iTXt</c> and the ImageMagick "Raw profile type exif" <c>zTXt</c>.</summary>
    public static string SpliceEveryPngWay(string pngPath, string outputPath, ExifSpec spec)
    {
        var png = File.ReadAllBytes(pngPath);
        var at = 8 + 12 + 13;
        var exif = Build(spec);
        using var stream = new MemoryStream();
        stream.Write(png.AsSpan(0, at));
        PngEncoder.WriteChunk(stream, "eXIf", exif);
        PngEncoder.WriteChunk(stream, "iTXt", [.. "XML:com.adobe.xmp\0\0\0\0\0"u8, .. XmpPacket()]);
        var raw = Encoding.ASCII.GetBytes($"\nexif\n{exif.Length,8}\n{Convert.ToHexStringLower(exif)}\n");
        using var deflated = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(deflated, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw);
        }

        PngEncoder.WriteChunk(stream, "zTXt", [.. "Raw profile type exif\0\0"u8, .. deflated.ToArray()]);
        stream.Write(png.AsSpan(at));
        File.WriteAllBytes(outputPath, stream.ToArray());
        return outputPath;
    }

    /// <summary>A lossy WebP (made by libvips, which only supplies the pixels) rewrapped in the extended format with an EXIF and an XMP chunk.</summary>
    public static string WrapWebp(string webpPath, string outputPath, ExifSpec spec, int width, int height)
    {
        var webp = File.ReadAllBytes(webpPath);
        var picture = webp.AsSpan(12).ToArray(); // the chunks after "RIFF" size "WEBP"
        byte flags = 0x0C; // EXIF (0x08) and XMP (0x04)
        if (picture.AsSpan(0, 4).SequenceEqual("VP8X"u8)) // libvips wrote the extended format already (alpha): keep its flags, drop its header
        {
            flags |= picture[8];
            picture = picture[18..];
        }

        using var pixels = new MemoryStream(); // only the picture chunks: libvips adds an EXIF chunk of its own (resolution), which would come first
        for (var i = 0; i + 8 <= picture.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(picture.AsSpan(i + 4));
            var length = 8 + size + (size & 1);
            if (Encoding.ASCII.GetString(picture, i, 4) is "VP8 " or "VP8L" or "ALPH")
            {
                pixels.Write(picture.AsSpan(i, length));
            }

            i += length;
        }

        picture = pixels.ToArray();
        using var body = new MemoryStream();
        body.Write("WEBP"u8);
        body.Write("VP8X"u8);
        body.Write([10, 0, 0, 0, flags, 0, 0, 0, .. U24(width - 1), .. U24(height - 1)]);
        body.Write(picture);
        WriteWebpChunk(body, "EXIF", Build(spec));
        WriteWebpChunk(body, "XMP ", XmpPacket());
        using var file = new MemoryStream();
        file.Write("RIFF"u8);
        file.Write(BitConverter.GetBytes((uint)body.Length));
        body.WriteTo(file);
        File.WriteAllBytes(outputPath, file.ToArray());
        return outputPath;
    }

    private static byte[] U24(int v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16)];

    private static void WriteWebpChunk(Stream stream, string type, byte[] body)
    {
        stream.Write(Encoding.ASCII.GetBytes(type));
        stream.Write(BitConverter.GetBytes((uint)body.Length));
        stream.Write(body);
        if (body.Length % 2 == 1)
        {
            stream.WriteByte(0);
        }
    }

    /// <summary>The chunk types of a PNG, in order.</summary>
    public static List<string> PngChunks(byte[] png)
    {
        List<string> types = [];
        for (var i = 8; i + 8 <= png.Length;)
        {
            types.Add(Encoding.ASCII.GetString(png, i + 4, 4));
            i += 12 + (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(i));
        }

        return types;
    }

    /// <summary>The chunk types of a WebP, in order.</summary>
    public static List<string> WebpChunks(byte[] webp)
    {
        List<string> types = [];
        for (var i = 12; i + 8 <= webp.Length;)
        {
            types.Add(Encoding.ASCII.GetString(webp, i, 4));
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(webp.AsSpan(i + 4));
            i += 8 + size + (size & 1);
        }

        return types;
    }

    /// <summary>The Orientation tag of the EXIF block of an Output (JPEG, PNG or WebP), or null when there is no block or no tag.</summary>
    public static int? OrientationOf(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (Path.GetExtension(path) == ".jpg")
        {
            return OrientationOfJpeg(bytes);
        }

        var at = Path.GetExtension(path) == ".png" ? FindChunk(bytes, "eXIf", 8, bigEndianSizes: true) : FindChunk(bytes, "EXIF", 12, bigEndianSizes: false);
        return at is { } found ? OrientationOfTiff(bytes[found.Start..(found.Start + found.Length)]) : null;
    }

    private static (int Start, int Length)? FindChunk(byte[] file, string type, int first, bool bigEndianSizes)
    {
        for (var i = first; i + 8 <= file.Length;)
        {
            var size = (int)(bigEndianSizes ? BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(i, 4)) : BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(i + 4)));
            var name = Encoding.ASCII.GetString(file, bigEndianSizes ? i + 4 : i, 4);
            var body = bigEndianSizes ? i + 8 : i + 8;
            if (name == type)
            {
                return (body, size);
            }

            i = bigEndianSizes ? i + 12 + size : i + 8 + size + (size & 1);
        }

        return null;
    }

    private static void WriteSegment(Stream stream, byte[] body)
    {
        stream.Write([0xFF, 0xE1, (byte)((body.Length + 2) >> 8), (byte)((body.Length + 2) & 0xFF)]);
        stream.Write(body);
    }

    /// <summary>An XMP packet that carries a position and a string only it holds.</summary>
    public static byte[] XmpPacket() => Encoding.UTF8.GetBytes(
        "<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
        + "<rdf:Description xmlns:exif=\"http://ns.adobe.com/exif/1.0/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" exif:GPSLatitude=\"44,7.40736N\" exif:GPSLongitude=\"11,22.64609E\">"
        + $"<dc:creator>{XmpSecret}</dc:creator></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>");

    /// <summary>The Orientation tag of the first EXIF block of a JPEG, or null when there is none.</summary>
    public static int? OrientationOfJpeg(byte[] jpeg)
    {
        for (var i = 2; i + 4 < jpeg.Length && jpeg[i] == 0xFF && jpeg[i + 1] != 0xDA;)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(i + 2));
            if (jpeg[i + 1] == 0xE1 && jpeg.AsSpan(i + 4, 6).SequenceEqual("Exif\0\0"u8))
            {
                return OrientationOfTiff(jpeg[(i + 10)..(i + 2 + length)]);
            }

            i += 2 + length;
        }

        return null;
    }

    private static int? OrientationOfTiff(byte[] tiff)
    {
        if (tiff.AsSpan().StartsWith("Exif\0\0"u8))
        {
            tiff = tiff[6..];
        }

        var big = tiff[0] == 'M';
        ushort U16(int at) => big ? BinaryPrimitives.ReadUInt16BigEndian(tiff.AsSpan(at)) : BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(at));
        var ifd = (int)(big ? BinaryPrimitives.ReadUInt32BigEndian(tiff.AsSpan(4)) : BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(4)));
        for (var n = 0; n < U16(ifd); n++)
        {
            var entry = ifd + 2 + (12 * n);
            if (U16(entry) == 0x0112)
            {
                return U16(entry + 8);
            }
        }

        return null;
    }
}
