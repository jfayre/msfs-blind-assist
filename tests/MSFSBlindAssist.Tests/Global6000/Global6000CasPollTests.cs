// The CAS client's poll handling: the tracker is told to start over (Reconnected) only when the
// agent's subscription is new (a new view, a reloaded view or flight), never when BA's own
// connection blinked and found the same subscription, or a message posted in the gap is lost (G6K-7).

using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.Global6000;

public class Global6000CasPollTests
{
    private static string Poll(string inst, long seq, string active = "[]")
        => $"{{\"ok\":true,\"inst\":\"{inst}\",\"seq\":{seq},\"active\":{active}}}";

    private sealed class Counts
    {
        public int Resets, Lists;
        public Counts(CoherentGlobal6000CasClient c)
        {
            c.Reconnected += () => Resets++;
            c.ListReceived += _ => Lists++;
        }
    }

    [Fact]
    public void TheFirstSubscription_StartsOver()
    {
        using var c = new CoherentGlobal6000CasClient();
        var n = new Counts(c);
        c.ProcessPoll(Poll("a", 1));
        Assert.Equal(1, n.Resets);
        Assert.Equal(1, n.Lists);
    }

    [Fact]
    public void TheSameSubscriptionAfterAGap_DoesNotStartOver()
    {
        using var c = new CoherentGlobal6000CasClient();
        var n = new Counts(c);
        c.ProcessPoll(Poll("a", 1));
        int before = n.Resets;
        c.SocketReinstalled();                 // BA's connection blinked; the agent kept its state
        c.ProcessPoll(Poll("a", 6, "[{\"uuid\":\"cas-hyd-caution-r-hyd-sov-fail\",\"priority\":1}]"));
        Assert.Equal(before, n.Resets);
        Assert.Equal(2, n.Lists);
    }

    [Fact]
    public void ANewSubscription_StartsOver()
    {
        using var c = new CoherentGlobal6000CasClient();
        var n = new Counts(c);
        c.ProcessPoll(Poll("a", 9));
        c.ProcessPoll(Poll("b", 1));           // the view reloaded: new state, counter from 1
        Assert.Equal(2, n.Resets);
        Assert.Equal(2, n.Lists);
    }

    [Fact]
    public void AnUnchangedCounter_RaisesNothing()
    {
        using var c = new CoherentGlobal6000CasClient();
        var n = new Counts(c);
        c.ProcessPoll(Poll("a", 1));
        c.ProcessPoll(Poll("a", 1));
        Assert.Equal(1, n.Lists);
    }

    // The radar and transponder mirrors (G6K-8) reach the aircraft only while the agent answers:
    // BA refuses their writes when no good poll came for AliveMs.
    [Fact]
    public void IsAlive_FollowsTheLastGoodPoll()
    {
        long now = 1_000_000;
        using var c = new CoherentGlobal6000CasClient { Ticks = () => now };
        Assert.False(c.IsAlive);
        c.ProcessPoll(Poll("a", 1));
        Assert.True(c.IsAlive);
        now += CoherentGlobal6000CasClient.AliveMs - 1;
        Assert.True(c.IsAlive);
        c.ProcessPoll("{\"ok\":false}");
        now += 2;
        Assert.False(c.IsAlive);
    }
}
