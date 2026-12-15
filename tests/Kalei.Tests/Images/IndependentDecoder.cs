using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Pixels as an independent decoder sees them: 8 bits per channel, B G R A, not premultiplied, top row first.</summary>
internal sealed record DecodedImage(int Width, int Height, byte[] Bgra)
{
    public (byte B, byte G, byte R, byte A) At(int x, int y)
    {
        var i = ((y * Width) + x) * 4;
        return (Bgra[i], Bgra[i + 1], Bgra[i + 2], Bgra[i + 3]);
    }

    /// <summary>Mean absolute difference per channel (0 to 255) against another image of the same size.</summary>
    public double MeanDifference(DecodedImage other)
    {
        Assert.Equal((Width, Height), (other.Width, other.Height));
        long total = 0;
        for (var i = 0; i < Bgra.Length; i++)
        {
            total += Math.Abs(Bgra[i] - other.Bgra[i]);
        }

        return (double)total / Bgra.Length;
    }
}

/// <summary>
/// The decoders that read back what the Worker wrote, so that a bug of libvips cannot hide itself (ticket 09a, criterion 2):
/// Windows Imaging Component for PNG, JPG, TIFF and GIF, and SkiaSharp (MIT, test-only) for WebP, which WIC does not read without an
/// extension. Neither is a dependency of the product.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class IndependentDecoder
{
    public static DecodedImage Decode(string path, string format) => format == "webp" ? DecodeWithSkia(path) : DecodeWithWic(path);

    private static DecodedImage DecodeWithSkia(string path)
    {
        using var data = SKData.Create(path);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Skia cannot read this file.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            throw new InvalidDataException("Skia cannot decode this file.");
        }

        return new DecodedImage(info.Width, info.Height, bitmap.Bytes);
    }

    // --- Windows Imaging Component, by COM ---------------------------------------------------------------------------------

#pragma warning disable SYSLIB1096, CA1416, CA1060, CA1812, CA2101, CA1401 // test-only COM interop: classic ComImport is enough here
    private static readonly Guid s_bgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");

    private static readonly Guid s_wicImagingFactory = new("CACAF262-9370-4615-A13B-9F5539DA4C0A");

    [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWicImagingFactory
    {
        [PreserveSig]
        int CreateDecoderFromFilename([MarshalAs(UnmanagedType.LPWStr)] string filename, IntPtr vendor, uint access, int metadata, out IWicBitmapDecoder decoder);

        void CreateDecoderFromStream();

        void CreateDecoderFromFileHandle();

        void CreateComponentInfo();

        void CreateDecoder();

        void CreateEncoder();

        void CreatePalette();

        void CreateFormatConverter(out IWicFormatConverter converter);
    }

    [ComImport, Guid("9EDDE9E7-8DEE-47ea-99DF-E6FAF2ED44BF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWicBitmapDecoder
    {
        void QueryCapability();

        void Initialize();

        void GetContainerFormat();

        void GetDecoderInfo();

        void CopyPalette();

        void GetMetadataQueryReader();

        void GetPreview();

        void GetColorContexts();

        void GetThumbnail();

        void GetFrameCount(out uint count);

        void GetFrame(uint index, out IWicBitmapFrameDecode frame);
    }

    [ComImport, Guid("3B16811B-6A43-4ec9-A813-3D930C13B940"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWicBitmapFrameDecode
    {
        // IWICBitmapSource
        void GetSize(out uint width, out uint height);

        void GetPixelFormat();

        void GetResolution();

        void CopyPalette();

        void CopyPixels();
    }

    [ComImport, Guid("00000301-A8F2-4877-BA0A-FD2B6645FB94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWicFormatConverter
    {
        // IWICBitmapSource
        void GetSize(out uint width, out uint height);

        void GetPixelFormat();

        void GetResolution();

        void CopyPalette();

        void CopyPixels(IntPtr rectangle, uint stride, uint bufferSize, IntPtr buffer);

        // IWICFormatConverter
        void Initialize(IWicBitmapFrameDecode source, ref Guid format, int dither, IntPtr palette, double alphaThreshold, int paletteType);
    }
#pragma warning restore SYSLIB1096, CA1416, CA1060, CA1812, CA2101, CA1401

    private static DecodedImage DecodeWithWic(string path)
    {
        var factory = (IWicImagingFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(s_wicImagingFactory)!)!;
        IWicBitmapDecoder? decoder = null;
        IWicBitmapFrameDecode? frame = null;
        IWicFormatConverter? converter = null;
        try
        {
            Marshal.ThrowExceptionForHR(factory.CreateDecoderFromFilename(path, IntPtr.Zero, 0x80000000u, 0, out decoder));
            decoder.GetFrame(0, out frame);
            frame.GetSize(out var width, out var height);
            factory.CreateFormatConverter(out converter);
            var format = s_bgra32;
            converter.Initialize(frame, ref format, 0, IntPtr.Zero, 0, 0);
            var stride = width * 4;
            var bytes = new byte[stride * height];
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                converter.CopyPixels(IntPtr.Zero, stride, (uint)bytes.Length, pinned.AddrOfPinnedObject());
            }
            finally
            {
                pinned.Free();
            }

            return new DecodedImage((int)width, (int)height, bytes);
        }
        finally
        {
            // WIC keeps the file open until the last reference goes: release them now, so the test can delete its folder.
            foreach (var com in new object?[] { converter, frame, decoder, factory })
            {
                if (com is not null)
                {
                    Marshal.ReleaseComObject(com);
                }
            }
        }
    }
}
