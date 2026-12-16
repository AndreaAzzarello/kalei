namespace Kalei.Donut;

/// <summary>
/// One file as the rule sees it: its Source Format and every Format it can be converted to (from the manifests, so the Source is not in the list
/// unless a pair says so, as TXT to TXT). Ids are the canonical lower-case ones of the manifests and are compared as they come (ordinal).
/// </summary>
public sealed record FileFormats(string Source, IReadOnlyList<string> Targets);

/// <summary>The Formats offered for a set of files. An empty list is the "split the Batch" result: nothing can be chosen for all of them.</summary>
public sealed record FormatOffer(IReadOnlyList<string> Formats)
{
    public bool SplitBatch => Formats.Count == 0;
}

/// <summary>
/// The Format rule of a Batch (spec "Conversion and Batch behaviour"). For a Format F every file is one of three things: it converts to F
/// (F is among its targets), it is already in F (its Source is F and F is not among its targets: skipped), or F is not valid for the set.
/// F is offered when no file makes it invalid and at least one file converts. Callers pass only files that can be converted at all:
/// the other skip reasons (unsupported, over a limit, hidden, link, unreadable) are decided before, by the Batch.
/// Files are named by their position in the list, never by path or name.
/// </summary>
public static class FormatRule
{
    /// <summary>The Formats valid for every file, in the order of <paramref name="faceOrder"/> (Formats it does not list go last, ordinal).</summary>
    /// <exception cref="ArgumentException">There is no file, or an id is empty or repeated (in a file's targets or in the face order).</exception>
    public static FormatOffer For(IReadOnlyList<FileFormats> files, IReadOnlyList<string> faceOrder)
    {
        Validate(files);
        ArgumentNullException.ThrowIfNull(faceOrder);
        FormatIds.RequireDistinct(faceOrder, nameof(faceOrder));

        var converts = new Dictionary<string, int>(StringComparer.Ordinal);
        var already = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var listsItsSource = false;
            foreach (var target in file.Targets)
            {
                converts[target] = converts.GetValueOrDefault(target) + 1;
                listsItsSource |= string.Equals(target, file.Source, StringComparison.Ordinal);
            }

            if (!listsItsSource)
            {
                already[file.Source] = already.GetValueOrDefault(file.Source) + 1;
            }
        }

        var rank = new Dictionary<string, int>(faceOrder.Count, StringComparer.Ordinal);
        for (var i = 0; i < faceOrder.Count; i++)
        {
            rank[faceOrder[i]] = i;
        }

        var offered = converts
            .Where(c => c.Value + already.GetValueOrDefault(c.Key) == files.Count)
            .Select(c => c.Key)
            .OrderBy(f => rank.GetValueOrDefault(f, int.MaxValue))
            .ThenBy(f => f, StringComparer.Ordinal)
            .ToList();
        return new FormatOffer(offered);
    }

    /// <summary>The positions of the files already in <paramref name="chosen"/>, to be listed as skipped ("already in this format").</summary>
    /// <exception cref="ArgumentException">The Format is not one <see cref="For"/> offers for these files.</exception>
    public static IReadOnlyList<int> Skipped(IReadOnlyList<FileFormats> files, string chosen)
    {
        Validate(files);
        ArgumentException.ThrowIfNullOrEmpty(chosen);

        var skipped = new List<int>();
        for (var i = 0; i < files.Count; i++)
        {
            if (files[i].Targets.Contains(chosen, StringComparer.Ordinal))
            {
                continue;
            }

            if (!string.Equals(files[i].Source, chosen, StringComparison.Ordinal))
            {
                throw new ArgumentException("The Format is not valid for every file.", nameof(chosen));
            }

            skipped.Add(i);
        }

        if (skipped.Count == files.Count)
        {
            throw new ArgumentException("The Format would leave no file to convert.", nameof(chosen));
        }

        return skipped;
    }

    private static void Validate(IReadOnlyList<FileFormats> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("There is no file.", nameof(files));
        }

        foreach (var file in files)
        {
            ArgumentNullException.ThrowIfNull(file);
            ArgumentException.ThrowIfNullOrEmpty(file.Source, nameof(files));
            ArgumentNullException.ThrowIfNull(file.Targets);
            FormatIds.RequireDistinct(file.Targets, nameof(files));
        }
    }
}
