using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;
using NetVips;

namespace Kalei.Worker.Builtin.Images;

/// <summary>The images Module: libvips behind the IPC requests. Everything runs on a worker thread so heartbeats and Cancel keep flowing.</summary>
internal sealed class ImagesEngine : IRequestHandler
{
    public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken) => request switch
    {
        ProbeMessage probe => Task.Run(() => Guarded(() => Probe(probe)), CancellationToken.None),
        _ => Task.FromResult<IpcMessage>(new ErrorMessage { Code = ErrorCode.Format }),
    };

    private static IpcMessage Guarded(Func<IpcMessage> work)
    {
        try
        {
            return work();
        }
        catch (LibVipsUnavailableException)
        {
            return new ErrorMessage { Code = ErrorCode.NoCodec };
        }
        catch (OutOfMemoryException)
        {
            return new ErrorMessage { Code = ErrorCode.Mem };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new ErrorMessage { Code = ErrorCode.Io };
        }
        catch (VipsException)
        {
            return new ErrorMessage { Code = ErrorCode.Corrupt };
        }
    }

    private static IpcMessage Probe(ProbeMessage probe)
    {
        LibVipsSetup.EnsureSecure();
        using var stream = OpenHandle(probe.Source, FileAccess.Read);
        using var image = Image.NewFromStream(stream, access: Enums.Access.Sequential, failOn: Enums.FailOn.Truncated);
        var loader = image.Get("vips-loader") as string;
        if (loader is null || !LibVipsSetup.LoaderFormats.TryGetValue(loader, out var format))
        {
            return new ErrorMessage { Code = ErrorCode.Format };
        }

        var pages = image.Contains("n-pages") ? (int)image.Get("n-pages") : 1;
        return new ProbeResultMessage
        {
            Format = format,
            Confidence = Confidence.Likely,
            Properties = new ProbeProperties { Width = image.Width, Height = image.Height, Frames = Math.Max(1, pages), HasAlpha = image.HasAlpha() },
        };
    }

    /// <summary>The Source or Output by its handle token. The Worker never trusts the offset it finds: a Source is read from its start.</summary>
    internal static FileStream OpenHandle(int token, FileAccess access)
    {
        var stream = new FileStream(new SafeFileHandle((nint)token, ownsHandle: false), access, bufferSize: 0, isAsync: false);
        if (access == FileAccess.Read)
        {
            stream.Seek(0, SeekOrigin.Begin);
        }

        return stream;
    }
}
