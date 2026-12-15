using Kalei.Core.Ipc;

namespace Kalei.Core.Modules;

/// <summary>What the Core knows from the manifests it loaded: the Modules, their Formats and their pairs. It checks what a Worker claims (Hello, Probe).</summary>
public sealed class ModuleCatalog : IModuleCatalog
{
    public const string ManifestFileName = "module.json";

    public ModuleCatalog(IEnumerable<ModuleManifest> manifests)
    {
        Manifests = [.. manifests];
        if (Manifests.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count() != Manifests.Count)
        {
            throw new ManifestException("module twice");
        }
    }

    public IReadOnlyList<ModuleManifest> Manifests { get; }

    /// <summary>Loads <c>&lt;folder&gt;/&lt;id&gt;/module.json</c> for every sub-folder. The folder name must be the Module id; a link is not followed.</summary>
    public static ModuleCatalog LoadFolder(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new ManifestException("modules folder");
        }

        List<ModuleManifest> manifests = [];
        foreach (var directory in new DirectoryInfo(folder).EnumerateDirectories().OrderBy(d => d.Name, StringComparer.Ordinal))
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new ManifestException("module link");
            }

            var file = new FileInfo(Path.Combine(directory.FullName, ManifestFileName));
            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length > ModuleManifestLoader.MaxBytes)
            {
                throw new ManifestException("module file");
            }

            ModuleManifest manifest;
            using (var stream = file.OpenRead())
            {
                manifest = ModuleManifestLoader.Load(stream);
            }

            if (manifest.Id != directory.Name)
            {
                throw new ManifestException("module folder name");
            }

            manifests.Add(manifest);
        }

        return new ModuleCatalog(manifests);
    }

    public bool HasModule(string id, string version) => Manifests.Any(m => m.Id == id && m.Version == version);

    public bool HasFormat(string id) => Manifests.Any(m => m.Formats.ContainsKey(id));

    /// <summary>The Module that converts <paramref name="from"/> to <paramref name="to"/>, or null: the pair is not offered.</summary>
    public ModuleManifest? ModuleFor(string from, string to) => Manifests.FirstOrDefault(m => m.Pairs.Any(p => p.From == from && p.To == to));
}
