using System.Text;
using Kalei.Core.Platform;

namespace Kalei.Core.Broker;

/// <summary>
/// The list of Output files being written (S7, W16). One small file per Conversion in Kalei's data folder, named
/// <c>&lt;guid&gt;.entry</c>, holding the Output folder, kept open with no sharing for as long as the Conversion runs.
/// A crash closes it and leaves it behind; the next start deletes the one temporary file each such entry names. An entry
/// that cannot be opened belongs to a Kalei that is still running and is skipped.
/// </summary>
public sealed class ConversionJournal(string folder)
{
    private const string EntryExtension = ".entry";

    /// <summary>The journal of this installation: the one place that says where it lives (<c>DataFolder</c>/journal).</summary>
    public static ConversionJournal In(IPlatformPaths paths) => new(Path.Combine(paths.DataFolder, "journal"));

    /// <summary>The reserved temporary name of one Conversion's Output file, in its Output folder.</summary>
    public static string TempName(Guid id) => $".kalei-{id:N}.tmp";

    /// <summary>Records the Conversion before its temporary file exists, so that a crash never leaves a file the journal does not know.</summary>
    public JournalEntry Begin(string outputFolder, Guid id)
    {
        Directory.CreateDirectory(folder);
        var path = EntryPath(id);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.WriteThrough);
        try
        {
            stream.Write(Encoding.UTF8.GetBytes(Path.GetFullPath(outputFolder)));
            stream.Flush(flushToDisk: true);
        }
        catch
        {
            stream.Dispose();
            File.Delete(path);
            throw;
        }

        return new JournalEntry(stream, path);
    }

    /// <summary>Deletes the temporary files that crashed Conversions left; returns how many it removed.</summary>
    public int Recover()
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var removed = 0;
        try
        {
            foreach (var entry in Directory.EnumerateFiles(folder, "*" + EntryExtension))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(entry), "N", out var id) || !TryRecover(entry, id, out var wasRemoved))
                {
                    continue;
                }

                removed += wasRemoved ? 1 : 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The journal folder cannot be read now: leave it for the next start. The message would hold a path (S10).
        }

        return removed;
    }

    private string EntryPath(Guid id) => Path.Combine(folder, id.ToString("N") + EntryExtension);

    // False: leave the entry for a later start (held by a live Kalei, or the file could not be removed now).
    private static bool TryRecover(string entry, Guid id, out bool removed)
    {
        removed = false;
        string outputFolder;
        try
        {
            using var held = new FileStream(entry, FileMode.Open, FileAccess.Read, FileShare.None);
            using var reader = new StreamReader(held, Encoding.UTF8);
            outputFolder = reader.ReadToEnd();
            if (Path.IsPathFullyQualified(outputFolder))
            {
                // A folder that is not there may be a stick pulled out or a share that cannot be reached: the partial file can still be on it.
                // Keep the entry for a later start; deleting it now would leave that file for good.
                if (!Directory.Exists(outputFolder))
                {
                    return false;
                }

                // Exactly one name, built from the guid of the entry: no wildcard, nothing recursive.
                if (!TryDelete(Path.Combine(outputFolder, TempName(id)), out removed))
                {
                    return false;
                }
            }
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        TryDeleteEntry(entry);
        return true;
    }

    /// <summary>
    /// A leftover entry is harmless (the next start finds no temporary file and removes it), so failing to remove one must never
    /// stop a recovery or turn a finished Conversion into an error.
    /// </summary>
    internal static void TryDeleteEntry(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    // A file or a link is deleted (a link is deleted, never followed); a real folder is not ours and is left.
    internal static bool TryDelete(string path, out bool removed)
    {
        removed = false;
        try
        {
            var attributes = File.GetAttributes(path);
            var isLink = attributes.HasFlag(FileAttributes.ReparsePoint);
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                if (isLink)
                {
                    Directory.Delete(path, recursive: false);
                    removed = true;
                }
            }
            else
            {
                // A Worker holds a read-write handle and so may mark its own Output read-only; that must not stop the clean-up.
                // A link is never touched this way: SetAttributes on it could reach its target.
                if (!isLink && attributes.HasFlag(FileAttributes.ReadOnly))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                }

                File.Delete(path);
                removed = true;
            }

            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>One Conversion's entry, held open until <see cref="Complete"/> (or <see cref="Dispose"/>) removes it.</summary>
public sealed class JournalEntry(FileStream stream, string path) : IDisposable
{
    private bool _done;

    /// <summary>Closes and removes the entry: the Conversion has no temporary file any more.</summary>
    public void Complete()
    {
        if (_done)
        {
            return;
        }

        _done = true;
        stream.Dispose();
        ConversionJournal.TryDeleteEntry(path);
    }

    /// <summary>Closes the entry and keeps it: the temporary file could not be removed now and the next start will retry.</summary>
    public void Leave()
    {
        _done = true;
        stream.Dispose();
    }

    public void Dispose() => Complete();
}
