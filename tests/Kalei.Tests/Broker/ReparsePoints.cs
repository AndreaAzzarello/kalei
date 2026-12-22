using System.Diagnostics;

namespace Kalei.Tests.Broker;

/// <summary>Test helper: a junction needs no privilege on Windows; a symbolic link needs Developer Mode or an administrator.</summary>
internal static class ReparsePoints
{
    public static bool TryJunction(string link, string target) => Run($"/c mklink /J \"{link}\" \"{target}\"");

    public static bool TryFileSymlink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Denies creating files and folders in <paramref name="folder"/> to everyone (a folder the user cannot write to).</summary>
    public static bool TryDenyCreate(string folder) => Run($"/c icacls \"{folder}\" /deny *S-1-1-0:(WD,AD)");

    /// <summary>Denies listing <paramref name="folder"/> to everyone.</summary>
    public static bool TryDenyList(string folder) => Run($"/c icacls \"{folder}\" /deny *S-1-1-0:(RD)");

    public static void RemoveDeny(string folder) => Run($"/c icacls \"{folder}\" /remove:d *S-1-1-0");

    private static bool Run(string arguments)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var process = Process.Start(new ProcessStartInfo("cmd.exe", arguments) { CreateNoWindow = true, RedirectStandardOutput = true });
        process!.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
