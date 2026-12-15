using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Kalei.Tests.Images;

/// <summary>
/// A small RGB display profile that is not sRGB (the primaries of Adobe RGB, gamma 2.2), written byte by byte so that no licensed profile
/// is committed, the independent expectation of what converting it to sRGB gives, and the places a profile is spliced into (ticket 09b).
/// </summary>
internal static class IccSamples
{
    private static readonly double[][] s_adobe = [[0.60974, 0.20528, 0.14919], [0.31111, 0.62567, 0.06322], [0.01947, 0.06087, 0.74457]];
    private static readonly double[][] s_srgbD50 = [[0.4360747, 0.3850649, 0.1430804], [0.2225045, 0.7168786, 0.0606169], [0.0139322, 0.0971045, 0.7141733]];

    public static byte[] AdobeLike()
    {
        static byte[] S15(double v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, (int)Math.Round(v * 65536)); return b; }
        static byte[] U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
        static byte[] Xyz(double x, double y, double z) => [.. "XYZ \0\0\0\0"u8, .. S15(x), .. S15(y), .. S15(z)];
        static byte[] Pad(byte[] b) => [.. b, .. new byte[(4 - (b.Length % 4)) % 4]];

        var description = Encoding.ASCII.GetBytes("Kalei test profile\0");
        var tags = new List<(string Sig, byte[] Data)>
        {
            ("cprt", Pad([.. "text\0\0\0\0"u8, .. "Public domain\0"u8])),
            ("desc", Pad([.. "desc\0\0\0\0"u8, .. U32((uint)description.Length), .. description, .. new byte[4 + 4 + 2 + 1 + 67]])),
            ("wtpt", Xyz(0.9642, 1.0, 0.8249)),
            ("rXYZ", Xyz(s_adobe[0][0], s_adobe[1][0], s_adobe[2][0])),
            ("gXYZ", Xyz(s_adobe[0][1], s_adobe[1][1], s_adobe[2][1])),
            ("bXYZ", Xyz(s_adobe[0][2], s_adobe[1][2], s_adobe[2][2])),
        };
        var gamma = Pad([.. "curv\0\0\0\0"u8, .. U32(1), 0x02, 0x33]); // u8Fixed8 2.2
        var tableSize = 4 + (12 * (tags.Count + 3));
        var offset = 128 + tableSize;
        using var table = new MemoryStream();
        using var data = new MemoryStream();
        table.Write(U32((uint)(tags.Count + 3)));
        foreach (var (sig, bytes) in tags)
        {
            table.Write(Encoding.ASCII.GetBytes(sig));
            table.Write(U32((uint)(offset + data.Length)));
            table.Write(U32((uint)bytes.Length));
            data.Write(bytes);
        }

        foreach (var sig in new[] { "rTRC", "gTRC", "bTRC" })
        {
            table.Write(Encoding.ASCII.GetBytes(sig));
            table.Write(U32((uint)(offset + data.Length))); // the three tags share one curve
            table.Write(U32((uint)gamma.Length));
        }

