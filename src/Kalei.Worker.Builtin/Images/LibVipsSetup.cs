using NetVips;

namespace Kalei.Worker.Builtin.Images;

/// <summary>libvips is not usable (it did not load, or a loader of the whitelist is missing): nothing is converted rather than something unsafe.</summary>
internal sealed class LibVipsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The secure configuration of libvips (S2, S3, S7): untrusted loaders blocked, every loader blocked except the source loaders of
/// the Formats of the images Module, no operation cache. Done on first use, never before Hello (libvips is the largest library to load).
/// </summary>
internal static class LibVipsSetup
{
    /// <summary>Loader nickname to Format id: the only loaders the Worker allows.</summary>
    public static readonly IReadOnlyDictionary<string, string> LoaderFormats = new Dictionary<string, string>
    {
        ["pngload_source"] = "png",
        ["jpegload_source"] = "jpg",
        ["webpload_source"] = "webp",
        ["tiffload_source"] = "tiff",
        ["gifload_source"] = "gif",
    };

    private static readonly object s_gate = new();
    private static bool s_done;

    public static void EnsureSecure()
    {
        lock (s_gate)
        {
            if (s_done)
            {
                return;
            }

            try
            {
                NetVips.NetVips.BlockUntrusted = true;
                Cache.Max = 0;
                Cache.MaxMem = 0;
                Cache.MaxFiles = 0;

                Operation.Block("VipsForeignLoad", true);
                foreach (var nickname in LoaderFormats.Keys)
                {
                    // Block() ignores an unknown name without a word, so a loader that does not resolve ends the set-up.
                    var type = NetVips.NetVips.TypeFind("VipsOperation", nickname);
                    var className = type == IntPtr.Zero ? null : NetVips.NetVips.TypeName(type);
                    if (string.IsNullOrEmpty(className))
                    {
                        throw new LibVipsUnavailableException("A loader of the whitelist was not found.");
                    }

                    Operation.Block(className, false);
                }
            }
            catch (Exception ex) when (ex is not LibVipsUnavailableException)
            {
                throw new LibVipsUnavailableException("libvips could not be set up.", ex);
            }

            s_done = true;
        }
    }
}
