using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Kalei.Core.Platform;

namespace Kalei.Platform.Windows;

/// <summary>Show in folder: Explorer opens the folder with the file selected. The shell gets the path as one item, never a command line, so no character in a name can break it.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsShellReveal : IShellReveal
{
    public void Reveal(string path)
    {
        try
        {
            if (SHParseDisplayName(path, 0, out var item, 0, out _) < 0)
            {
                return; // moved or deleted: nothing happens
            }

            try
            {
                _ = SHOpenFolderAndSelectItems(item, 0, 0, 0); // with no children, the item itself is the one selected
            }
            finally
            {
                CoTaskMemFree(item);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            // No shell here: the button does nothing. The cause goes to the log once it exists (ticket 26).
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHParseDisplayName(string name, nint bindingContext, out nint item, uint attributesIn, out uint attributesOut);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(nint folder, uint count, nint items, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoTaskMemFree(nint memory);
}
