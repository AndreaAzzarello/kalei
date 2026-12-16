using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Kalei.Platform.Windows;

/// <summary>Windows "Show animations" (Settings, Accessibility, Visual effects). Read each time it is needed, never cached: the user may change it while Kalei runs.</summary>
[SupportedOSPlatform("windows")]
public static partial class WindowsAnimations
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    /// <summary>False when the user turned animations off ("Reduce animations"). True if the setting cannot be read.</summary>
    public static bool Enabled() => !SystemParametersInfo(SpiGetClientAreaAnimation, 0, out int on, 0) || on != 0;

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);
}
