using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// A CAS message's spoken words come from its uuid (cas-&lt;system&gt;-&lt;level&gt;-&lt;words&gt;), which
/// rebuilds the displayed text for 678 of the core's 689 messages (measured 2026-12-12); the level
/// spoken comes from the priority the aircraft sends, 0 warning to 3 status.
/// </summary>
public sealed class Global6000CasTests
{
    [Theory]
    [InlineData("cas-hyd-caution-r-hyd-sov-fail", "R HYD SOV FAIL")]
    [InlineData("cas-flt_ctrl-advisory-splrs-stab-bit", "SPLRS STAB BIT")]
    [InlineData("cas-power_plant-status-l-eng-shutdown", "L ENG SHUTDOWN")]
    [InlineData("cas-air_cond_press-advisory-set-ldg-elev", "SET LDG ELEV")]
    public void Words_ComeFromTheUuid(string uuid, string words) => Assert.Equal(words, Global6000Cas.WordsFor(uuid));

    [Theory]
    [InlineData("something-else")]
    [InlineData("cas-hyd-r-hyd-sov-fail")]
    public void Words_FallBackToTheUuid(string uuid) => Assert.Equal(uuid, Global6000Cas.WordsFor(uuid));

    [Theory]
    [InlineData(0, "Warning: ENG FIRE")]
    [InlineData(1, "Caution: ENG FIRE")]
    [InlineData(2, "Advisory: ENG FIRE")]
    [InlineData(3, "Status: ENG FIRE")]
    [InlineData(7, "Status: ENG FIRE")]
    public void Line_NamesTheLevel(int priority, string line)
        => Assert.Equal(line, Global6000Cas.Line(Global6000Cas.From("cas-power_plant-warning-eng-fire", priority)));

    [Fact]
    public void MuteKeys_AreOnePerLevel()
        => Assert.Equal(4, Enum.GetValues<Global6000CasLevel>().Select(Global6000Cas.MuteKeyFor).Distinct().Count());

    // An interrupting announcement cuts off the one before it: only the first warning of a list may
    // interrupt, or two warnings posting together leave the pilot hearing only the last.
    [Fact]
    public void Speech_OnlyTheFirstWarningInterrupts()
    {
        var spoken = new[]
        {
            Global6000Cas.From("cas-power_plant-warning-r-eng-fire", 0),
            Global6000Cas.From("cas-power_plant-warning-l-eng-fire", 0),
            Global6000Cas.From("cas-hyd-caution-r-hyd-sov-fail", 1),
        };
        Assert.Equal(
            [("Warning: R ENG FIRE", true), ("Warning: L ENG FIRE", false), ("Caution: R HYD SOV FAIL", false)],
            Global6000Cas.Speech(spoken));
    }

    [Fact]
    public void Speech_WithNoWarning_NothingInterrupts()
        => Assert.All(Global6000Cas.Speech([Global6000Cas.From("cas-hyd-caution-r-hyd-sov-fail", 1)]), s => Assert.False(s.Immediate));
}
