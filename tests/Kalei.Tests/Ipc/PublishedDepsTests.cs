using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.Ipc;

/// <summary>
/// Ticket 14b: the SDK does not regenerate the manifest of a publish (<c>*.deps.json</c>) when only the trimmer's choice changes. A manifest
/// left by an earlier publish then lacks an assembly that is in the folder, the program cannot load it, and nothing says so at build time: a
/// Batch failed with E_CRASH on every file. Here the stale manifest is made by hand and the program is published again.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PublishedDepsTests : IDisposable
{
    private static readonly string[] Kinds = ["runtime", "native"];

    private readonly TempFolder _folder = new();

    public void Dispose()
    {
        try
        {
            _folder.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the build server or a scanner may still hold a file; the system temp folder is cleaned anyway
        }
    }

    [Theory]
    [InlineData("Kalei.App")]
    [InlineData("Kalei.Worker.Builtin")]
    public async Task Publishing_over_a_stale_manifest_lists_every_assembly_again(string project)
    {
        var output = _folder.Combine("out");
        await PublishAsync(project, output);

        // The stale manifest: the one the publish keeps between runs, with one assembly of the folder taken out of it.
        var kept = Assert.Single(Directory.GetFiles(_folder.Combine("artifacts", "obj"), project + ".deps.json", SearchOption.AllDirectories));
        var manifest = JsonNode.Parse(await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken))!;
        var removed = manifest["targets"]!.AsObject().SelectMany(t => t.Value!.AsObject())
            .Select(library => library.Value!["runtime"] as JsonObject)
            .First(files => files is not null && files.Any(f => Path.GetFileName(f.Key).StartsWith("System.", StringComparison.Ordinal)))!;
        removed.Remove(removed.First(f => Path.GetFileName(f.Key).StartsWith("System.", StringComparison.Ordinal)).Key);
        await File.WriteAllTextAsync(kept, manifest.ToJsonString(), TestContext.Current.CancellationToken);

        await PublishAsync(project, output);

        var listed = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(output, project + ".deps.json"), TestContext.Current.CancellationToken))!["targets"]!
            .AsObject().SelectMany(t => t.Value!.AsObject())
            .SelectMany(library => Kinds.SelectMany(kind => (library.Value![kind] as JsonObject)?.Select(f => Path.GetFileName(f.Key)) ?? []))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unlisted = Directory.GetFiles(output, "*.dll").Select(Path.GetFileName).Where(name => !listed.Contains(name!)).ToArray();
        Assert.True(unlisted.Length == 0, "in the folder but not in the manifest: " + string.Join(", ", unlisted));
    }

    private async Task PublishAsync(string project, string output)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in new[]
        {
            "publish", Path.Combine(PublishedWorkerTests.RepositoryRoot(), "src", project), "-c", "Release", "-r", "win-x64", "--self-contained",
            "--artifacts-path", _folder.Combine("artifacts"), "-o", output,
        })
        {
            info.ArgumentList.Add(argument);
        }

        using var publish = Process.Start(info)!;
        var log = publish.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = publish.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await publish.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(publish.ExitCode == 0, "dotnet publish failed:\n" + await log + await errors);
    }
}
