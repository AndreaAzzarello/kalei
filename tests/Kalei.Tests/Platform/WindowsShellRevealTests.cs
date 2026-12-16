using System.Runtime.Versioning;
using Kalei.Platform.Windows;
using Xunit;

namespace Kalei.Tests.Platform;

[SupportedOSPlatform("windows")]
public sealed class WindowsShellRevealTests
{
    [Fact]
    public void A_path_that_does_not_exist_does_nothing_and_throws_nothing()
    {
        // No Explorer window is opened: the shell cannot resolve the item. The real selection is looked at by eye (a dialog would block a test run).
        var gone = Path.Combine(Path.GetTempPath(), "kalei-no-such-folder-" + Guid.NewGuid().ToString("N"), "a, \"quoted\" name.webp");

        var error = Record.Exception(() => new WindowsShellReveal().Reveal(gone));

        Assert.Null(error);
    }
}
