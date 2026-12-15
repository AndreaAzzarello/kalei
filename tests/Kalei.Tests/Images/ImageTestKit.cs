using System.Runtime.Versioning;
using System.Text.Json;
using Kalei.Core.Broker;
using Kalei.Core.Conversions;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using NetVips;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Helpers for the images tests: the samples of ticket 06, files made for one test, and a Conversion through the Core API in the real sandbox.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ImageTestKit(SandboxFixture sandbox, TempFolder root)
{
    public static readonly string[] Sources = ["png", "jpg", "webp", "tiff", "gif"];

    public static readonly string[] Targets = ["png", "jpg", "webp", "tiff"];

    static ImageTestKit()
    {
        // libvips keeps what it read in an operation cache, and with it the file open: the test could not delete its folder.
        Cache.Max = 0;
        Cache.MaxMem = 0;
        Cache.MaxFiles = 0;
    }

    public string OutputFolder => root.Combine("out");

    public BuiltinWorkerTests.NoLog Log { get; } = new();

    public static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalei.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Kalei.slnx not found above the test folder.");
    }

    /// <summary>A sample of ticket 06 (tests/samples/&lt;format&gt;/&lt;name&gt;*).</summary>
    public static string Sample(string format, string name = "valid") =>
        Directory.GetFiles(Path.Combine(RepositoryRoot(), "tests", "samples", format), name + "*").Single();

    /// <summary>A PNG whose red grows to the right and green downwards: orientation, size and colours can all be checked.</summary>
    public string Gradient(int width, int height, string name = "gradient.png") =>
        PngEncoder.Write(root.Combine(name), width, height, (x, y) => ((byte)(x * 255 / Math.Max(1, width - 1)), (byte)(y * 255 / Math.Max(1, height - 1)), 128, 255));

    /// <summary>A 128 x 128 picture of random noise in the given Format (noise does not compress, so a cut lands in the data). Made with libvips: a test input only.</summary>
    public string Noise(string format)
    {
        var random = new Random(11);
        var png = PngEncoder.Write(root.Combine("noise.png"), 128, 128, (_, _) => ((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255));
        if (format == "png")
        {
            return png;
        }

        var path = root.Combine("noise." + format);
        using var image = Image.NewFromFile(png);
        image.WriteToFile(path);
        return path;
    }

    /// <summary>The same picture in another Format (a test input made with libvips), so that a pair other than PNG to X can be tried.</summary>
    public string As(string source, string format)
    {
        var path = root.Combine(Path.GetFileNameWithoutExtension(source) + "." + format);
        using var image = Image.NewFromFile(source);
        image.WriteToFile(path);
        return path;
    }

    public string Copy(string source, string name)
    {
        var path = root.Combine(name);
        File.Copy(source, path);
        return path;
    }

    /// <summary>The first <paramref name="fraction"/> of a file.</summary>
    public string Truncated(string source, double fraction, string name)
    {
        var bytes = File.ReadAllBytes(source);
        var path = root.Combine(name);
        File.WriteAllBytes(path, bytes.AsSpan(0, (int)(bytes.Length * fraction)).ToArray());
        return path;
    }

    /// <summary>A multi-page TIFF or animated GIF made with libvips (test input only; what the Worker writes is read back by WIC and Skia). Page n is a solid colour.</summary>
    public string Pages(string format, int width, int height, params (byte R, byte G, byte B)[] colours)
    {
        var path = root.Combine("pages." + format);
        var pages = colours.Select(c => Image.Black(width, height).NewFromImage(c.R, c.G, c.B)).ToArray();
        using var stacked = Image.Arrayjoin(pages, across: 1);
        using var joined = stacked.Mutate(m =>
        {
            m.Set(GValue.GIntType, "page-height", height);
            if (format == "gif")
            {
                m.Set(GValue.ArrayIntType, "delay", colours.Select(_ => 100).ToArray());
            }
        });
        if (format == "gif")
        {
            joined.Gifsave(path);
        }
        else
        {
            joined.Tiffsave(path, keep: Enums.ForeignKeep.None);
        }

        return path;
    }

    public ConversionRunner Runner(ConversionLimits? limits = null) => new(sandbox.Launcher(BuiltinWorkerTests.BuiltinExe),
        Core.Modules.ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules), Log, new ConversionJournal(root.Combine("data", "journal")), limits ?? new ConversionLimits());

    public async Task<ConversionResult> ConvertAsync(string source, string to, ConversionLimits? limits = null)
    {
        Directory.CreateDirectory(OutputFolder);
        return await Runner(limits).ConvertAsync(source, OutputFolder, to, TestContext.Current.CancellationToken);
    }

    /// <summary>A Conversion with Options, written as plain values: <c>("quality", 50)</c>, <c>("lossless", true)</c>, <c>("tiffCompression", "lzw")</c>.</summary>
    public async Task<ConversionResult> ConvertAsync(string source, string to, params (string Key, object Value)[] options)
    {
        Directory.CreateDirectory(OutputFolder);
        return await Runner().ConvertAsync(source, OutputFolder, to, options.ToDictionary(o => o.Key, o => JsonSerializer.SerializeToElement(o.Value)), TestContext.Current.CancellationToken);
    }

    /// <summary>Nothing but the files the test expects is left: no partial Output file and no journal entry.</summary>
    public void AssertNothingLeftBehind()
    {
        Assert.Empty(Directory.GetFileSystemEntries(OutputFolder));
        var journal = root.Combine("data", "journal");
        Assert.True(!Directory.Exists(journal) || Directory.GetFiles(journal).Length == 0);
    }
}
