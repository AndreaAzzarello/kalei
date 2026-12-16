using Kalei.Core.Modules;

namespace Kalei.Core.Conversions;

/// <summary>The target list of the main window (spec "Preselected target", design brief "Donut faces"): what the manifests allow, most common first.</summary>
public static class TargetFormats
{
    /// <summary>The order of the Donut faces of the brief; a Format not listed goes last. Each Module ticket adds its Formats.</summary>
    public static readonly string[] FaceOrder = ["webp", "png", "jpg", "avif", "gif", "tiff", "bmp", "ico"];

    /// <summary>The most common target per Source Format. Each Module ticket adds its own rows.</summary>
    private static readonly Dictionary<string, string> Common = new(StringComparer.Ordinal)
    {
        ["png"] = "webp",
        ["jpg"] = "webp",
        ["gif"] = "webp",
        ["bmp"] = "webp",
        ["tiff"] = "webp",
        ["ico"] = "webp",
        ["avif"] = "webp",
        ["webp"] = "png",
        ["heic"] = "jpg",
    };

    /// <summary>Every Format a file of <paramref name="from"/> can become, from the pairs of the manifests (so the Source Format is out, except where a manifest says otherwise, as TXT to TXT).</summary>
    public static IReadOnlyList<string> For(ModuleCatalog catalog, string from) =>
        [.. catalog.Manifests.SelectMany(m => m.Pairs).Where(p => p.From == from).Select(p => p.To).Distinct(StringComparer.Ordinal)
            .OrderBy(t => Rank(t)).ThenBy(t => t, StringComparer.Ordinal)];

    /// <summary>The target selected when the file is dropped: the common one if it is offered, otherwise the first of the list, null if there is none.</summary>
    public static string? Preselected(ModuleCatalog catalog, string from)
    {
        var targets = For(catalog, from);
        return Common.TryGetValue(from, out var common) && targets.Contains(common) ? common : (targets.Count > 0 ? targets[0] : null);
    }

    private static int Rank(string format)
    {
        var i = Array.IndexOf(FaceOrder, format);
        return i < 0 ? int.MaxValue : i;
    }
}
