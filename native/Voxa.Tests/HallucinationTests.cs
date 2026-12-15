using Voxa;
using Xunit;

public class HallucinationTests
{
    static readonly string[] Hints = { "Claude Code", "n8n", "GoHighLevel" };

    [Theory]
    [InlineData("Claude Code. Claude Code. Claude Code. C 12")]
    [InlineData("Claude Code. Claude Code.")]
    [InlineData("Thanks for watching!")]
    [InlineData("Subtitles by the Amara.org community.")]
    [InlineData("you")]
    [InlineData("")]
    public void Junk(string s) => Assert.True(Hallucination.IsJunk(s, Hints));

    [Theory]
    [InlineData("Thank you.")]
    [InlineData("n8n GoHighLevel")]
    [InlineData("n8n")]
    [InlineData("Okay")]
    [InlineData("好")]
    [InlineData("Send the Claude Code update to n8n tomorrow.")]
    public void NotJunk(string s) => Assert.False(Hallucination.IsJunk(s, Hints));

    [Fact]
    public void StripsAppendedEcho() => Assert.Equal(
        "It needs something to make it look cleaner, if you know what I mean.",
        Hallucination.StripTrailingEcho(
            "It needs something to make it look cleaner, if you know what I mean. Claude Code. Claude Code. Claude Code. Claude Code. Claude Code. C 12",
            Hints));

    [Fact]
    public void KeepsSingleTrailingHint() =>
        Assert.Equal("Send it to Claude Code.", Hallucination.StripTrailingEcho("Send it to Claude Code.", Hints));

    [Fact]
    public void NoHintsUnchanged() =>
        Assert.Equal("Hello there. Hello there.", Hallucination.StripTrailingEcho("Hello there. Hello there.", new string[0]));
}
