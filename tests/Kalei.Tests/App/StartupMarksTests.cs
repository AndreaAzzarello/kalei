using System.Text.Json;
using Kalei.App;
using Kalei.Tests.Platform;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 8: the measuring switch is the only thing that makes the shipped App write a report, and the report holds times and nothing else.</summary>
public sealed class StartupMarksTests : IDisposable
{
    private readonly TempFolder _root = new();

    public void Dispose()
    {
        StartupMarks.OutputFile = null;
        _root.Dispose();
    }

    [Fact]
    public void The_report_is_asked_for_by_one_argument_and_a_file_only()
    {
        Assert.Equal("out.jsonl", StartupMarks.FileFrom(["--startup-marks", "out.jsonl"]));
        Assert.Null(StartupMarks.FileFrom([]));
        Assert.Null(StartupMarks.FileFrom(["--startup-marks"]));
        Assert.Null(StartupMarks.FileFrom(["--startup-marks", ""]));
        Assert.Null(StartupMarks.FileFrom(["--remove-sandbox"]));
    }

    [Fact]
    public void Without_the_switch_nothing_is_written()
    {
        StartupMarks.OutputFile = null;

        Assert.False(StartupMarks.WriteReport("shipped"));
    }

    [Fact]
    public void The_report_is_one_JSON_line_of_times_with_no_path_in_it()
    {
        var file = _root.Combine("SecretClientFolder", "marks.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        StartupMarks.OutputFile = file;
        StartupMarks.Reset(); // the windows other tests open fill the table of 16 marks
        StartupMarks.Mark("testmark");

        Assert.True(StartupMarks.WriteReport("shipped"));

        var text = File.ReadAllText(file);
        Assert.Single(text.TrimEnd().Split('\n'));
        using var json = JsonDocument.Parse(text);
        Assert.Equal("shipped", json.RootElement.GetProperty("build").GetString());
        Assert.True(json.RootElement.GetProperty("marks").GetProperty("testmark").GetDouble() > 0);
        Assert.DoesNotContain("SecretClientFolder", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
    }
}
