using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Kalei.Core.Ipc;
using Kalei.Core.Modules;
using Kalei.Tests.Ipc;
using Kalei.Tests.Modules;
using Kalei.Tests.Platform;
using Kalei.Worker.Builtin;
using Xunit;

namespace Kalei.Tests.Images;

/// <summary>Ticket 09a, criterion 6: the Hello of the built-in Worker comes from real manifests, and nothing is declared without an engine.</summary>
[SupportedOSPlatform("windows")]
public sealed class EngineRegistryTests : IDisposable
{
    private sealed class NoEngine : IRequestHandler
    {
        public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken) => Task.FromResult<IpcMessage>(new ErrorMessage { Code = ErrorCode.Format });
    }

    private sealed class Recording : IRequestHandler
    {
        public ConvertMessage? Seen { get; private set; }

        public Task<IpcMessage> HandleAsync(IpcMessage request, CancellationToken cancellationToken)
        {
            Seen = (ConvertMessage)request;
            return Task.FromResult<IpcMessage>(new ResultMessage { OutputBytes = 0 });
        }
    }

    private readonly TempFolder _root = new();

    public void Dispose() => _root.Dispose();

    private static ModuleManifest Manifest(string id, string version = "1.0.0") => ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes($$$"""
        {"id":"{{{id}}}","version":"{{{version}}}","protocol":1,"worker":"w",
         "formats":{"png":{"category":"image","read":true,"write":true}},"pairs":[],"options":{}}
        """));

    [Fact]
    public void Hello_declares_exactly_the_manifests_that_ship_and_each_has_an_engine()
    {
        var registry = EngineRegistry.CreateBuiltin(); // throws if a manifest has no engine

        var onDisk = ModuleCatalog.LoadFolder(ModuleCatalogTests.ShippedModules).Manifests;
        Assert.Equal(onDisk.Select(m => (m.Id, m.Version)), registry.Modules.Select(m => (m.Id, m.Version)));
        Assert.Equal(["images"], registry.Modules.Select(m => m.Id)); // data and text have no engine yet, so they are not declared
    }

    [Fact]
    public void A_Module_with_a_manifest_and_no_engine_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new EngineRegistry([Manifest("images"), Manifest("data")],
            new Dictionary<string, IRequestHandler> { ["images"] = new NoEngine() }));
    }

    [Fact]
    public void An_engine_with_no_manifest_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new EngineRegistry([Manifest("images")],
            new Dictionary<string, IRequestHandler> { ["images"] = new NoEngine(), ["text"] = new NoEngine() }));
    }

    [Fact]
    public async Task A_request_for_a_pair_the_manifests_do_not_offer_is_E_FORMAT()
    {
        var registry = new EngineRegistry([Manifest("images")], new Dictionary<string, IRequestHandler> { ["images"] = new NoEngine() });

        var answer = await registry.HandleAsync(FrameTests.ConvertSample(), CancellationToken.None);

        Assert.Equal(ErrorCode.Format, Assert.IsType<ErrorMessage>(answer).Code);
    }

    private static ModuleManifest WithOptions() => ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes("""
        {"id":"images","version":"1.0.0","protocol":1,"worker":"w",
         "formats":{"png":{"category":"image","read":true,"write":true},"webp":{"category":"image","read":true,"write":true}},
         "pairs":[{"from":"png","to":"webp","options":["quality","maxSize"]}],
         "options":{"quality":{"type":"int","min":1,"max":100,"default":82,"control":"slider","label":"o.q"},
                    "maxSize":{"type":"int","min":16,"max":16384,"control":"number","label":"o.m"}}}
        """));

    private static ConvertMessage ConvertWith(params (string Key, int Value)[] options) =>
        FrameTests.ConvertSample() with { Options = options.ToDictionary(o => o.Key, o => JsonSerializer.SerializeToElement(o.Value)) };

    [Fact]
    public async Task A_value_the_manifest_refuses_is_E_UNSUPPORTED_OPTION_and_the_engine_is_never_called()
    {
        var engine = new Recording();
        var registry = new EngineRegistry([WithOptions()], new Dictionary<string, IRequestHandler> { ["images"] = engine });

        foreach (var request in new[] { ConvertWith(("quality", 101)), ConvertWith(("maxSize", 15)), ConvertWith(("sharpen", 1)) })
        {
            var answer = await registry.HandleAsync(request, CancellationToken.None);
            Assert.Equal(ErrorCode.UnsupportedOption, Assert.IsType<ErrorMessage>(answer).Code);
        }

        Assert.Null(engine.Seen);
    }

    [Fact]
    public async Task The_engine_receives_the_values_with_the_manifest_defaults_filled_in()
    {
        var engine = new Recording();
        var registry = new EngineRegistry([WithOptions()], new Dictionary<string, IRequestHandler> { ["images"] = engine });

        await registry.HandleAsync(ConvertWith(("maxSize", 800)), CancellationToken.None);

        Assert.Equal(82, engine.Seen!.Options["quality"].GetInt32()); // from the manifest, not from the engine
        Assert.Equal(800, engine.Seen.Options["maxSize"].GetInt32());
    }

    // --- the Core checks the Hello against the manifests it read from disk (addition 4 of the approved plan) ---

    private async Task<(RequestOutcome Outcome, BuiltinWorkerTests.NoLog Log)> RunAgainstDiskManifestAsync(string id, string version)
    {
        var folder = _root.Combine("modules", id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "module.json"), File.ReadAllText(Path.Combine(ModuleCatalogTests.ShippedModules, "images", "module.json"))
            .Replace("\"id\": \"images\"", $"\"id\": \"{id}\"", StringComparison.Ordinal)
            .Replace("\"version\": \"1.0.0\"", $"\"version\": \"{version}\"", StringComparison.Ordinal));
        var log = new BuiltinWorkerTests.NoLog();
        var launcher = new ProcessLauncher(BuiltinWorkerTests.BuiltinExe);
        var session = new WorkerSession(launcher, ModuleCatalog.LoadFolder(_root.Combine("modules")), log, WatchdogTimes.Default);

        var outcome = await session.RunAsync(FrameTests.ConvertSample(), new RequestOptions { Timeout = TimeSpan.FromSeconds(30) }, null, TestContext.Current.CancellationToken);

        Assert.True(launcher.LastWorkerEnded);
        return (outcome, log);
    }

    [Fact]
    public async Task A_Hello_that_matches_the_manifest_on_disk_is_accepted()
    {
        var (outcome, _) = await RunAgainstDiskManifestAsync("images", "1.0.0");

        Assert.Equal(ErrorCode.Io, outcome.Error); // the request was served: the engine ran and found no file behind the handle
        Assert.Null(outcome.Reason);
    }

    [Theory]
    [InlineData("images", "1.0.1")] // the manifest on disk was changed after the build
    [InlineData("pictures", "1.0.0")] // another Module id
    public async Task A_Hello_that_differs_from_the_manifest_on_disk_ends_the_request_with_E_PROTOCOL_and_no_conversion(string id, string version)
    {
        var (outcome, log) = await RunAgainstDiskManifestAsync(id, version);

        Assert.Equal(ErrorCode.Protocol, outcome.Error);
        Assert.Equal(ProtocolReason.BadValue, outcome.Reason);
        Assert.Equal(IpcPhase.AwaitHello, outcome.Phase);
        Assert.Null(outcome.Answer); // no request was ever sent to the Worker
        Assert.Single(log.Events);
    }
}
