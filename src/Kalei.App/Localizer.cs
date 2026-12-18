using System.Globalization;

namespace Kalei.App;

/// <summary>
/// English and Italian text by key (settings.md, "Localisation"). The text lives in <c>Strings/en.txt</c> and <c>it.txt</c>, embedded in the
/// App and read once at start; nothing is found by reflection over names, so trimming cannot remove a string. A missing key shows
/// the key itself, and a test fails if the two languages differ.
/// </summary>
public sealed class Localizer
{
    private readonly IReadOnlyDictionary<string, string> _texts;

    /// <param name="language">A culture name such as <c>it-IT</c> or <c>en</c>: Italian gets Italian, everything else English.</param>
    public Localizer(string language)
    {
        var italian = language.StartsWith("it", StringComparison.OrdinalIgnoreCase);
        _texts = Load(italian ? "it" : "en");
        Culture = italian ? CultureInfo.GetCultureInfo("it-IT") : CultureInfo.GetCultureInfo("en-US");
    }

    /// <summary>The label of a Format id, the same everywhere (card, list, Donut). Upper case because the embedded font subset has only capitals (design brief).</summary>
    public static string FormatName(string id) => id.ToUpperInvariant();

    /// <summary>For numbers, dates and sizes (they follow the language).</summary>
    public CultureInfo Culture { get; }

    public string this[string key] => _texts.TryGetValue(key, out var text) ? text : key;

    public string Format(string key, params object[] places) => string.Format(Culture, this[key], places);

    /// <summary>A file size in B, KB, MB or GB with one decimal from KB up, in the decimal mark of the language.</summary>
    public string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? string.Create(Culture, $"{bytes} B") : string.Create(Culture, $"{value:0.#} {units[unit]}");
    }

    /// <summary>The texts of one language, "en" or "it".</summary>
    public static IReadOnlyDictionary<string, string> Load(string language)
    {
        using var stream = typeof(Localizer).Assembly.GetManifestResourceStream($"Kalei.App.Strings.{language}.txt")
            ?? throw new InvalidOperationException("The strings of the language are missing from the App.");
        using var reader = new StreamReader(stream);
        Dictionary<string, string> texts = new(StringComparer.Ordinal);
        for (var line = reader.ReadLine(); line is not null; line = reader.ReadLine())
        {
            var split = line.IndexOf('=', StringComparison.Ordinal);
            if (line.StartsWith('#') || split <= 0)
            {
                continue;
            }

            texts.Add(line[..split], line[(split + 1)..]);
        }

        return texts;
    }
}
