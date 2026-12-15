using System.Text.Json;

namespace Kalei.Core.Modules;

/// <summary>A <c>module.json</c> (docs/module-manifest.md). It never holds limits: a field that is not listed here makes the manifest invalid (S8).</summary>
public sealed record ModuleManifest
{
    public required string Id { get; init; }

    public required string Version { get; init; }

    public required int Protocol { get; init; }

    public required string Worker { get; init; }

    public required Dictionary<string, FormatEntry> Formats { get; init; }

    public required List<PairEntry> Pairs { get; init; }

    public required Dictionary<string, OptionDefinition> Options { get; init; }
}

public sealed record FormatEntry
{
    public required string Category { get; init; }

    public required bool Read { get; init; }

    public required bool Write { get; init; }
}

public sealed record PairEntry
{
    public required string From { get; init; }

    public required string To { get; init; }

    public required List<string> Options { get; init; }
}

public sealed record EnumValue
{
    public required string Value { get; init; }

    public required string Label { get; init; }
}

/// <summary>One Option of the Advanced panel. <see cref="Type"/> is bool, int, enum or string; the fields that belong to the other types stay null.</summary>
public sealed record OptionDefinition
{
    public required string Type { get; init; }

    public required string Control { get; init; }

    public required string Label { get; init; }

    /// <summary>Null (JSON <c>null</c> or absent) means "not set".</summary>
    public JsonElement? Default { get; init; }

    public int? Min { get; init; }

    public int? Max { get; init; }

    public List<EnumValue>? Values { get; init; }

    public string? Pattern { get; init; }

    public int? MaxLength { get; init; }
}
