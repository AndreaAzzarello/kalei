using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Kalei.FakeWorker;

/// <summary>
/// Workers that use the file handles of a Convert (ticket 08, W16). They run only in a real process: the handles exist only there.
/// Each one writes <see cref="Bytes"/> bytes to the Output handle after reading the start of the Source with no Seek, then ends
/// in one of four ways.
/// </summary>
internal static class WriteBehaviours
{
    public const int Bytes = 10_000;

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

            case "crash": // ends before any final frame
                break;
        }
    }
}
