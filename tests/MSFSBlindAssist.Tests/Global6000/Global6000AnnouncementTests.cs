using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global's switch announcements as MainForm delivers them: through the Ctrl+M mute wrap, with
/// the app's own echoes suppressed, and through the burst gate.
/// </summary>
public sealed class Global6000AnnouncementTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static (IniBuildsGlobal6000Definition Def, Func<DateTime, DateTime> Set) Clocked()
    {
        var def = new IniBuildsGlobal6000Definition();
        DateTime now = T0;
        def.Clock = () => now;
        return (def, t => now = t);
    }

    private static UserSettings Settings(params string[] muted)
    {
        var s = new UserSettings { Global6000DisabledMonitorVariables = muted.ToList() };
        s.RebuildDisabledMonitorVariableCaches();
        return s;
    }

    /// <summary>The cockpit as found: seeded silently, as MainForm's generic path does.</summary>
    private static void Seed(IniBuildsGlobal6000Definition def, double value, params string[] keys)
    {
        var quiet = new GatedSpeechCapture();
        foreach (var k in keys) def.ProcessSimVarUpdate(k, value, quiet);
        Assert.Empty(quiet.All);
    }

    private static List<string> Switches(IniBuildsGlobal6000Definition def, int count) =>
        def.GetPanelControls().SelectMany(p => p.Value)
            .Where(k => def.GetVariables()[k].IsAnnounced).Take(count).ToList();

    [Fact]
    public void FirstValue_AndUnchangedValue_AreSilent()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        def.ProcessSimVarUpdate("TOGGLE_LX_BEACON", 1, speech);
        def.ProcessSimVarUpdate("TOGGLE_LX_BEACON", 1, speech);
        Assert.Empty(speech.All);
    }

    [Fact]
    public void OutsideChange_SpeaksNameAndValue()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 1, "TOGGLE_LX_BEACON");
        Assert.True(MuteWrap.Deliver(def, speech, Settings(), "TOGGLE_LX_BEACON", 2));
        Assert.Equal(new[] { "Beacon: Red" }, speech.All);
    }

    [Fact]
    public void MutedSwitch_IsSilent_AndNotCounted()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings("TOGGLE_LX_BEACON");
        var five = new[] { "SWITCH_L_PACK", "SWITCH_R_PACK", "SWITCH_AIR_TRM", "SWITCH_EXT_AC", "SWITCH_EXT_DC" };
        Seed(def, 0, five);
        Seed(def, 0, "TOGGLE_LX_BEACON");
        for (int i = 1; i <= 10; i++)
            MuteWrap.Deliver(def, speech, settings, "TOGGLE_LX_BEACON", i % 3);
        Assert.Empty(speech.All);
        // Nothing was counted, so the next five unmuted changes all speak.
        foreach (var key in five)
            MuteWrap.Deliver(def, speech, settings, key, 1);
        Assert.Equal(5, speech.All.Count);
    }

    [Fact]
    public void AppEcho_IsNeverCounted()
    {
        // Review Focus 1: an app write's echo (MainForm sets Suppressed) must not feed the burst.
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 0, "SWITCH_L_PACK", "SWITCH_R_PACK");
        speech.Suppressed = true;
        for (int i = 1; i <= 10; i++) def.ProcessSimVarUpdate("SWITCH_L_PACK", i % 2, speech);
        speech.Suppressed = false;
        Assert.True(def.ProcessSimVarUpdate("SWITCH_R_PACK", 1, speech));
        Assert.Equal(new[] { "Right Pack: Off" }, speech.All);
    }

    [Fact]
    public void PresetBurst_SpeaksFiveThenOneSummary()
    {
        // Review Focus 2: an EFB preset flips 30 or more switches at once.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        var keys = Switches(def, 34);
        Seed(def, -1, keys.ToArray());
        for (int i = 0; i < keys.Count; i++)
        {
            setNow(T0.AddMilliseconds(i * 50));
            MuteWrap.Deliver(def, speech, settings, keys[i], 1);
        }
        Assert.Equal(5, speech.All.Count);

        setNow(T0.AddMilliseconds(33 * 50 + 500));
        def.TickBurstSummary(speech);
        Assert.Equal(5, speech.All.Count);

        setNow(T0.AddMilliseconds(33 * 50 + 1600));
        def.TickBurstSummary(speech);
        Assert.Equal("34 cockpit switches changed", speech.All[^1]);
        def.TickBurstSummary(speech);
        Assert.Equal(6, speech.All.Count);
    }

    [Fact]
    public void SwitchAway_DropsAPendingSummary()
    {
        // Review Focus 4: nothing pending may reach the next aircraft.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var keys = Switches(def, 10);
        Seed(def, -1, keys.ToArray());
        foreach (var k in keys) def.ProcessSimVarUpdate(k, 1, speech);
        def.OnSwitchedAway();
        setNow(T0.AddSeconds(10));
        def.TickBurstSummary(speech);
        Assert.Equal(5, speech.All.Count);
    }

    [Fact]
    public void Buttons_AreNotSelfAnnounced()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Assert.False(def.ProcessSimVarUpdate("BUTTON_CVR_TEST", 1, speech));
        Assert.Empty(speech.All);
    }

    [Fact]
    public void OpenCombo_FollowsAnOutsideChange()
    {
        // The definition speaks the change itself (returns true), so MainForm refreshes an open
        // combo only through RefreshControlWhenDefHandled.
        var v = new IniBuildsGlobal6000Definition().GetVariables();
        Assert.True(v["TOGGLE_LX_BEACON"].RefreshesControlWhenDefHandled(2));
        Assert.False(v["TOGGLE_LX_BEACON"].RefreshesControlWhenDefHandled(7));
        Assert.True(v["LIGHT_NAV"].RefreshesControlWhenDefHandled(1));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void UnknownValue_IsSpokenInvariant(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var (def, _) = Clocked();
            var speech = new GatedSpeechCapture();
            Seed(def, 50, "KNOB_COCKPIT_TEMP");
            def.ProcessSimVarUpdate("KNOB_COCKPIT_TEMP", 37.5, speech);
            Assert.Equal(new[] { "Cockpit Temperature: 37.5" }, speech.All);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void ReleaseOfOwnWrite_IsSilent_AndNotCounted()
    {
        // Review Focus 3: MainForm's echo is used up by the press's delivery; the release is the
        // definition's own write, and its read-back must not speak as an outside change.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 1, "TOGGLE_L_TEMP");
        def.NoteOwnWrite("TOGGLE_L_TEMP");
        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.OwnWriteEchoMs - 100));
        def.ProcessSimVarUpdate("TOGGLE_L_TEMP", 0, speech);
        Assert.Empty(speech.All);

        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.OwnWriteEchoMs + 100));
        def.ProcessSimVarUpdate("TOGGLE_L_TEMP", 1, speech);
        Assert.Single(speech.All);
    }

    [Fact]
    public void AutopilotState_SpeaksWithoutTheBurstGate()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        var keys = Switches(def, 6);
        Seed(def, -1, keys.ToArray());
        Seed(def, 0, "AP_MASTER_STATE");
        foreach (var k in keys) def.ProcessSimVarUpdate(k, 1, speech);
        Assert.Equal(5, speech.All.Count);
        def.ProcessSimVarUpdate("AP_MASTER_STATE", 1, speech);
        Assert.Equal("Autopilot: Engaged", speech.All[^1]);
    }

    [Fact]
    public void Vnav_UnmeasuredValue_IsSilent()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 0, "AP_VNAV_STATE");
        def.ProcessSimVarUpdate("AP_VNAV_STATE", 1, speech);
        def.ProcessSimVarUpdate("AP_VNAV_STATE", 2, speech);
        Assert.Equal(new[] { "VNAV: On" }, speech.All);
    }

    [Fact]
    public void ExpectedReadback_SpeaksOnce_AndIsNotCounted()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        Seed(def, 124.85, "G6K_VHF1_STBY_SET");
        def.ExpectReadback("G6K_VHF1_STBY_SET");
        setNow(T0.AddMilliseconds(400));
        MuteWrap.Deliver(def, speech, settings, "G6K_VHF1_STBY_SET", 121.5);
        Assert.Equal(new[] { "VHF 1 Standby: 121.500" }, speech.All);

        // Six outside switch changes: five names, and the summary counts six, not seven.
        var six = Switches(def, 6);
        Seed(def, -1, six.ToArray());
        foreach (var k in six) MuteWrap.Deliver(def, speech, settings, k, 1);
        Assert.Equal(6, speech.All.Count);
        setNow(T0.AddSeconds(5));
        def.TickBurstSummary(speech);
        Assert.Equal("6 cockpit switches changed", speech.All[^1]);

        // Taken once: the next change is an outside one again.
        speech.All.Clear();
        def.ProcessSimVarUpdate("G6K_VHF1_STBY_SET", 118.0, speech);
        Assert.Equal(new[] { "VHF 1 Standby: 118.000" }, speech.All);
    }

    [Fact]
    public void ExpectedReadback_SpeaksEvenWhenTheRowIsMuted()
    {
        // The pilot's own write reads back once; Ctrl+M mutes background changes, not this.
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 650, "G6K_MINS_BARO_SET");
        def.ExpectReadback("G6K_MINS_BARO_SET");
        MuteWrap.Deliver(def, speech, Settings("G6K_MINS_BARO_SET"), "G6K_MINS_BARO_SET", 700);
        Assert.Equal(new[] { "Baro Minimums: 700" }, speech.All);
    }

    [Fact]
    public void ExpectedReadback_Expires()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings("G6K_VHF2_STBY_SET");
        Seed(def, 124.85, "G6K_VHF2_STBY_SET");
        def.ExpectReadback("G6K_VHF2_STBY_SET");
        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.ReadbackWindowMs + 1));
        // Expired: an outside change, so the row's mute holds.
        MuteWrap.Deliver(def, speech, settings, "G6K_VHF2_STBY_SET", 121.5);
        Assert.Empty(speech.All);
    }

    [Fact]
    public void NavOnAuto_RetuneIsSilent_AndNotCounted()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        Seed(def, 0, "INI_NAV1_TUNING_MAN");
        Seed(def, 110.5, "G6K_NAV1_ACTIVE", "G6K_NAV1_STBY_SET");
        var five = Switches(def, 5);
        Seed(def, -1, five.ToArray());
        MuteWrap.Deliver(def, speech, settings, "G6K_NAV1_ACTIVE", 113.9);
        MuteWrap.Deliver(def, speech, settings, "G6K_NAV1_STBY_SET", 112.0);
        Assert.Empty(speech.All);
        // Not counted: five switches still all speak, and no summary follows.
        foreach (var k in five) MuteWrap.Deliver(def, speech, settings, k, 1);
        Assert.Equal(5, speech.All.Count);
        setNow(T0.AddSeconds(5));
        def.TickBurstSummary(speech);
        Assert.Equal(5, speech.All.Count);
    }

    [Fact]
    public void NavOnManual_ChangeSpeaks()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 1, "INI_NAV2_TUNING_MAN");
        Seed(def, 110.5, "G6K_NAV2_ACTIVE");
        MuteWrap.Deliver(def, speech, Settings(), "G6K_NAV2_ACTIVE", 113.9);
        Assert.Equal(new[] { "NAV 2 Active: 113.90" }, speech.All);
    }

    [Fact]
    public void NavTuningUnknown_IsSilent()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 110.5, "G6K_NAV1_ACTIVE");
        MuteWrap.Deliver(def, speech, Settings(), "G6K_NAV1_ACTIVE", 113.9);
        Assert.Empty(speech.All);
    }

    [Fact]
    public void Squawk_IsSpokenAsFourDigits()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 4608, "G6K_SQUAWK_SET");
        MuteWrap.Deliver(def, speech, Settings(), "G6K_SQUAWK_SET", 8192);
        Assert.Equal(new[] { "Squawk: 2000" }, speech.All);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Frequency_IsSpokenInvariant(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var (def, _) = Clocked();
            var speech = new GatedSpeechCapture();
            Seed(def, 124.85, "G6K_VHF1_ACTIVE");
            def.ProcessSimVarUpdate("G6K_VHF1_ACTIVE", 127.85, speech);
            Assert.Equal(new[] { "VHF 1 Active: 127.850" }, speech.All);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    // ---- Final review fixes, 2026-12-13 ----

    [Fact]
    public void Swap_SpeaksOnlyTheNewActive_AndCountsNothing()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        Seed(def, 124.85, "G6K_VHF1_ACTIVE");
        Seed(def, 121.5, "G6K_VHF1_STBY_SET");
        def.OnPanelButtonFiring("G6K_VHF1_SWAP");
        setNow(T0.AddMilliseconds(300));
        MuteWrap.Deliver(def, speech, settings, "G6K_VHF1_STBY_SET", 124.85);
        MuteWrap.Deliver(def, speech, settings, "G6K_VHF1_ACTIVE", 121.5);
        Assert.Equal(new[] { "VHF 1 Active: 121.500" }, speech.All);

        // Nothing counted: five outside switches later speak each, with no summary.
        var five = Switches(def, 5);
        Seed(def, -1, five.ToArray());
        foreach (var k in five) MuteWrap.Deliver(def, speech, settings, k, 1);
        Assert.Equal(6, speech.All.Count);
    }

    [Fact]
    public void NavSwap_SaysTheRadioWentToManual_Once()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        Seed(def, 0, "INI_NAV1_TUNING_MAN");
        Seed(def, 116.3, "G6K_NAV1_ACTIVE");
        Seed(def, 113.9, "G6K_NAV1_STBY_SET");
        def.OnPanelButtonFiring("G6K_NAV1_SWAP");
        setNow(T0.AddMilliseconds(300));
        MuteWrap.Deliver(def, speech, settings, "G6K_NAV1_STBY_SET", 116.3);
        MuteWrap.Deliver(def, speech, settings, "G6K_NAV1_ACTIVE", 113.9);
        MuteWrap.Deliver(def, speech, settings, "INI_NAV1_TUNING_MAN", 1);
        Assert.Equal(new[] { "NAV 1 Active: 113.90", "NAV 1 Tuning: Manual" }, speech.All);

        // Already on Manual: the tuning row says nothing when its read-back window ends.
        setNow(T0.AddSeconds(10));
        Assert.Empty(def.TakeExpiredReadbacks());
    }

    [Fact]
    public void ReadbackThatNeverComes_SaysTheAircraftsValue()
    {
        var (def, setNow) = Clocked();
        Seed(def, 113.9, "G6K_NAV1_STBY_SET");
        def.ExpectReadback("G6K_NAV1_STBY_SET");
        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.ReadbackWindowMs - 100));
        Assert.Empty(def.TakeExpiredReadbacks());
        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.ReadbackWindowMs + 100));
        Assert.Equal(new[] { "NAV 1 Standby: 113.90" }, def.TakeExpiredReadbacks());
        Assert.Empty(def.TakeExpiredReadbacks());
    }

    [Fact]
    public void ReadbackWithNoValueKnown_SaysNoAnswer()
    {
        var (def, setNow) = Clocked();
        def.ExpectReadback("G6K_ADF2_SET");
        setNow(T0.AddSeconds(4));
        Assert.Equal(new[] { "ADF 2: no answer from the aircraft" }, def.TakeExpiredReadbacks());
    }

    [Fact]
    public void ReadbackTaken_LeavesNothingToExpire()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 124.85, "G6K_VHF1_STBY_SET");
        def.ExpectReadback("G6K_VHF1_STBY_SET");
        def.ProcessSimVarUpdate("G6K_VHF1_STBY_SET", 121.5, speech);
        setNow(T0.AddSeconds(10));
        Assert.Empty(def.TakeExpiredReadbacks());
    }

    [Fact]
    public void MirrorSeed_AfterTheAgentInstalls_IsSilent_ThenChangesSpeak()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        Seed(def, 0, "MSFSBA_G6K_RADAR_AUTOTILT_PILOT", "MSFSBA_G6K_RADAR_POWER_COPILOT", "G6K_XPDR_MODE");
        def.BeginMirrorSettle();
        setNow(T0.AddSeconds(2));
        MuteWrap.Deliver(def, speech, settings, "MSFSBA_G6K_RADAR_AUTOTILT_PILOT", 1);
        MuteWrap.Deliver(def, speech, settings, "MSFSBA_G6K_RADAR_POWER_COPILOT", 1);
        MuteWrap.Deliver(def, speech, settings, "G6K_XPDR_MODE", 4);
        Assert.Empty(speech.All);

        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.MirrorSettleMs + 100));
        MuteWrap.Deliver(def, speech, settings, "MSFSBA_G6K_RADAR_POWER_COPILOT", 0);
        Assert.Equal(new[] { "First Officer Radar Power: Standby" }, speech.All);
    }

    [Fact]
    public void MirrorSettle_LeavesOtherSwitchesSpeaking()
    {
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 0, "LIGHT_NAV");
        def.BeginMirrorSettle();
        def.ProcessSimVarUpdate("LIGHT_NAV", 1, speech);
        Assert.Single(speech.All);
    }

    [Fact]
    public void MuteList_IsTheGlobals()
    {
        var s = Settings("x");
        Assert.Same(s.Global6000DisabledMonitorVariablesSet, DefAnnounceMuteSets.For(IniBuildsGlobal6000Definition.Code, s));
    }
}
