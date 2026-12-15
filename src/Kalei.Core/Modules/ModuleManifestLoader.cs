using System.Text.Json;
using System.Text.RegularExpressions;
using Kalei.Core.Ipc;

namespace Kalei.Core.Modules;

/// <summary>
/// Reads and checks a <c>module.json</c>: the one loader for built-in and Optional modules (docs/module-manifest.md, S8).
/// Anything it does not understand is refused; nothing in a manifest can set a limit.
/// </summary>
public static partial class ModuleManifestLoader
{
    /// <summary>A real manifest is a few KB; this stops a hostile one from using memory.</summary>
    public const int MaxBytes = 256 * 1024;

    private static readonly string[] s_categories = ["image", "audio", "video", "document", "spreadsheet", "archive", "other"];

    private static readonly JsonDocumentOptions s_document = new() { MaxDepth = 8 };

    [GeneratedRegex("^[a-z0-9]{1,16}$")]
    private static partial Regex FormatId();

    public static ModuleManifest Load(Stream stream)
    {
        using var buffer = new MemoryStream();
        try
        {
            stream.CopyTo(buffer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ManifestException("unreadable");
        }

        return Parse(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, int.MaxValue)));
    }

    public static ModuleManifest Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length is 0 or > MaxBytes)
        {
            throw new ManifestException("size");
        }

        ModuleManifest? manifest;
        try
        {
            // Duplicate keys: the typed pass keeps the last one silently, so a document that repeats a key is refused here.
            using (var document = JsonDocument.Parse(json.ToArray(), s_document))
            {
                NoDuplicateKeys(document.RootElement);
            }

            manifest = JsonSerializer.Deserialize(json, ManifestJsonContext.Default.ModuleManifest);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new ManifestException("syntax");
        }

        if (manifest is null)
        {
            throw new ManifestException("syntax");
        }

        Validate(manifest);
        return manifest;
    }

    private static void NoDuplicateKeys(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!seen.Add(property.Name))
                    {
                        throw new ManifestException("duplicate key");
                    }

                    NoDuplicateKeys(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    NoDuplicateKeys(item);
                }

                break;
        }
    }

    private static void Validate(ModuleManifest m)
    {
        Rule(m.Protocol == IpcLimits.ProtocolVersion, "protocol");
        Rule(MessageValidator.ModuleId().IsMatch(m.Id), "id");
        Rule(m.Version.Length <= 32 && MessageValidator.Semver().IsMatch(m.Version), "version");
        Rule(MessageValidator.WorkerId().IsMatch(m.Worker), "worker");
        Rule(m.Formats.Count > 0, "formats");

        foreach (var (id, format) in m.Formats)
        {
            Rule(FormatId().IsMatch(id), "format id");
            Rule(s_categories.Contains(format.Category), "category");
        }

        foreach (var (key, option) in m.Options)
        {
            Rule(MessageValidator.OptionKey().IsMatch(key), "option key");
            ValidateOption(option);
        }

        var seenPairs = new HashSet<(string, string)>();
        foreach (var pair in m.Pairs)
        {
            Rule(m.Formats.TryGetValue(pair.From, out var from) && from.Read, "pair source");
            Rule(m.Formats.TryGetValue(pair.To, out var to) && to.Write, "pair target");
            Rule(seenPairs.Add((pair.From, pair.To)), "pair twice");
            Rule(pair.Options.Count == pair.Options.Distinct(StringComparer.Ordinal).Count() && pair.Options.All(m.Options.ContainsKey), "pair option");
        }
    }

    private static void ValidateOption(OptionDefinition o)
    {
        Rule(o.Label.Length > 0, "option label");
        var expectedControls = o.Type switch
        {
            "bool" => new[] { "toggle" },
            "int" => ["slider", "number"],
            "enum" => ["dropdown"],
            "string" => ["text"],
            _ => throw new ManifestException("option type"),
        };
        Rule(expectedControls.Contains(o.Control), "option control");

        var d = o.Default is { ValueKind: not JsonValueKind.Null } value ? value : (JsonElement?)null;
        switch (o.Type)
        {
            case "bool":
                Rule(o.Min is null && o.Max is null && o.Values is null && o.Pattern is null && o.MaxLength is null, "bool fields");
                Rule(d is null or { ValueKind: JsonValueKind.True or JsonValueKind.False }, "bool default");
                break;
            case "int":
                Rule(o.Min is { } min && o.Max is { } max && min <= max, "int range");
                Rule(o.Values is null && o.Pattern is null && o.MaxLength is null, "int fields");
                Rule(d is null || (d.Value.ValueKind == JsonValueKind.Number && d.Value.TryGetInt32(out var n) && n >= o.Min && n <= o.Max), "int default");
                break;
            case "enum":
                Rule(o.Values is { Count: > 0 }, "enum values");
                var values = o.Values!;
                Rule(o.Min is null && o.Max is null && o.Pattern is null && o.MaxLength is null, "enum fields");
                Rule(values.All(v => v.Value.Length > 0 && v.Label.Length > 0) && values.Select(v => v.Value).Distinct(StringComparer.Ordinal).Count() == values.Count, "enum value");
                Rule(d is null || (d.Value.ValueKind == JsonValueKind.String && values.Any(v => v.Value == d.Value.GetString())), "enum default");
                break;
            default: // string
                Rule(o.Min is null && o.Max is null && o.Values is null, "string fields");
                Rule(o.MaxLength is > 0 and <= 256 && !string.IsNullOrEmpty(o.Pattern), "string limits"); // the IPC caps a Convert frame
                Regex pattern;
                try
                {
                    pattern = new Regex(o.Pattern!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
                }
                catch (ArgumentException)
                {
                    throw new ManifestException("string pattern");
                }

                Rule(d is null || (d.Value.ValueKind == JsonValueKind.String && d.Value.GetString() is { } s && s.Length <= o.MaxLength && IsMatch(pattern, s)), "string default");
                break;
        }
    }

    private static bool IsMatch(Regex pattern, string text)
    {
        try
        {
            return pattern.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static void Rule(bool ok, string rule)
    {
        if (!ok)
        {
            throw new ManifestException(rule);
        }
    }
}
