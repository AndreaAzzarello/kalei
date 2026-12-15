using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;
using NetVips;

namespace Kalei.Worker.Builtin.Images;

/// <summary>The images Module: libvips behind the IPC requests. Everything runs on a worker thread so heartbeats and Cancel keep flowing.</summary>
internal sealed class ImagesEngine : IRequestHandler
{
    /// <summary>The quality of JPG and WebP until the Options arrive (ticket 09b): the default of docs/module-manifest.md.</summary>
    private const int DefaultQuality = 82;

    /// <summary>
    /// WebP cannot hold a side above 16,383 px. A JPEG file may hold 65,535, but libjpeg (the one inside libvips) refuses above 65,500
    /// (JPEG_MAX_DIMENSION, measured: 65,535 failed in the save). Checked before anything is written.
    /// </summary>
    private static readonly Dictionary<string, int> s_maxSide = new() { ["webp"] = 16_383, ["jpg"] = 65_500 };

    public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken) => request switch
    {
        ProbeMessage probe => Task.Run(() => Guarded(() => Probe(probe)), CancellationToken.None),
        ConvertMessage convert => Task.Run(() => Guarded(() => Convert(convert)), CancellationToken.None),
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
        catch (OutputWriteException)
        {
            return new ErrorMessage { Code = ErrorCode.Io };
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
        if (FormatOf(image) is not { } format)
        {
            return new ErrorMessage { Code = ErrorCode.Format };
        }

        return new ProbeResultMessage
        {
            Format = format,
            Confidence = Confidence.Likely,
            Properties = new ProbeProperties { Width = image.Width, Height = image.Height, Frames = Pages(image), HasAlpha = image.HasAlpha() },
        };
    }

    private static IpcMessage Convert(ConvertMessage request)
    {
        LibVipsSetup.EnsureSecure();
        if (!LibVipsSetup.LoaderFormats.Values.Contains(request.From) || request.To is not ("png" or "jpg" or "webp" or "tiff") || request.From == request.To)
        {
            return new ErrorMessage { Code = ErrorCode.Format };
        }

        using var input = OpenHandle(request.Source, FileAccess.Read);
        using var file = OpenHandle(request.Output, FileAccess.ReadWrite);
        using var output = new NotingStream(file);

        // Only the first page or frame is ever loaded (page 0, n 1): the pixel check below is about that page, not the whole file.
        using var image = Image.NewFromStream(input, request.From is "png" or "jpg" ? "" : "page=0,n=1", Enums.Access.Sequential, Enums.FailOn.Truncated);
        if (FormatOf(image) != request.From)
        {
            return new ErrorMessage { Code = ErrorCode.Format }; // the content is not what the Core detected
        }

        // From the header, before a single pixel is decoded (S2). The hard maximum is the Worker's own: a limit never comes from a manifest.
        if ((long)image.Width * image.Height > Math.Min(request.Limits.Pixels, ConversionLimits.HardMaxPixels)
            || (s_maxSide.TryGetValue(request.To, out var maxSide) && Math.Max(image.Width, image.Height) > maxSide))
        {
            return new ErrorMessage { Code = ErrorCode.Pixels };
        }

        var pages = Pages(image);
        Save(image, output, request.To);
        output.Flush();
        return new ResultMessage { OutputBytes = file.Length, Warnings = pages > 1 ? [Notice.FirstFrameOnly] : null };
    }

    /// <summary>
    /// The saver is chosen by the target Format, never by a suffix. Metadata is not kept at all (<c>keep none</c>): the rule "remove GPS,
    /// keep the rest" is ticket 09b's, and until then nothing can leak. A JPEG has no alpha: transparency goes onto white.
    /// </summary>
    private static void Save(Image image, Stream output, string to)
    {
        switch (to)
        {
            case "png":
                image.PngsaveStream(output, keep: Enums.ForeignKeep.None);
                break;
            case "jpg":
                using (var flat = image.HasAlpha() ? image.Flatten([255.0, 255.0, 255.0]) : image)
                {
                    flat.JpegsaveStream(output, q: DefaultQuality, keep: Enums.ForeignKeep.None);
                }

                break;
            case "webp":
                image.WebpsaveStream(output, q: DefaultQuality, keep: Enums.ForeignKeep.None);
                break;
            default:
                image.TiffsaveStream(output, compression: Enums.ForeignTiffCompression.Deflate, keep: Enums.ForeignKeep.None);
                break;
        }
    }

    /// <summary>The Format libvips actually decoded the file as, or null for a loader that is not one of ours.</summary>
    private static string? FormatOf(Image image) =>
        image.Get("vips-loader") is string loader && LibVipsSetup.LoaderFormats.TryGetValue(loader, out var format) ? format : null;

    private static int Pages(Image image) => image.Contains("n-pages") ? Math.Max(1, (int)image.Get("n-pages")) : 1;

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
