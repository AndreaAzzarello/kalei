using Kalei.Core.Conversions;
using Kalei.Core.Ipc;
using Microsoft.Win32.SafeHandles;
using NetVips;

namespace Kalei.Worker.Builtin.Images;

/// <summary>The images Module: libvips behind the IPC requests. Everything runs on a worker thread so heartbeats and Cancel keep flowing.</summary>
internal sealed class ImagesEngine : IRequestHandler
{
    /// <summary>The largest width or height a ProbeResult may carry (IPC v1).</summary>
    private const int MaxProbeSide = 1_000_000;

    /// <summary>
    /// WebP cannot hold a side above 16,383 px. A JPEG file may hold 65,535, but libjpeg (the one inside libvips) refuses above 65,500
    /// (JPEG_MAX_DIMENSION, measured: 65,535 failed in the save). Checked before anything is written.
    /// </summary>
    private static readonly Dictionary<string, int> s_maxSide = new() { ["webp"] = 16_383, ["jpg"] = 65_500 };

    public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken) => request switch
    {
        ProbeMessage probe => Task.Run(() => Guarded(() => Probe(probe)), CancellationToken.None),
        PreviewMessage preview => Task.Run(() => Guarded(() => Preview(preview)), CancellationToken.None),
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

        if (image.Width > MaxProbeSide || image.Height > MaxProbeSide)
        {
            return new ErrorMessage { Code = ErrorCode.Pixels }; // a ProbeResult cannot say more than 1,000,000 (IPC v1)
        }

        var turned = Orientation(image) >= 5; // what the user sees is upright, so a picture stored on its side reports it that way
        return new ProbeResultMessage
        {
            Format = format,
            Confidence = Confidence.Likely,
            Properties = new ProbeProperties { Width = turned ? image.Height : image.Width, Height = turned ? image.Width : image.Height, Frames = Pages(image), HasAlpha = image.HasAlpha() },
        };
    }

    /// <summary>
    /// A small picture of the first page, as raw BGRA (not premultiplied). A Preview has no <c>limits</c> in the protocol, so the pixel
    /// check is the hard maximum compiled into the Worker (S8: never a number from a manifest). The decode is bounded: libvips shrinks
    /// while it loads (JPEG, WebP, TIFF), reads sequentially, and the result is at most 512 x 512.
    /// </summary>
    private static IpcMessage Preview(PreviewMessage request)
    {
        LibVipsSetup.EnsureSecure();
        using var stream = OpenHandle(request.Source, FileAccess.Read);
        using (var header = Image.NewFromStream(stream, access: Enums.Access.Sequential, failOn: Enums.FailOn.Truncated))
        {
            if (FormatOf(header) is null)
            {
                return new ErrorMessage { Code = ErrorCode.Format };
            }

            if ((long)header.Width * header.Height > ConversionLimits.HardMaxPixels)
            {
                return new ErrorMessage { Code = ErrorCode.Pixels };
            }
        }

        stream.Seek(0, SeekOrigin.Begin);
        using var thumbnail = Image.ThumbnailStream(stream, request.MaxSize, height: request.MaxSize, size: Enums.Size.Down, failOn: Enums.FailOn.Truncated, outputProfile: "srgb"); // the colours a viewer shows, so Preview and Output agree
        using var srgb = thumbnail.Interpretation == Enums.Interpretation.Srgb ? thumbnail.Copy() : thumbnail.Colourspace(Enums.Interpretation.Srgb);
        using var eightBits = srgb.Format == Enums.BandFormat.Uchar ? srgb.Copy() : srgb.Cast(Enums.BandFormat.Uchar);
        using var rgba = eightBits.HasAlpha() ? eightBits.Copy() : eightBits.Bandjoin(255);
        using var bgra = rgba.ExtractBand(2).Bandjoin(rgba.ExtractBand(1), rgba.ExtractBand(0), rgba.ExtractBand(3));
        return new PreviewPixels(bgra.Width, bgra.Height, bgra.WriteToMemory<byte>());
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
        if ((long)image.Width * image.Height > Math.Min(request.Limits.Pixels, ConversionLimits.HardMaxPixels))
        {
            return new ErrorMessage { Code = ErrorCode.Pixels };
        }

        // The orientation tag is turned into pixels (decision Q14), so the Output is upright even where the Format ignores EXIF. A turn needs
        // random access to the rows: the picture is held in memory (never a temporary file, S7), and what does not fit ends with E_MEM.
        using var held = Orientation(image) > 1 ? image.CopyMemory() : null;
        using var upright = held?.Autorot();
        var oriented = upright ?? image;

        // The side limit of the target Format is about what is written, so it is checked on the picture after "maxSize".
        using var scaled = ScaledDown(oriented, Int(request, "maxSize"));
        var picture = scaled ?? oriented;
        if (s_maxSide.TryGetValue(request.To, out var maxSide) && Math.Max(picture.Width, picture.Height) > maxSide)
        {
            return new ErrorMessage { Code = ErrorCode.Pixels };
        }

        var pages = Pages(image);
        using var colour = InSrgb(picture, Strip(request));
        using var whitelisted = Strip(request) ? null : ImageMetadata.Whitelisted(colour ?? picture); // "strip all" saves with keep none, below
        Save(whitelisted ?? colour ?? picture, output, request);
        output.Flush();
        return new ResultMessage { OutputBytes = file.Length, Warnings = pages > 1 ? [Notice.FirstFrameOnly] : null };
    }

    /// <summary>
    /// The saver is chosen by the target Format, never by a suffix. Metadata: the EXIF dates and the colour profile (<see cref="ImageMetadata"/>
    /// has already removed the rest), or nothing at all with "strip all". A JPEG has no alpha: transparency goes onto white.
    /// </summary>
    private static void Save(Image image, Stream output, ConvertMessage request)
    {
        // Exif only when there are dates to write: otherwise libvips would still write a block with the resolution of the picture.
        var keep = Strip(request) ? Enums.ForeignKeep.None : image.Contains("exif-data") ? Enums.ForeignKeep.Exif | Enums.ForeignKeep.Icc : Enums.ForeignKeep.Icc;
        switch (request.To)
        {
            case "png":
                image.PngsaveStream(output, compression: Int(request, "pngCompression"), keep: keep);
                break;
            case "jpg":
                using (var flat = image.HasAlpha() ? image.Flatten([255.0, 255.0, 255.0]) : image) // libvips scales white and the alpha range to the format (16-bit too: tested)
                {
                    flat.JpegsaveStream(output, q: Int(request, "quality"), keep: keep);
                }

                break;
            case "webp":
                image.WebpsaveStream(output, q: Int(request, "quality"), lossless: Flag(request, "lossless"), keep: keep);
                break;
            default:
                image.TiffsaveStream(output, compression: TiffCompression(request), keep: keep);
                break;
        }
    }

    /// <summary>The value of an Option, or null when it is not set. The registry has already checked it against the manifest and filled the defaults.</summary>
    private static int? Int(ConvertMessage request, string key) => request.Options.TryGetValue(key, out var value) ? value.GetInt32() : null;

    /// <summary>
    /// With "strip all", a picture that has a profile in sRGB (the profile goes, so the colours must be right without it); null when there is nothing to do.
    /// A profile libvips cannot read is not the picture's fault: the colours are left as they are. (A CMYK picture going to a Format with no CMYK is converted
    /// by libvips itself; a test keeps it so.)
    /// </summary>
    private static Image? InSrgb(Image image, bool strip)
    {
        if (!strip || !image.Contains("icc-profile-data"))
        {
            return null;
        }

        try
        {
            return image.IccTransform("srgb", embedded: true);
        }
        catch (VipsException)
        {
            return null;
        }
    }

    private static bool Strip(ConvertMessage request) => Flag(request, "stripMetadata") == true;

    private static bool? Flag(ConvertMessage request, string key) => request.Options.TryGetValue(key, out var value) ? value.GetBoolean() : null;

    private static Enums.ForeignTiffCompression TiffCompression(ConvertMessage request) =>
        request.Options.TryGetValue("tiffCompression", out var value) ? value.GetString() switch
        {
            "none" => Enums.ForeignTiffCompression.None,
            "lzw" => Enums.ForeignTiffCompression.Lzw,
            _ => Enums.ForeignTiffCompression.Deflate,
        }
        : Enums.ForeignTiffCompression.Deflate;

    /// <summary>The picture scaled so that its longer side is <paramref name="maxSide"/>, or null: no limit set, or it already fits (never enlarges).</summary>
    private static Image? ScaledDown(Image image, int? maxSide)
    {
        var longer = Math.Max(image.Width, image.Height);
        if (maxSide is not { } max || longer <= max)
        {
            return null;
        }

        // Averaged without premultiplying, the colour of a transparent neighbour (black) would darken the edges of a picture with alpha.
        if (!image.HasAlpha())
        {
            return image.Resize((double)max / longer);
        }

        using var premultiplied = image.Premultiply();
        using var small = premultiplied.Resize((double)max / longer);
        return small.Unpremultiply();
    }

    /// <summary>The Format libvips actually decoded the file as, or null for a loader that is not one of ours.</summary>
    private static string? FormatOf(Image image) =>
        image.Get("vips-loader") is string loader && LibVipsSetup.LoaderFormats.TryGetValue(loader, out var format) ? format : null;

    /// <summary>The EXIF orientation, 1 to 8 (1 when there is none or it is not a valid value).</summary>
    private static int Orientation(Image image) => image.Contains("orientation") && image.Get("orientation") is int value and >= 1 and <= 8 ? value : 1;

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
