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

    // --startup-marks and --drag-marks write through the same method. A folder as the file is refused to every user, an administrator included.
    [Fact]
    public void A_report_that_cannot_be_written_does_not_throw() => Assert.False(StartupMarks.WriteReport("shipped-drag", _root.Path));

    [Fact]
    public void The_drag_report_is_asked_for_by_its_own_argument_and_a_file_only()
    {
        Assert.Equal("drag.jsonl", StartupMarks.DragFileFrom(["--drag-marks", "drag.jsonl"]));
        Assert.Null(StartupMarks.DragFileFrom([]));
        Assert.Null(StartupMarks.DragFileFrom(["--drag-marks"]));
        Assert.Null(StartupMarks.DragFileFrom(["--drag-marks", ""]));
        Assert.Null(StartupMarks.DragFileFrom(["--startup-marks", "out.jsonl"]));
        Assert.Null(StartupMarks.FileFrom(["--drag-marks", "drag.jsonl"])); // neither switch starts the other measure
    }

    [Fact]
    public Task The_first_drag_over_the_window_writes_its_marks_once_and_only_when_asked() => HeadlessApp.RunAsync(async () =>
    {
        var file = _root.Combine("SecretClientFolder", "drag.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        StartupMarks.Reset();
        var (window, _) = await WindowFixture.OpenAsync(560, 640, "en", null, dragMarks: file);
        var sample = Path.Combine(_root.Combine("SecretClientFolder"), "holiday.png");
        File.Copy(Samples.Path("png/valid.png"), sample);
        var data = FakeStorage.Drag(await FakeStorage.FileAsync(window, sample));
        Avalonia.Headless.HeadlessWindowExtensions.DragDrop(window, new Avalonia.Point(280, 320), Avalonia.Input.Raw.RawDragEventType.DragEnter, data, Avalonia.Input.DragDropEffects.Copy, Avalonia.Input.RawInputModifiers.None);

        // Two frames after the first drag-enter; the 60 s is only the watchdog of a broken build.
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!File.Exists(file) && DateTime.UtcNow < until)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        window.Close();
        var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        var marks = JsonDocument.Parse(text).RootElement.GetProperty("marks");
        Assert.True(marks.GetProperty("dragEnter").GetDouble() <= marks.GetProperty("dragFrame1").GetDouble());
        Assert.True(marks.GetProperty("dragFrame1").GetDouble() <= marks.GetProperty("dragFrame2").GetDouble());
        Assert.DoesNotContain("SecretClientFolder", text);
        Assert.DoesNotContain("holiday", text);
    });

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

    [Theory]
    [InlineData(true, "--ask-on-conflict")]
    [InlineData(false)]
    [InlineData(false, "--ask")]
    [InlineData(false, "--startup-marks", "marks.json")]
    public void The_ask_on_conflict_argument_is_found_only_when_it_is_there(bool expected, params string[] args) =>
        Assert.Equal(expected, StartupMarks.AskOnConflictFrom(args));
}
