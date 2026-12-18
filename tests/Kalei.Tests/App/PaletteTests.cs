using Kalei.App;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 4 and the accessibility line: the contrasts of the design brief, computed, in both themes.</summary>
public sealed class PaletteTests
{
    public static TheoryData<string, bool> Accents() => new() { { "image", false }, { "image", true }, { "document", false }, { "document", true }, { "spreadsheet", false }, { "spreadsheet", true }, { "other", false }, { "other", true } };

    [Theory]
    [MemberData(nameof(Accents))]
    public void An_accent_reads_on_the_background_and_carries_the_button_text(string category, bool dark)
    {
        var accent = Palette.Accent(category, dark);

        Assert.True(Palette.Contrast(accent, Palette.Bg(dark)) >= 4.5, "accent on bg");
        Assert.True(Palette.Contrast(accent, Palette.Surface(dark)) >= 4.5, "accent on surface");
        Assert.True(Palette.Contrast(Palette.OnAccent(dark), accent) >= 4.5, "button text on accent");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_and_muted_text_read_on_the_background_and_on_the_card(bool dark)
    {
        foreach (var ground in new[] { Palette.Bg(dark), Palette.Surface(dark) })
        {
            Assert.True(Palette.Contrast(Palette.Text(dark), ground) >= 4.5);
            Assert.True(Palette.Contrast(Palette.Muted(dark), ground) >= 4.5);
            Assert.True(Palette.Contrast(Palette.Error(dark), ground) >= 4.5);
        }
    }

    [Fact]
    public void An_unknown_Category_gets_the_neutral_accent()
    {
        Assert.Equal(Palette.Accent("other", false), Palette.Accent("audio", false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_outline_of_a_Slice_is_a_graphic_of_at_least_3_to_1_on_both_grounds_and_stays_discreet(bool dark)
    {
        var outline = Palette.Outline(dark);

        Assert.True(Palette.Contrast(outline, Palette.Surface(dark)) >= 3, "outline on surface");
        var onBg = Palette.Contrast(outline, Palette.Bg(dark));
        Assert.InRange(onBg, 3.2, 3.6); // owner's range: a 1 px border at 6:1 or more would make eight Slices heavy
        Assert.Equal(255, outline.A); // full colour: the ratio holds only without opacity
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("WebP")]
    public void A_Format_label_is_upper_case_because_the_font_subset_has_only_capitals(string id)
    {
        Assert.Equal(id.ToUpperInvariant(), Kalei.App.Localizer.FormatName(id));
    }
}
