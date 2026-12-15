using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kalei.Core.Modules;

/// <summary>
/// The one check of Option values against a manifest pair (docs/module-manifest.md, "Options type system"). The Core runs it before
/// a Worker starts and the Worker runs it again on what it receives: neither trusts the other.
/// </summary>
public static class OptionValidator
{
    /// <summary>
    /// The values to use for <paramref name="from"/> to <paramref name="to"/>: the given ones, plus the manifest default of every Option of
    /// the pair that was not given. An Option with no default and no value is left out ("not set"). Null if the pair is not offered, a key
    /// does not belong to it, or a value breaks its definition.
    /// </summary>
    public static Dictionary<string, JsonElement>? Resolve(ModuleManifest manifest, string from, string to, IReadOnlyDictionary<string, JsonElement> values)
    {
        if (manifest.Pairs.FirstOrDefault(p => p.From == from && p.To == to) is not { } pair)
        {
            return null;
        }

        foreach (var (key, value) in values)
        {
            if (!pair.Options.Contains(key) || !manifest.Options.TryGetValue(key, out var definition) || !IsValid(definition, value))
            {
                return null;
            }
        }

        var resolved = new Dictionary<string, JsonElement>(values);
        foreach (var key in pair.Options)
        {
            if (!resolved.ContainsKey(key) && manifest.Options[key].Default is { ValueKind: not JsonValueKind.Null } fallback)
            {
                resolved[key] = fallback;
            }
        }

        return resolved;
    }

    private static bool IsValid(OptionDefinition o, JsonElement value) => o.Type switch
    {
        "bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n >= o.Min && n <= o.Max,
        "enum" => value.ValueKind == JsonValueKind.String && o.Values!.Any(v => v.Value == value.GetString()),
        _ => value.ValueKind == JsonValueKind.String && value.GetString() is { } text && text.Length <= o.MaxLength && Matches(o.Pattern!, text),
    };

    private static bool Matches(string pattern, string text)
    {
        try
        {
            return Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (RegexMatchTimeoutException)
        {
            return false; // a pattern that does not finish does not match
        }
    }
}
