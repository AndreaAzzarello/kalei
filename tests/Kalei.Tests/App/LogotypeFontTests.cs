using Avalonia;
using Avalonia.Media;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 10a, criterion 8's risk: the logotype is set in the embedded Bricolage Grotesque, not in a fallback (a wrong family name falls back with no error).</summary>
public sealed class LogotypeFontTests
{
    private static GlyphTypeface? Resolve(FontFamily family)
    {
        var ok = FontManager.Current.TryGetGlyphTypeface(new Typeface(family, FontStyle.Normal, FontWeight.SemiBold), out var glyphs);
        return ok ? glyphs : null;
    }

    [Fact]
    public Task The_logotype_resolves_to_the_embedded_font_and_holds_every_letter_of_kalei() => HeadlessApp.RunAsync(() =>
    {
        var family = (FontFamily)Application.Current!.Resources["LogoFont"]!;

        var glyphs = Resolve(family);

        Assert.NotNull(glyphs);
        Assert.Contains("Bricolage Grotesque", glyphs.FamilyName, StringComparison.Ordinal);
        foreach (var letter in "kalei")
        {
            Assert.True(glyphs.CharacterToGlyphMap.TryGetGlyph(letter, out var glyph) && glyph != 0, $"no glyph for {letter}");
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task A_wrong_family_name_does_not_give_the_font_so_the_test_above_can_fail() => HeadlessApp.RunAsync(() =>
    {
        var glyphs = Resolve(new FontFamily("avares://Kalei.App/Assets/Fonts#Bricolage Grotesk"));

        Assert.True(glyphs is null || !glyphs.FamilyName.Contains("Bricolage", StringComparison.Ordinal));
        return Task.CompletedTask;
    });
}
