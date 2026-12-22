namespace Kalei.Tests;

/// <summary>The sample files of tests/samples (tests/samples/README.md).</summary>
internal static class Samples
{
    public static string Path(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "Kalei.slnx")))
        {
            dir = dir.Parent;
        }

        return System.IO.Path.Combine(dir!.FullName, "tests", "samples", relative);
    }
}
