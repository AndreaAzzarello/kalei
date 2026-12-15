using System.Text.RegularExpressions;
using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 5: every string is a keyed resource with English and Italian text.</summary>
public sealed partial class LocalizerTests
{
    [Fact]
    public void English_and_Italian_have_exactly_the_same_keys()
    {
        var en = Localizer.Load("en");
        var it = Localizer.Load("it");

        Assert.Empty(en.Keys.Except(it.Keys));
        Assert.Empty(it.Keys.Except(en.Keys));
        Assert.NotEmpty(en);
    }

    [Fact]
    public void Both_languages_fill_in_the_same_places_and_no_text_is_empty()
    {
        var en = Localizer.Load("en");
        var it = Localizer.Load("it");

        foreach (var (key, text) in en)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.False(string.IsNullOrWhiteSpace(it[key]), key);
            Assert.Equal(Places(text), Places(it[key]));
        }
    }

    [Theory]
    [InlineData("it", "Converti")]
    [InlineData("en", "Convert")]
    [InlineData("fr", "Convert")]
    [InlineData("it-IT", "Converti")]
    [InlineData("", "Convert")]
    public void The_system_language_is_used_and_English_is_the_fallback(string system, string expected) =>
        Assert.Equal(expected, new Localizer(system)["action.convert"]);

    [Fact]
    public void A_text_is_filled_in_with_its_places()
    {
        var text = new Localizer("en").Format("notice.mismatch", "PNG", "JPG");

        Assert.Equal("This looks like PNG, not JPG.", text);
    }

    [Fact]
    public void An_unknown_key_shows_itself_so_that_the_gap_is_seen()
    {
        Assert.Equal("no.such.key", new Localizer("en")["no.such.key"]);
    }

    [Fact]
    public void Sizes_follow_the_language()
    {
        Assert.Equal("1.5 MB", new Localizer("en").Size(1_572_864));
        Assert.Equal("1,5 MB", new Localizer("it").Size(1_572_864));
        Assert.Equal("512 B", new Localizer("en").Size(512));
    }

    private static string Places(string text) => string.Join(",", PlaceRegex().Matches(text).Select(m => m.Value).Order());

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceRegex();
}
