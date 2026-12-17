using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The EMS test announcements: "Fire test running", "Fire test ended". Measured 2026-12-16 on aircraft 1.0.3:
/// L:INI_EMS_TEST_ACTIVE holds the running test's id (0 none), and L:INI_EMS_TEST_ENDED_SEQ steps when a test
/// ends, with L:INI_EMS_TEST_ENDED_ID naming it.
/// </summary>
public class Global6000EmsTestsTests
{
    [Fact]
    public void FirstReadings_AreSilent()
    {
        var t = new Global6000EmsTests();
        Assert.Null(t.OnActive(1));
        Assert.Null(t.OnEnded(4, 1));
    }

    [Fact]
    public void ActiveBecomesOne_SaysFireTestRunning()
    {
        var t = new Global6000EmsTests();
        t.OnActive(0);
        Assert.Equal("Fire test running", t.OnActive(1));
    }

    [Fact]
    public void ActiveBackToZero_SaysNothing()
    {
        var t = new Global6000EmsTests();
        t.OnActive(0);
        t.OnActive(1);
        Assert.Null(t.OnActive(0));
        Assert.Null(t.OnActive(0));
    }

    [Fact]
    public void EndedSeqMoves_SaysTheEndedTestsName()
    {
        var t = new Global6000EmsTests();
        t.OnEnded(0, 0);
        Assert.Equal("Fire test ended", t.OnEnded(1, 1));
        Assert.Equal("RAT test ended", t.OnEnded(2, 7));
    }

    [Fact]
    public void UnknownId_SaysTestRunningWithoutAName()
    {
        var t = new Global6000EmsTests();
        t.OnActive(0);
        Assert.Equal("EMS test running", t.OnActive(9));
        t.OnEnded(0, 0);
        Assert.Equal("EMS test ended", t.OnEnded(1, 0));
    }

    [Fact]
    public void SameSeq_SaysNothing()
    {
        var t = new Global6000EmsTests();
        t.OnEnded(3, 1);
        Assert.Null(t.OnEnded(3, 1));
        Assert.Null(t.OnEnded(3, 2));
    }

    [Fact]
    public void Reset_SeedsSilentlyAgain()
    {
        var t = new Global6000EmsTests();
        t.OnActive(0);
        t.OnEnded(1, 1);
        t.Reset();
        Assert.Null(t.OnActive(1));
        Assert.Null(t.OnEnded(2, 1));
    }

    [Theory]
    [InlineData(1, "Fire test")]
    [InlineData(2, "Stall test")]
    [InlineData(3, "Aural warning test 1")]
    [InlineData(4, "Aural warning test 2")]
    [InlineData(5, "Lamp test 1")]
    [InlineData(6, "Lamp test 2")]
    [InlineData(7, "RAT test")]
    [InlineData(0, null)]
    [InlineData(8, null)]
    public void Name_IsTheEmsRowsName(int id, string? name) => Assert.Equal(name, Global6000EmsTests.Name(id));
}
