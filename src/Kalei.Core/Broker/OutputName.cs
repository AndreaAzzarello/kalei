namespace Kalei.Core.Broker;

/// <summary>
/// Safe Output names (S4): the name never leaves the Output folder, never ends in a dot or space, never is a device name,
/// and the extension comes from the target Format and never from the Source.
/// </summary>
public static class OutputName
{
    /// <summary>Longest stem: with " (9999)" and the longest extension the name stays under the 255-character limit of a name.</summary>
    private const int MaxStem = 200;

    private const int MaxExtension = 8;

    private const string DefaultStem = "output";

    private static readonly string[] s_reserved = ["CON", "PRN", "AUX", "NUL"];

    /// <summary>The readable part of the Source's name, made safe. Only the last path segment is used.</summary>
    public static string Stem(string sourceName)
    {
        var name = sourceName.AsSpan();
        var cut = name.LastIndexOfAny('/', '\\');
        if (cut >= 0)
        {
            name = name[(cut + 1)..];
        }

        var dot = name.LastIndexOf('.');
        var stem = (dot > 0 ? name[..dot] : name).ToString();

        stem = string.Create(stem.Length, stem, static (span, s) =>
        {
            for (var i = 0; i < s.Length; i++)
            {
                span[i] = s[i] < ' ' || "<>:\"/\\|?*".Contains(s[i], StringComparison.Ordinal) ? '_' : s[i];
            }
        });

        if (stem.Length > MaxStem)
        {
            var length = char.IsHighSurrogate(stem[MaxStem - 1]) ? MaxStem - 1 : MaxStem;
            stem = stem[..length];
        }

        stem = stem.TrimEnd('.', ' ');
        if (stem.Length == 0)
        {
            return DefaultStem;
        }

        return IsReserved(stem) ? "_" + stem : stem;
    }

    /// <summary>Candidate number <paramref name="n"/>: <c>stem.ext</c> for 0, then <c>stem (1).ext</c>, <c>stem (2).ext</c> and so on.</summary>
    public static string Candidate(string stem, string extension, int n)
    {
        if (extension.Length is 0 or > MaxExtension || !extension.All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')))
        {
            throw new ArgumentException("The extension is a Format id: 1 to 8 lower-case letters or digits.", nameof(extension));
        }

        return n == 0 ? $"{stem}.{extension}" : $"{stem} ({n}).{extension}";
    }

    // Windows treats CON, CON.txt and "CON " alike, and the superscript digits count as digits for COM and LPT.
    private static bool IsReserved(string stem)
    {
        var dot = stem.IndexOf('.', StringComparison.Ordinal);
        var head = (dot < 0 ? stem : stem[..dot]).TrimEnd(' ');
        if (head.Length == 3)
        {
            return s_reserved.Any(r => head.Equals(r, StringComparison.OrdinalIgnoreCase));
        }

        return head.Length == 4
            && (head.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || head.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && head[3] is (>= '0' and <= '9') or '¹' or '²' or '³';
    }
}
