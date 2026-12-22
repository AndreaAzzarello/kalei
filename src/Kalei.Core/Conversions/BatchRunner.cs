using Kalei.Donut;

namespace Kalei.Core.Conversions;

/// <summary>The Conversions of a Batch (architecture, "Queue").</summary>
public sealed class BatchRunner
{
    /// <summary>The targets of the Batch: the Format rule (ticket 11) on the files that can be converted. Empty: they have no format in common.</summary>
    public static IReadOnlyList<string> Offer(IReadOnlyList<BatchItem> items)
    {
        var files = items.Where(i => i.Skip is null).Select(i => new FileFormats(i.Format!, i.Targets)).ToList();
        return files.Count == 0 ? [] : FormatRule.For(files, TargetFormats.FaceOrder).Formats;
    }
}
