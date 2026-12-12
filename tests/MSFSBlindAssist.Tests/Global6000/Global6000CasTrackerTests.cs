using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// What BA speaks from the Global's displayed CAS list: each message new to the list, never one
/// clearing; the list found on connecting is taken silently; a message flapping back within 5 s is
/// not repeated; past three non-warnings in a burst the rest are summed in one line; warnings always
/// speak first; a level muted in Ctrl+M is neither spoken nor counted.
/// </summary>
public sealed class Global6000CasTrackerTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static (string, int) M(string uuid, int p) => (uuid, p);
    private static bool None(Global6000CasLevel _) => false;

    [Fact]
    public void TheFirstList_IsTakenSilently()
    {
        var t = new Global6000CasTracker();
        Assert.False(t.HasList);
        Assert.Empty(t.Update([M("cas-hyd-caution-l-hyd-sov-fail", 1)], T0, None));
        Assert.True(t.HasList);
    }

    [Fact]
    public void ANewMessage_Speaks_AndAClearedOneDoesNot()
    {
        var t = new Global6000CasTracker();
        t.Update([M("cas-hyd-caution-l-hyd-sov-fail", 1)], T0, None);
        var spoken = t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1)], T0.AddSeconds(1), None);
        Assert.Equal(["Caution: R HYD SOV FAIL"], spoken.Select(Global6000Cas.Line));
    }

    [Fact]
    public void Warnings_ComeFirst()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        var spoken = t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1), M("cas-power_plant-warning-r-eng-fire", 0)], T0.AddSeconds(1), None);
        Assert.Equal(Global6000CasLevel.Warning, spoken[0].Level);
        Assert.Equal(2, spoken.Count);
    }

    [Fact]
    public void ANewUuidWithTheSameWords_Speaks()
    {
        var t = new Global6000CasTracker();
        t.Update([M("cas-x-caution-eng-fail", 1)], T0, None);
        var spoken = t.Update([M("cas-x-warning-eng-fail", 0)], T0.AddSeconds(1), None);
        Assert.Equal(["Warning: ENG FAIL"], spoken.Select(Global6000Cas.Line));
    }

    [Fact]
    public void AFlappingMessage_IsNotRepeated()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1)], T0.AddSeconds(1), None);
        t.Update([], T0.AddSeconds(2), None);
        Assert.Empty(t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1)], T0.AddSeconds(3), None));
        t.Update([], T0.AddSeconds(4), None);
        Assert.Single(t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1)], T0.AddSeconds(20), None));
    }

    [Fact]
    public void ABurst_SpeaksThree_ThenOneSummary_AndWarningsStillSpeak()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        var list = Enumerable.Range(1, 8).Select(i => M($"cas-electrical-status-gen-{i}-off", 3)).ToList();
        list.Add(M("cas-power_plant-warning-r-eng-fire", 0));
        var spoken = t.Update(list, T0.AddSeconds(1), None);
        Assert.Equal(4, spoken.Count);                       // the warning + three
        Assert.Equal(Global6000CasLevel.Warning, spoken[0].Level);
        Assert.Null(t.TakeSummary(T0.AddSeconds(1.5)));
        Assert.Equal("5 more messages", t.TakeSummary(T0.AddSeconds(3)));
        Assert.Null(t.TakeSummary(T0.AddSeconds(4)));
    }

    [Fact]
    public void AfterABurstGoesQuiet_TheNextMessageSpeaks()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        var list = Enumerable.Range(1, 5).Select(i => M($"cas-electrical-status-gen-{i}-off", 3)).ToList();
        t.Update(list, T0.AddSeconds(1), None);
        t.TakeSummary(T0.AddSeconds(3));
        list.Add(M("cas-hyd-caution-r-hyd-sov-fail", 1));
        Assert.Single(t.Update(list, T0.AddSeconds(4), None));
    }

    [Fact]
    public void MutedMessages_AreNotCountedInTheSummary()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        var list = Enumerable.Range(1, 8).Select(i => M($"cas-electrical-status-gen-{i}-off", 3)).ToList();
        Assert.Empty(t.Update(list, T0.AddSeconds(1), l => l == Global6000CasLevel.Status));
        Assert.Null(t.TakeSummary(T0.AddSeconds(5)));
    }

    [Fact]
    public void Reset_MakesTheNextListABaselineAgain()
    {
        var t = new Global6000CasTracker();
        t.Update([], T0, None);
        t.Reset();
        Assert.False(t.HasList);
        Assert.Empty(t.Update([M("cas-hyd-caution-r-hyd-sov-fail", 1)], T0.AddSeconds(1), None));
    }

    [Fact]
    public void WindowText_GroupsByLevel()
    {
        var t = new Global6000CasTracker();
        t.Update([M("cas-flt_instr-status-hud-on", 3), M("cas-hyd-caution-r-hyd-sov-fail", 1), M("cas-hyd-caution-l-hyd-sov-fail", 1)], T0, None);
        Assert.Equal("Cautions (2):\n  R HYD SOV FAIL\n  L HYD SOV FAIL\nStatus (1):\n  HUD ON",
            Global6000CasTracker.WindowText(t.Current, t.HasList).Replace("\r\n", "\n"));
        Assert.Equal("No messages.", Global6000CasTracker.WindowText([], true));
        Assert.Equal("Waiting for the aircraft's messages.", Global6000CasTracker.WindowText([], false));
    }
}
