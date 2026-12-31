using System.Security;
using Kalei.Core.Detection;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;

namespace Kalei.Core.Conversions;

/// <summary>Why a file of a Batch is not converted (spec, "Skipped reasons"). One per file.</summary>
public enum SkipReason
{
    Unsupported,
    OverLimit,
    HiddenOrSystem,

    /// <summary>A symbolic link or junction found inside a folder.</summary>
    Link,

    /// <summary>A folder below the depth limit (E_DEPTH).</summary>
    TooDeep,

    AlreadyInFormat,
    Unreadable,
    ClashDeclined,
}

/// <summary>
/// One row of a Batch: a file, or a folder that was not walked. The path and the names are for the user to read and never reach a log (S10).
/// </summary>
public sealed record BatchItem
{
    public required string Path { get; init; }

    /// <summary>Where the file sits below the dropped folder, that folder's name included: what is recreated inside a chosen Output folder. Empty for a file dropped by itself.</summary>
    public string Subfolder { get; init; } = "";

    public string? Format { get; init; }

    /// <summary>The Category of the header ("other" when the header was not read): the window's accent.</summary>
    public string Category { get; init; } = "other";

    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>Null if the file can be converted, as far as its header says.</summary>
    public SkipReason? Skip { get; init; }
}

/// <summary>The rows of a Batch, or <see cref="ErrorCode.Count"/> and no row: above the limit nothing starts.</summary>
public sealed record BatchScan(IReadOnlyList<BatchItem> Items, ErrorCode? Error = null);

/// <summary>
/// Turns the dropped files and folders into the rows of a Batch: headers only (S3), no Worker, nothing written. What the user dropped is taken as it is,
/// even hidden or a link; inside a folder, links and junctions are not followed and hidden and system entries are skipped (ticket 14a).
/// </summary>
public static class BatchScanner
{
    // The defaults would leave out hidden, system and denied entries without a word: every one of them needs its row.
    private static readonly EnumerationOptions s_everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>Blocking file reads: call it off the UI thread.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static BatchScan Scan(IReadOnlyList<string> paths, ModuleCatalog catalog, ConversionLimits limits, CancellationToken cancellationToken)
    {
        var walk = new Walk(catalog, limits, cancellationToken);
        var folders = new List<string>();

        // Files first: a file dropped by itself wins over the same file found in a dropped folder.
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (walk.TooMany)
            {
                break; // no header is read past the limit
            }

            string full;
            try
            {
                full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
            {
                walk.Add(path, new BatchItem { Path = path, Skip = SkipReason.Unreadable });
                continue;
            }

            if (Directory.Exists(full))
            {
                folders.Add(full);
            }
            else
            {
                walk.File(full, full, "", skip: null);
            }
        }

        walk.Dropped.UnionWith(folders);
        foreach (var folder in folders)
        {
            var key = folder;
            try
            {
                key = new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? folder;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a broken or denied link: listing it fails below and says so
            }

            walk.Folder(folder, key, Path.GetFileName(folder), depth: 0); // a drive root has no name, so nothing wraps its content
        }

        return walk.TooMany ? new BatchScan([], ErrorCode.Count) : new BatchScan(walk.Items);
    }

    private sealed class Walk(ModuleCatalog catalog, ConversionLimits limits, CancellationToken cancellationToken)
    {
        // shortcut: paths compare without case, as NTFS does; two names that differ only by case (a folder made case-sensitive, or Linux later) count as one file.
        private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
        private readonly int _maxFiles = Math.Min(limits.MaxBatchFiles, ConversionLimits.HardMaxBatchFiles);
        private readonly int _maxDepth = Math.Min(limits.MaxFolderDepth, ConversionLimits.HardMaxFolderDepth);

        public List<BatchItem> Items { get; } = [];

        /// <summary>The folders dropped by hand: found inside another one they get no skip row, because they are walked anyway.</summary>
        public HashSet<string> Dropped { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool TooMany { get; private set; }

        public void Add(string key, BatchItem item)
        {
            if (TooMany || !_seen.Add(key))
            {
                return;
            }

            Items.Add(item);
            TooMany = Items.Count > _maxFiles;
        }

        public void Folder(string path, string key, string subfolder, int depth)
        {
            try
            {
                foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*", s_everything))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (TooMany)
                    {
                        return;
                    }

                    Entry(entry, Path.Combine(key, entry.Name), subfolder, depth);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
            {
                Add(key, new BatchItem { Path = path, Subfolder = subfolder, Skip = SkipReason.Unreadable });
            }
        }

        private void Entry(FileSystemInfo entry, string key, string subfolder, int depth)
        {
            SkipReason? skip;
            try
            {
                // Not every reparse point is a link (a file kept in the cloud is one too): only those that point somewhere else are.
                skip = entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget is not null ? SkipReason.Link
                    : (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 ? SkipReason.HiddenOrSystem
                    : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skip = SkipReason.Unreadable;
            }

            if (entry is not DirectoryInfo)
            {
                File(entry.FullName, key, subfolder, skip);
                return;
            }

            skip ??= depth >= _maxDepth ? SkipReason.TooDeep : null;
            if (skip is null)
            {
                Folder(entry.FullName, key, Path.Combine(subfolder, entry.Name), depth + 1);
            }
            else if (!Dropped.Contains(entry.FullName))
            {
                Add(key, new BatchItem { Path = entry.FullName, Subfolder = subfolder, Skip = skip });
            }
        }

        public void File(string path, string key, string subfolder, SkipReason? skip)
        {
            if (_seen.Contains(key))
            {
                return; // no second read of the same header
            }

            var item = new BatchItem { Path = path, Subfolder = subfolder, Skip = skip };
            Add(key, skip is null ? Inspect(item) : item);
        }

        private BatchItem Inspect(BatchItem item)
        {
            DetectionResult detected;
            long length;
            try
            {
                (detected, length) = FileInspector.ReadHeader(item.Path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                return item with { Skip = SkipReason.Unreadable };
            }

            var extension = Path.GetExtension(item.Path);
            var shortcut = extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".url", StringComparison.OrdinalIgnoreCase);

            // A Format that only ever is a target has no pair from it, but is still "already in this format" when the Batch goes to it.
            if (shortcut || detected.Format is not { } format || !catalog.Manifests.SelectMany(m => m.Pairs).Any(p => p.From == format || p.To == format))
            {
                return item with { Skip = SkipReason.Unsupported };
            }

            item = item with { Format = format, Category = detected.Category, Targets = TargetFormats.For(catalog, format) };
            return length > Math.Min(limits.MaxImageBytes, ConversionLimits.HardMaxImageBytes) ? item with { Skip = SkipReason.OverLimit } : item;
        }
    }
}
