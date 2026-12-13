using System.Globalization;
using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>The weather radar's BA-owned L:var mirror (G6K-8): written alone, never with an H: event.</summary>
public sealed class Global6000RadarTests : IDisposable
{
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _previousCulture;

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    public void WriteRpn_IsTheLvarAlone_Invariant(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        Assert.Equal("-2 (>L:MSFSBA_G6K_RADAR_GAIN_PILOT)", Global6000Radar.WriteRpn("MSFSBA_G6K_RADAR_GAIN_PILOT", -2));
        Assert.Equal("-1.5 (>L:MSFSBA_G6K_RADAR_TILT_COPILOT)", Global6000Radar.WriteRpn("MSFSBA_G6K_RADAR_TILT_COPILOT", -1.5));
    }

    [Fact]
    public void IsMirror_KnowsTheTenNames()
    {
        foreach (var setting in new[] { "POWER", "MODE", "GAIN", "TILT", "AUTOTILT" })
        foreach (var side in new[] { "PILOT", "COPILOT" })
            Assert.True(Global6000Radar.IsMirror($"MSFSBA_G6K_RADAR_{setting}_{side}"));
        Assert.False(Global6000Radar.IsMirror("INI_NAV1_TUNING_MAN"));
        Assert.False(Global6000Radar.IsMirror("MSFSBA_G6K_RADAR_RANGE_PILOT"));
    }

    [Fact]
    public void PowerOn_TurnsThatSidesAutoTiltOn()
    {
        Assert.Equal(new[] { "MSFSBA_G6K_RADAR_AUTOTILT_COPILOT" },
            Global6000Radar.AutoTiltOnPowerOn("MSFSBA_G6K_RADAR_POWER_COPILOT", 1));
        Assert.Empty(Global6000Radar.AutoTiltOnPowerOn("MSFSBA_G6K_RADAR_POWER_COPILOT", 0));
        Assert.Empty(Global6000Radar.AutoTiltOnPowerOn("MSFSBA_G6K_RADAR_MODE_PILOT", 1));
    }

    [Fact]
    public void TypedTilt_WritesTheMirror()
    {
        var def = new IniBuildsGlobal6000Definition { MirrorReachable = () => true };
        var plan = def.PlanTypedWrite("G6K_RADAR_TILT_PILOT_SET", "-2.5");
        Assert.Null(plan!.Value.Speak);
        Assert.Null(plan.Value.Event);
        Assert.Equal("-2.5 (>L:MSFSBA_G6K_RADAR_TILT_PILOT)", plan.Value.Rpn);
        Assert.Equal("Radar tilt must be -15 to +15 degrees.", def.PlanTypedWrite("G6K_RADAR_TILT_COPILOT_SET", "16")!.Value.Speak);
    }
}
