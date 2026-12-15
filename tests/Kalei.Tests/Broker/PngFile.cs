namespace Kalei.Tests.Broker;

internal static class PngFile
{
    /// <summary>A PNG signature, then filler: larger than the 64 KB header, so that a read that moves the file offset would show.</summary>
    public static string Make(string folder, string name = "photo.png", int size = 200_000)
    {
        var bytes = new byte[size];
        new Random(7).NextBytes(bytes);
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
