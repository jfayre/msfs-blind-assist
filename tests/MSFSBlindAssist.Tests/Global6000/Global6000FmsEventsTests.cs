using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>What the Global's FMS says without the window open: EXEC pending, its messages, the scratchpad's reply.</summary>
public class Global6000FmsEventsTests
{
    private static Global6000FmsEvents.FmsState State(bool exec = false, string? pilot = null, string? copilot = null, params string[] messages)
        => new(exec, pilot, copilot, messages);

    [Fact]
    public void FirstState_IsSilent()
    {
        var e = new Global6000FmsEvents();
        Assert.Empty(e.Take(State(exec: true, pilot: "INVALID ENTRY", messages: "NO FLIGHT PLAN")));
    }

    [Fact]
    public void ExecPending_SpeaksOnTheRise_Only()
    {
        var e = new Global6000FmsEvents();
        e.Take(State());
        Assert.Equal(new[] { "Flight plan modified, EXEC to confirm" }, e.Take(State(exec: true)));
        Assert.Empty(e.Take(State(exec: true)));
        Assert.Empty(e.Take(State()));
        Assert.Equal(new[] { "Flight plan modified, EXEC to confirm" }, e.Take(State(exec: true)));
    }

    [Fact]
    public void ScratchpadMessage_IsSpokenOnce()
    {
        var e = new Global6000FmsEvents();
        e.Take(State());
        Assert.Equal(new[] { "INVALID ENTRY" }, e.Take(State(pilot: "INVALID ENTRY")));
        Assert.Empty(e.Take(State(pilot: "INVALID ENTRY")));
        Assert.Empty(e.Take(State(pilot: "")));
        Assert.Equal(new[] { "INVALID ENTRY" }, e.Take(State(pilot: "INVALID ENTRY")));
        Assert.Equal(new[] { "NOT IN DATABASE" }, e.Take(State(pilot: "INVALID ENTRY", copilot: "NOT IN DATABASE")));
    }

    // The FMS window reads the scratchpad message as its own alert: never say it twice.
    [Fact]
    public void ScratchpadMessage_IsLeftToTheWindow_WhileItIsOpen()
    {
        var e = new Global6000FmsEvents();
        e.Take(State());
        Assert.Empty(e.Take(State(pilot: "INVALID ENTRY"), windowShown: true));
        Assert.Empty(e.Take(State(pilot: "INVALID ENTRY")));
        Assert.Equal(new[] { Global6000FmsEvents.ExecPendingLine }, e.Take(State(exec: true, pilot: "INVALID ENTRY"), windowShown: true));
    }

    [Fact]
    public void NewFmsMessage_IsSpoken_OldOnesAreNot()
    {
        var e = new Global6000FmsEvents();
        e.Take(State(messages: "NO FLIGHT PLAN"));
        Assert.Equal(new[] { "FMS message: CHECK SPEEDS" }, e.Take(State(messages: new[] { "NO FLIGHT PLAN", "CHECK SPEEDS" })));
        Assert.Empty(e.Take(State(messages: "CHECK SPEEDS")));
        Assert.Equal(new[] { "FMS message: NO FLIGHT PLAN" }, e.Take(State(messages: new[] { "CHECK SPEEDS", "NO FLIGHT PLAN" })));
    }

    [Fact]
    public void Reset_MakesTheNextStateABaseline()
    {
        var e = new Global6000FmsEvents();
        e.Take(State());
        e.Reset();
        Assert.Empty(e.Take(State(exec: true, pilot: "INVALID ENTRY", messages: "CHECK SPEEDS")));
        Assert.Empty(e.Take(State(exec: true, pilot: "INVALID ENTRY", messages: "CHECK SPEEDS")));
    }
}
