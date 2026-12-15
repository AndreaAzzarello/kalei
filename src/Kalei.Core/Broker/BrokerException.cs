using Kalei.Core.Ipc;

namespace Kalei.Core.Broker;

/// <summary>Why the Broker could not prepare or finish an Output. The reason picks the user's wording; it never holds a path or a name (S10).</summary>
public enum BrokerReason
{
    SourceMissing,
    SourceInUse,
    SourceUnreadable,
    FormatMismatch,
    OutputFolderMissing,
    OutputUnwritable,
    DiskFull,
    PathTooLong,
    NoFreeName,
    JournalUnavailable,
    OutputLengthMismatch,
}

public sealed class BrokerException(ErrorCode code, BrokerReason reason) : Exception($"The Broker could not prepare or finish the Output ({reason}).")
{
    public ErrorCode Code { get; } = code;

    public BrokerReason Reason { get; } = reason;

    /// <summary>
    /// Turns an I/O failure into <c>E_IO</c> with the most specific reason. The original exception is dropped on purpose:
    /// its message holds a path.
    /// </summary>
    public static BrokerException FromIo(Exception e, BrokerReason fallback)
    {
        var reason = e switch
        {
            PathTooLongException => BrokerReason.PathTooLong,
            IOException when (e.HResult & 0xFFFF) is 32 or 33 => BrokerReason.SourceInUse, // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
            IOException when (e.HResult & 0xFFFF) is 39 or 112 => BrokerReason.DiskFull, // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
            _ => fallback,
        };
        return new BrokerException(ErrorCode.Io, reason);
    }
}
