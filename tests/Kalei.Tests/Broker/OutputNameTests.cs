using Kalei.Core.Broker;
using Xunit;

namespace Kalei.Tests.Broker;

public sealed class OutputNameTests
{
    [Theory]
    [InlineData("photo.png", "photo")]
    [InlineData("a.tar.gz", "a.tar")]
    [InlineData("no extension", "no extension")]
    [InlineData(".hidden", ".hidden")]
    [InlineData("foto è 日本語 ü.JPG", "foto è 日本語 ü")]
    [InlineData("  spaced  name .png", "  spaced  name")]
    public void Stem_keeps_the_readable_name_without_the_extension(string source, string expected) =>
        Assert.Equal(expected, OutputName.Stem(source));

    [Theory]
    [InlineData(@"..\..\evil.png", "evil")]
    [InlineData("../../evil.png", "evil")]
    [InlineData(@"C:\Windows\evil.png", "evil")]
    [InlineData("a:b.png", "a_b")]
    [InlineData("a<b>c|d?e*f\"g.png", "a_b_c_d_e_f_g")]
    [InlineData("tab\there.png", "tab_here")]
    [InlineData("..", "output")]
    [InlineData("...png", "output")]
    [InlineData("", "output")]
    [InlineData("trailing dots...png", "trailing dots")]
    [InlineData("trailing. .png", "trailing")]
    public void Stem_cannot_leave_the_folder_or_end_in_a_dot_or_space(string source, string expected) =>
        Assert.Equal(expected, OutputName.Stem(source));

    [Theory]
    [InlineData("CON.png", "_CON")]
    [InlineData("con.png", "_con")]
    [InlineData("nul.tar.png", "_nul.tar")]
    [InlineData("COM1.png", "_COM1")]
    [InlineData("lpt9.png", "_lpt9")]
    [InlineData("COM\u00B9.png", "_COM\u00B9")]
    [InlineData("CONSOLE.png", "CONSOLE")]
    [InlineData("COM10.png", "COM10")]
    public void Stem_avoids_reserved_device_names(string source, string expected) =>
        Assert.Equal(expected, OutputName.Stem(source));

    [Fact]
    public void Stem_is_short_enough_for_any_candidate_to_fit_in_255_characters()
    {
        var stem = OutputName.Stem(new string('x', 400) + ".png");
        Assert.True(OutputName.Candidate(stem, "webp", 9999).Length <= 255);
        Assert.True(OutputName.Candidate(stem, "webp", 0).Length <= 255);
    }

    [Fact]
    public void Stem_never_cuts_a_surrogate_pair()
    {
        var stem = OutputName.Stem(string.Concat(Enumerable.Repeat("\U0001F600", 200)) + ".png");
        Assert.False(char.IsHighSurrogate(stem[^1]));
        Assert.True(stem.Length > 100);
    }

    [Fact]
    public void Candidate_counts_up_after_the_plain_name()
    {
        Assert.Equal("photo.webp", OutputName.Candidate("photo", "webp", 0));
        Assert.Equal("photo (1).webp", OutputName.Candidate("photo", "webp", 1));
        Assert.Equal("photo (12).webp", OutputName.Candidate("photo", "webp", 12));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".webp")]
    [InlineData("we/bp")]
    [InlineData("we bp")]
    public void Extension_comes_from_the_Format_id_only(string extension) =>
        Assert.Throws<ArgumentException>(() => OutputName.Candidate("photo", extension, 0));
}
