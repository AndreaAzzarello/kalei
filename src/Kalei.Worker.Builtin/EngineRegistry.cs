using System.Reflection;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;

namespace Kalei.Worker.Builtin;

/// <summary>
/// The Modules this Worker executable hosts and the engine behind each. What Hello declares is read from the manifests embedded in the
/// build (the same <c>module.json</c> files the Core reads from disk), and a Module with no engine, or an engine with no manifest, is
/// refused: nothing is declared that cannot be served (ticket 09a, criterion 6). Routes each request to the engine of its Module.
/// </summary>
internal sealed class EngineRegistry : IRequestHandler
{
    private readonly ModuleCatalog _catalog;
    private readonly Dictionary<string, IRequestHandler> _engines;

    public EngineRegistry(IEnumerable<ModuleManifest> manifests, IReadOnlyDictionary<string, IRequestHandler> engines)
    {
        _catalog = new ModuleCatalog(manifests);
        var declared = _catalog.Manifests.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        if (!declared.SetEquals(engines.Keys))
        {
            throw new InvalidOperationException("Every Module needs an engine and every engine a manifest.");
        }

        _engines = new Dictionary<string, IRequestHandler>(engines, StringComparer.Ordinal);
    }

    /// <summary>What Hello declares: id and version of every manifest, nothing else.</summary>
    public IReadOnlyList<ModuleInfo> Modules => [.. _catalog.Manifests.Select(m => new ModuleInfo { Id = m.Id, Version = m.Version })];

    /// <summary>The images Module with its embedded manifest.</summary>
    public static EngineRegistry CreateBuiltin() => new(EmbeddedManifests(typeof(EngineRegistry).Assembly),
        new Dictionary<string, IRequestHandler> { ["images"] = new Images.ImagesEngine() });

    /// <summary>The <c>modules/&lt;id&gt;/module.json</c> files built into an assembly, read with the Core's loader.</summary>
    internal static List<ModuleManifest> EmbeddedManifests(Assembly assembly)
    {
        List<ModuleManifest> manifests = [];
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("modules/", StringComparison.Ordinal)
            && n.EndsWith(ModuleCatalog.ManifestFileName, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            manifests.Add(ModuleManifestLoader.Load(stream));
        }

        return manifests;
    }

    public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken)
    {
        if (request is ConvertMessage convert && _catalog.ModuleFor(convert.From, convert.To) is { } owner)
        {
            // The Core checked these values too; the Worker trusts nothing it is sent. The engine gets the manifest defaults filled in.
            return OptionValidator.Resolve(owner, convert.From, convert.To, convert.Options) is { } resolved
                ? _engines[owner.Id].HandleAsync(convert with { Options = resolved }, cancellationToken)
                : Task.FromResult<IpcMessage>(new ErrorMessage { Code = ErrorCode.UnsupportedOption });
        }

        var module = request switch
        {
            ProbeMessage { Candidate: { } candidate } => _catalog.Manifests.FirstOrDefault(m => m.Formats.ContainsKey(candidate)),
            ProbeMessage => _catalog.Manifests.Count == 1 ? _catalog.Manifests[0] : null,
            PreviewMessage => _catalog.Manifests.FirstOrDefault(m => m.Formats.Values.Any(f => f.Category == "image")), // a Preview is a picture
            _ => null,
        };
        return module is null
            ? Task.FromResult<IpcMessage>(new ErrorMessage { Code = ErrorCode.Format })
            : _engines[module.Id].HandleAsync(request, cancellationToken);
    }
}