        data.Write(gamma);
        var header = new byte[128];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)(offset + data.Length));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), 0x02100000);
        "mntrRGB XYZ "u8.CopyTo(header.AsSpan(12));
        new byte[] { 0x07, 0xE8, 0, 1, 0, 1, 0, 0, 0, 0, 0, 0 }.CopyTo(header, 24); // 2024-01-01 00:00:00
        "acsp"u8.CopyTo(header.AsSpan(36));
        S15(0.9642).CopyTo(header, 68);
        S15(1.0).CopyTo(header, 72);
        S15(0.8249).CopyTo(header, 76);
        return [.. header, .. table.ToArray(), .. data.ToArray()];
    }

    /// <summary>What the colour (r, g, b) of a picture tagged with <see cref="AdobeLike"/> looks like in sRGB: matrix and gamma maths, no libvips and no lcms.</summary>
    public static (int R, int G, int B) ToSrgb(int r, int g, int b)
    {
        var linear = new[] { r, g, b }.Select(v => Math.Pow(v / 255.0, 2.2)).ToArray();
        var xyz = Multiply(s_adobe, linear);
        var rgb = Multiply(Invert(s_srgbD50), xyz).Select(v => Math.Clamp(v, 0, 1)).Select(v => v <= 0.0031308 ? 12.92 * v : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055).ToArray();
        return ((int)Math.Round(rgb[0] * 255), (int)Math.Round(rgb[1] * 255), (int)Math.Round(rgb[2] * 255));
    }

    private static double[] Multiply(double[][] m, double[] v) => [.. m.Select(row => row.Zip(v, (a, b) => a * b).Sum())];

    private static double[][] Invert(double[][] m)
    {
        double a = m[0][0], b = m[0][1], c = m[0][2], d = m[1][0], e = m[1][1], f = m[1][2], g = m[2][0], h = m[2][1], i = m[2][2];
        var det = (a * ((e * i) - (f * h))) - (b * ((d * i) - (f * g))) + (c * ((d * h) - (e * g)));
        return
        [
            [((e * i) - (f * h)) / det, ((c * h) - (b * i)) / det, ((b * f) - (c * e)) / det],
            [((f * g) - (d * i)) / det, ((a * i) - (c * g)) / det, ((c * d) - (a * f)) / det],
            [((d * h) - (e * g)) / det, ((b * g) - (a * h)) / det, ((a * e) - (b * d)) / det],
        ];
    }

    /// <summary>The JPEG with its profile in an APP2 "ICC_PROFILE" segment, put after the JFIF header.</summary>
    public static string SpliceIntoJpeg(string jpegPath, string outputPath, byte[] profile)
    {
        var jpeg = File.ReadAllBytes(jpegPath);
        var at = jpeg[2] == 0xFF && jpeg[3] == 0xE0 ? 4 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4)) : 2;
        byte[] body = [.. "ICC_PROFILE\0"u8, 1, 1, .. profile];
        byte[] segment = [0xFF, 0xE2, (byte)((body.Length + 2) >> 8), (byte)((body.Length + 2) & 0xFF), .. body];
        File.WriteAllBytes(outputPath, [.. jpeg.AsSpan(0, at), .. segment, .. jpeg.AsSpan(at)]);
        return outputPath;
    }

    /// <summary>The PNG with an <c>iCCP</c> chunk after the header.</summary>
    public static string SpliceIntoPng(string pngPath, string outputPath, byte[] profile)
    {
        var png = File.ReadAllBytes(pngPath);
        var at = 8 + 12 + 13;
        using var deflated = new MemoryStream();
        using (var z = new ZLibStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(profile);
        }

        using var stream = new MemoryStream();
        stream.Write(png.AsSpan(0, at));
        PngEncoder.WriteChunk(stream, "iCCP", [.. "profile\0\0"u8, .. deflated.ToArray()]);
        stream.Write(png.AsSpan(at));
        File.WriteAllBytes(outputPath, stream.ToArray());
        return outputPath;
    }

    /// <summary>The profile of a PNG (inflated from its <c>iCCP</c> chunk), or null.</summary>
    public static byte[]? ProfileOfPng(byte[] png)
    {
        for (var i = 8; i + 8 <= png.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(i));
            if (Encoding.ASCII.GetString(png, i + 4, 4) == "iCCP")
            {
                var body = png.AsSpan(i + 8, size);
                var nameEnd = body.IndexOf((byte)0);
                using var inflated = new MemoryStream();
                using var z = new ZLibStream(new MemoryStream(body[(nameEnd + 2)..].ToArray()), CompressionMode.Decompress);
                z.CopyTo(inflated);
                return inflated.ToArray();
            }

            i += 12 + size;
        }

        return null;
    }
}
