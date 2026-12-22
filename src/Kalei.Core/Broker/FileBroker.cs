using Kalei.Core.Detection;
using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Kalei.Core.Broker;

/// <summary>
/// The only component that touches Source and Output files (ADR 0003, S4, S7). It opens the Source read-only and the Output
/// as an exclusive temporary file, gives the Worker handles and never a path, and renames without ever replacing.
/// Threat model: file contents and the Worker are untrusted; other processes of the same user are not. An Output folder that
/// is a link or junction is followed (the user chose it); a name inside it never is.
/// </summary>
public sealed class FileBroker(ConversionJournal journal)
{
    /// <summary>Highest <c>name (n)</c> tried before giving up.</summary>
    public const int MaxClashNumber = 9999;

    /// <summary>
    /// True if the first name the Output would get (<c>name.ext</c>) is taken: a file, a folder or a link, even a dangling one, the same test
    /// <see cref="BrokeredConversion.Commit"/> uses. A folder that is missing or a name that cannot be built answers false: <see cref="Open"/> reports it.
    /// </summary>
    public static bool NameTaken(string outputFolder, string sourcePath, string targetFormat)
    {
        try
        {
            return Path.Exists(Path.Combine(Path.GetFullPath(outputFolder), FirstName(sourcePath, targetFormat)));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The name a free folder gives the Output: the stem of the Source and the target Format.</summary>
    public static string FirstName(string sourcePath, string targetFormat) =>
        OutputName.Candidate(OutputName.Stem(Path.GetFileName(sourcePath)), targetFormat, 0);

    /// <summary>Opens both files for one Conversion. <paramref name="expectedFormat"/> and <paramref name="targetFormat"/> are Format ids.</summary>
    /// <exception cref="BrokerException">With <c>E_FORMAT</c> if the content is not <paramref name="expectedFormat"/>, otherwise <c>E_IO</c>; nothing is left behind.</exception>
    public BrokeredConversion Open(string sourcePath, string outputFolder, string expectedFormat, string targetFormat)
    {
        var stem = OutputName.Stem(Path.GetFileName(sourcePath));
        _ = OutputName.Candidate(stem, targetFormat, 0); // a bad Format id is a bug of the caller, not an I/O failure

        SafeFileHandle? source = null;
        SafeFileHandle? output = null;
        JournalEntry? entry = null;
        var fallback = BrokerReason.SourceUnreadable;
        try
        {
            source = OpenSource(sourcePath);
            var length = RandomAccess.GetLength(source); // before the Output exists: nothing after CreateNew may fail

            // The header is read through a second, short-lived handle: on Windows even a read by position moves the file offset
            // that the Worker shares through the inherited Source handle (measured, see the offset test). The first handle,
            // still open, keeps the file from being written or replaced in between.
            var header = new byte[HeaderDetector.MaxHeaderBytes];
            int read;
            using (var peek = new FileStream(OpenSource(sourcePath), FileAccess.Read, bufferSize: 1))
            {
                read = HeaderReader.Read(peek, header);
            }

            if (FormatDetection.Classify(header.AsSpan(0, read), Path.GetExtension(sourcePath)).Format != expectedFormat)
            {
                throw new BrokerException(ErrorCode.Format, BrokerReason.FormatMismatch);
            }

            fallback = BrokerReason.OutputUnwritable;
            var folder = Path.GetFullPath(outputFolder);
            if (!Directory.Exists(folder))
            {
                throw new BrokerException(ErrorCode.Io, BrokerReason.OutputFolderMissing);
            }

            var id = Guid.NewGuid();
            fallback = BrokerReason.JournalUnavailable;
            entry = journal.Begin(folder, id);
            fallback = BrokerReason.OutputUnwritable;
            var temp = Path.Combine(folder, ConversionJournal.TempName(id));
            output = File.OpenHandle(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

            return new BrokeredConversion(source, length, output, folder, temp, stem, targetFormat, entry);
        }
        catch (Exception e) when (e is BrokerException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            output?.Dispose();
            source?.Dispose();
            entry?.Complete(); // the temporary file was never created, or the next line would not have been reached
            throw e as BrokerException ?? BrokerException.FromIo(e, fallback);
        }
    }

    /// <summary>Opens a Source for a Probe or a Preview, with the same rules as a Conversion (read-only, nobody can write to it meanwhile).</summary>
    /// <exception cref="BrokerException">With <c>E_IO</c> if it is missing or cannot be read.</exception>
    public static SafeFileHandle OpenForInspection(string path)
    {
        try
        {
            return OpenSource(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw BrokerException.FromIo(e, BrokerReason.SourceUnreadable);
        }
    }

    private static SafeFileHandle OpenSource(string path)
    {
        try
        {
            // FileShare.Read: while it is open nobody can write to it, replace it or delete it.
            // shortcut: POSIX has no mandatory sharing, so there a Source can change while it is converted; compare its length at Commit when Linux and macOS ship.
            return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new BrokerException(ErrorCode.Io, BrokerReason.SourceMissing);
        }
    }
}

/// <summary>One Conversion's files. Ends with exactly one of <see cref="Commit"/> or <see cref="Abort"/> (<see cref="Dispose"/> aborts).</summary>
public sealed class BrokeredConversion : IDisposable
{
    private readonly string _folder;
    private readonly string _temp;
    private readonly string _stem;
    private readonly string _extension;
    private readonly JournalEntry _entry;
    private bool _finished;

    internal BrokeredConversion(SafeFileHandle source, long sourceLength, SafeFileHandle output, string folder, string temp, string stem, string extension, JournalEntry entry)
    {
        Source = source;
        SourceLength = sourceLength;
        Output = output;
        _folder = folder;
        _temp = temp;
        _stem = stem;
        _extension = extension;
        _entry = entry;
    }

    /// <summary>Read-only. Nothing has moved its file offset: a Worker may read from the start (and should not trust that).</summary>
    public SafeFileHandle Source { get; }

    public long SourceLength { get; }

    /// <summary>Exclusive-create, read and write.</summary>
    public SafeFileHandle Output { get; }

    /// <summary>
    /// Call after the Worker has exited with a <c>Result</c>. The size it reports must equal the file's; then the file gets its
    /// final name, never replacing anything: <c>name.ext</c>, else <c>name (1).ext</c> and so on. Returns the final path.
    /// </summary>
    /// <exception cref="BrokerException"><c>E_PROTOCOL</c> if the size differs, <c>E_IO</c> if it cannot be written or named; the temporary file is gone.</exception>
    public string Commit(long reportedBytes)
    {
        if (_finished)
        {
            throw new InvalidOperationException("The Conversion has already ended.");
        }

        try
        {
            if (RandomAccess.GetLength(Output) != reportedBytes)
            {
                Abort();
                throw new BrokerException(ErrorCode.Protocol, BrokerReason.OutputLengthMismatch);
            }

            RandomAccess.FlushToDisk(Output);
            Output.Dispose();
            Source.Dispose();
            File.SetAttributes(_temp, FileAttributes.Normal); // the Worker may have made it read-only or hidden; the final file is plain
            for (var n = 0; n <= FileBroker.MaxClashNumber; n++)
            {
                var target = Path.Combine(_folder, OutputName.Candidate(_stem, _extension, n));
                try
                {
                    File.Move(_temp, target, overwrite: false); // does not follow a link at the target, and fails if the name exists
                    _finished = true;
                    _entry.Complete();
                    return target;
                }
                catch (IOException) when (Path.Exists(target))
                {
                    // taken (a file, a folder or a link, even a dangling one): the next number
                }
            }

            Abort();
            throw new BrokerException(ErrorCode.Io, BrokerReason.NoFreeName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Abort();
            throw BrokerException.FromIo(e, BrokerReason.OutputUnwritable);
        }
    }

    /// <summary>Cancel, error or timeout: closes both files and removes the temporary one. Safe to call twice and after <see cref="Commit"/>.</summary>
    public void Abort()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Output.Dispose();
        Source.Dispose();
        if (ConversionJournal.TryDelete(_temp, out _))
        {
            _entry.Complete();
        }
        else
        {
            _entry.Leave(); // still there (a scanner, a lock): the next start tries again
        }
    }

    public void Dispose() => Abort();
}
