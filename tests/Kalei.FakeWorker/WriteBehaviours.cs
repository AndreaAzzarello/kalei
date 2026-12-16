using System.Runtime.InteropServices;
using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Kalei.FakeWorker;

#pragma warning disable SYSLIB1054, CA5392 // test-only P/Invoke

/// <summary>
/// Workers that use the file handles of a Convert (ticket 08, W16). They run only in a real process: the handles exist only there.
/// Each one writes <see cref="Bytes"/> bytes to the Output handle after reading the start of the Source with no Seek, then ends
/// in one of four ways.
/// </summary>
internal static class WriteBehaviours
{
    public const int Bytes = 10_000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileBasicInfo
    {
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public long ChangeTime;
        public uint FileAttributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, ref FileBasicInfo info, uint size);

    // What a compromised Worker can do with the Output handle it was given: mark the file read-only and hidden (times 0 = unchanged).
    private static void MarkReadOnly(int handle)
    {
        var info = new FileBasicInfo { FileAttributes = 0x1 | 0x2 };
        if (!SetFileInformationByHandle(new SafeFileHandle((IntPtr)handle, ownsHandle: false), 0, ref info, (uint)Marshal.SizeOf<FileBasicInfo>()))
        {
            throw new IOException("SetFileInformationByHandle failed: " + Marshal.GetLastWin32Error());
        }
    }

    public static async Task RunAsync(string kind, Stream fromCore, Stream toCore)
    {
        var reader = new FrameReader(fromCore, Direction.ToWorker);
        await FrameWriter.WriteAsync(toCore, Behaviours.Hello, CancellationToken.None);
        await reader.ReadAsync(CancellationToken.None); // the Core's Hello
        if (await reader.ReadAsync(CancellationToken.None) is not { Message: ConvertMessage convert })
        {
            return;
        }

        // The start of a PNG, found where a stream over the inherited handle begins: nobody moved the shared file offset.
        using var source = new FileStream(new SafeFileHandle((IntPtr)convert.Source, ownsHandle: false), FileAccess.Read, bufferSize: 1, isAsync: false);
        var head = new byte[8];
        source.ReadExactly(head);
        if (!head.AsSpan().SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            await FrameWriter.WriteAsync(toCore, new ErrorMessage { Code = ErrorCode.Corrupt }, CancellationToken.None);
            return;
        }

        using (var output = new FileStream(new SafeFileHandle((IntPtr)convert.Output, ownsHandle: false), FileAccess.Write, bufferSize: 1, isAsync: false))
        {
            output.Write(new byte[Bytes]);
            output.Flush();
        }

        switch (kind)
        {
            case "result":
                await FrameWriter.WriteAsync(toCore, new ResultMessage { OutputBytes = Bytes }, CancellationToken.None);
                break;
            case "ioerror": // what a Worker says when the disk is full
                await FrameWriter.WriteAsync(toCore, new ErrorMessage { Code = ErrorCode.Io }, CancellationToken.None);
                break;
            case "hang": // heartbeats for ever, ignoring Cancel: the Core ends it
                while (true)
                {
                    await FrameWriter.WriteAsync(toCore, new ProgressMessage(), CancellationToken.None);
                    await Task.Delay(50);
                }

            case "progress": // three fractions, then the result
                foreach (var fraction in new[] { 0.25, 0.5, 0.75 })
                {
                    await FrameWriter.WriteAsync(toCore, new ProgressMessage { Fraction = fraction }, CancellationToken.None);
                }

                await FrameWriter.WriteAsync(toCore, new ResultMessage { OutputBytes = Bytes }, CancellationToken.None);
                break;
            case "cancellable": // one heartbeat, then waits for Cancel and ends (what a well-behaved Worker does)
                await FrameWriter.WriteAsync(toCore, new ProgressMessage(), CancellationToken.None);
                await reader.ReadAsync(CancellationToken.None);
                break;
            case "crash": // ends before any final frame
                break;
            case "readonly": // makes the Output read-only and hidden, then fails: the Core must still be able to remove it
                MarkReadOnly(convert.Output);
                await FrameWriter.WriteAsync(toCore, new ErrorMessage { Code = ErrorCode.Io }, CancellationToken.None);
                break;
            case "readonly-result": // the same, then a success: the final file must not keep the attributes
                MarkReadOnly(convert.Output);
                await FrameWriter.WriteAsync(toCore, new ResultMessage { OutputBytes = Bytes }, CancellationToken.None);
                break;
        }
    }
}
