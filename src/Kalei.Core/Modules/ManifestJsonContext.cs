using System.Text.Json.Serialization;

namespace Kalei.Core.Modules;

/// <summary>Source-generated metadata for the manifest: unknown members refused, nulls refused for non-nullable members.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ModuleManifest))]
internal sealed partial class ManifestJsonContext : JsonSerializerContext;
