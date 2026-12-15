using System.Text.Json.Nodes;
using Kalei.Core.Modules;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Modules;

public sealed class ModuleCatalogTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    /// <summary>The folder of manifests that ships with the Worker (copied next to it by the build).</summary>
    internal static string ShippedModules => Path.Combine(AppContext.BaseDirectory, "modules");

    private static string Manifest(string id = "images", string version = "1.0.0") => new JsonObject
    {
        ["id"] = id,
        ["version"] = version,
        ["protocol"] = 1,
        ["worker"] = "Kalei.Worker.Builtin",
        ["formats"] = new JsonObject { ["png"] = new JsonObject { ["category"] = "image", ["read"] = true, ["write"] = true } },
        ["pairs"] = new JsonArray(),
        ["options"] = new JsonObject(),
    }.ToJsonString();

    private string Module(string folderName, string json)
    {
        var dir = _root.Combine("modules", folderName);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "module.json"), json);
        return _root.Combine("modules");
    }

    [Fact]
    public void The_shipped_images_manifest_is_the_set_of_the_matrix_and_nothing_more()
    {
        var catalog = ModuleCatalog.LoadFolder(ShippedModules);

        var images = Assert.Single(catalog.Manifests);
        Assert.Equal(("images", "1.0.0"), (images.Id, images.Version));
        Assert.Equal(["gif", "jpg", "png", "tiff", "webp"], images.Formats.Keys.Order());
        Assert.All(images.Formats.Values, f => Assert.Equal(("image", true), (f.Category, f.Read)));
        Assert.Equal(["jpg", "png", "tiff", "webp"], images.Formats.Where(f => f.Value.Write).Select(f => f.Key).Order());
        // from a readable Format to a writable one, never to itself: 4 x 3 + GIF's 4
        Assert.Equal(16, images.Pairs.Count);
        Assert.NotNull(catalog.ModuleFor("gif", "png"));
        Assert.Null(catalog.ModuleFor("png", "gif")); // GIF as a target is ticket 16
        Assert.Null(catalog.ModuleFor("png", "png"));
        Assert.Null(catalog.ModuleFor("png", "avif"));
        Assert.False(catalog.HasFormat("bmp"));
        Assert.False(catalog.HasModule("data", "1.0.0")); // no manifest, no declaration
    }

    [Fact]
    public void HasModule_needs_the_id_and_the_exact_version()
    {
        var catalog = ModuleCatalog.LoadFolder(Module("images", Manifest()));

        Assert.True(catalog.HasModule("images", "1.0.0"));
        Assert.False(catalog.HasModule("images", "1.0.1"));
        Assert.False(catalog.HasModule("data", "1.0.0"));
        Assert.True(catalog.HasFormat("png"));
    }

    [Fact]
    public void The_folder_name_must_be_the_Module_id()
    {
        var folder = Module("other", Manifest());

        Assert.Throws<ManifestException>(() => ModuleCatalog.LoadFolder(folder));
    }

    [Fact]
    public void A_bad_manifest_stops_the_load()
    {
        var folder = Module("images", Manifest().Replace("\"protocol\":1", "\"protocol\":1,\"limits\":{}", StringComparison.Ordinal));

        Assert.Throws<ManifestException>(() => ModuleCatalog.LoadFolder(folder));
    }

    [Fact]
    public void A_missing_folder_or_a_folder_without_manifest_is_refused()
    {
        Assert.Throws<ManifestException>(() => ModuleCatalog.LoadFolder(_root.Combine("nope")));
        Directory.CreateDirectory(_root.Combine("modules", "images"));
        Assert.Throws<ManifestException>(() => ModuleCatalog.LoadFolder(_root.Combine("modules")));
    }

    [Fact]
    public void The_same_Module_twice_is_refused()
    {
        var one = ModuleManifestLoader.Parse(System.Text.Encoding.UTF8.GetBytes(Manifest()));

        Assert.Throws<ManifestException>(() => new ModuleCatalog([one, one]));
    }
}
