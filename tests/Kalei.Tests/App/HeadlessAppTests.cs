using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>
/// Guard for the helper every window test runs through. Until ticket 10b it returned as soon as the body reached its first await, so a window
/// test passed whatever it asserted afterwards (an <c>Assert.Fail</c> as the first line passed too).
/// </summary>
public sealed class HeadlessAppTests
{
    [Fact]
    public async Task A_failure_inside_the_body_reaches_the_test()
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(() => HeadlessApp.RunAsync(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("guard");
        }));

        Assert.Contains("guard", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_before_the_first_await_reaches_the_test_too()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => HeadlessApp.RunAsync(() => throw new InvalidOperationException("guard")));
        await Assert.ThrowsAnyAsync<Exception>(() => HeadlessApp.RunAsync(async () =>
        {
            Assert.Fail("guard");
            await Task.CompletedTask;
        }));
    }

    [Fact]
    public async Task The_body_has_finished_when_RunAsync_returns()
    {
        var finished = false;

        await HeadlessApp.RunAsync(async () =>
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            finished = true;
        });

        Assert.True(finished);
    }

    [Fact]
    public Task After_Settle_a_direct_hit_test_answers_for_the_scrolled_layout() => HeadlessApp.RunAsync(() =>
    {
        var button = new Button { Content = "target", Height = 40, Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 900 }, button } } };
        var window = new Window { Width = 300, Height = 200, Content = scroll };
        window.Show();
        try
        {
            HeadlessApp.Settle(window);
            scroll.Offset = new Vector(0, 1000); // the focus bringing a control into view does this: layout moves, no frame has been drawn yet
            window.UpdateLayout();

            HeadlessApp.Settle(window);
            var centre = button.TranslatePoint(new Point(45, 20), window)!.Value;
            var hit = (Visual)window.InputHitTest(centre)!;
            Assert.Contains(button, hit.GetSelfAndVisualAncestors());
        }
        finally
        {
            window.Close();
        }

        return Task.CompletedTask;
    });

    [Fact]
    public async Task The_value_form_returns_the_value_and_propagates_failures()
    {
        Assert.Equal(5, await HeadlessApp.RunAsync(async () =>
        {
            await Task.Yield();
            return 5;
        }));
        await Assert.ThrowsAnyAsync<Exception>(() => HeadlessApp.RunAsync<int>(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("guard");
        }));
    }
}
