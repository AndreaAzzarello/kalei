using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;
using System.Text.Json;
using Kalei.Platform.Windows;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>
/// The App as it ships: published trimmed, ReadyToRun and self-contained, with warnings as errors. It must start, draw its second frame, finish its
/// start-up work and close by itself (the measuring switch of ticket 10a, criterion 8), and the English and Italian strings must be inside it (criterion 5).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PublishedAppTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "kalei-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a scanner may hold a file for a moment; the system temp folder is cleaned anyway
        }
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Kalei.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("Kalei.slnx not found above the test folder.");
    }

    private static async Task PublishAsync(string project, string output)
    {
        var publish = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in new[] { "publish", Path.Combine(RepositoryRoot(), project), "-c", "Release", "-r", "win-x64", "--self-contained", "-p:TreatWarningsAsErrors=true", "-o", output })
        {
            publish.ArgumentList.Add(argument);
        }

        using var build = Process.Start(publish)!;
        var text = build.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = build.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await build.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(build.ExitCode == 0, $"dotnet publish of {project} failed:\n" + await text + await errors);
    }

    [Fact]
    public async Task The_published_App_starts_draws_and_closes_itself_with_both_languages_inside()
    {
        // The sandbox set-up and the clean-up work on worker\ next to the App (owner decision, ticket 10a). The Worker itself is not published here: a second
        // trimmed publish would load the runner's two cores for a minute, and the IPC tests with short watchdogs run in parallel with this one.
        await PublishAsync(Path.Combine("src", "Kalei.App"), _folder);
        Directory.CreateDirectory(Path.Combine(_folder, "worker"));
        // Portable: the data (journal) is under this folder, never in the real %LOCALAPPDATA% of whoever runs the test.
        await File.WriteAllTextAsync(Path.Combine(_folder, WindowsInstallerLayout.PortableMarker), string.Empty, TestContext.Current.CancellationToken);

        var exe = Path.Combine(_folder, "Kalei.App.exe");
        using (var reader = new PEReader(File.OpenRead(Path.Combine(_folder, "Kalei.App.dll"))))
        {
            var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(reader);
            var resources = metadata.ManifestResources.Select(r => metadata.GetString(metadata.GetManifestResource(r).Name)).ToList();
            Assert.Contains("Kalei.App.Strings.en.txt", resources);
            Assert.Contains("Kalei.App.Strings.it.txt", resources);
        }

        var marks = Path.Combine(_folder, "marks.jsonl");
        try
        {
            using var app = Process.Start(new ProcessStartInfo(exe, ["--startup-marks", marks]) { UseShellExecute = false })!;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(90));
            try
            {
                await app.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                app.Kill(entireProcessTree: true);
                Assert.Fail("The published App did not close itself within 90 s.");
            }

            Assert.Equal(0, app.ExitCode);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(marks, TestContext.Current.CancellationToken));
            var times = report.RootElement.GetProperty("marks");
            Assert.True(times.GetProperty("frame2").GetDouble() > times.GetProperty("opened").GetDouble());
            Assert.True(times.TryGetProperty("ready", out _));
        }
        finally
        {
            // The first start made the AppContainer profile of the Worker: take it away, as the uninstaller does.
            using var clean = Process.Start(new ProcessStartInfo(exe, ["--remove-sandbox"]) { UseShellExecute = false })!;
            await clean.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, clean.ExitCode);
        }
    }
}
