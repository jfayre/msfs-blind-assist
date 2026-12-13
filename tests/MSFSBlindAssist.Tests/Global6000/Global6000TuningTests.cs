using System.Globalization;
using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global's tuning fields: ranges, the exact event parameters (measured on the tuning panel
/// 2026-12-12: squawk is BCD16, ADF BCD32 of kHz × 10000) and the invariant spoken formats.
/// </summary>
public sealed class Global6000TuningTests
{
    private static double Parsed(TuningField field, string text)
    {
        Assert.True(Global6000Tuning.TryParse(field, text, out double v, out string error), error);
        return v;
    }

    private static string Refused(TuningField field, string text)
    {
        Assert.False(Global6000Tuning.TryParse(field, text, out _, out string error));
        return error;
    }

    [Fact]
    public void Vhf_WritesHertzToEachRadio()
    {
        Assert.Equal(("COM_STBY_RADIO_SET_HZ", 121500000u), Global6000Tuning.KEventWrite("G6K_VHF1_STBY_SET", 121.5));
        Assert.Equal(("COM2_STBY_RADIO_SET_HZ", 136975000u), Global6000Tuning.KEventWrite("G6K_VHF2_STBY_SET", 136.975));
    }

    [Fact]
    public void Nav_WritesHertz()
    {
        Assert.Equal(("NAV1_STBY_SET_HZ", 113900000u), Global6000Tuning.KEventWrite("G6K_NAV1_STBY_SET", 113.9));
        Assert.Equal(("NAV2_STBY_SET_HZ", 112000000u), Global6000Tuning.KEventWrite("G6K_NAV2_STBY_SET", 112.0));
    }

    [Fact]
    public void Adf_WritesTheMeasuredBcd()
    {
        Assert.Equal(("ADF_ACTIVE_SET", 55574528u), Global6000Tuning.KEventWrite("G6K_ADF1_SET", 350.0));
        Assert.Equal(("ADF_ACTIVE_SET", 143654912u), Global6000Tuning.KEventWrite("G6K_ADF1_SET", 890.0));
        Assert.Equal(("ADF2_ACTIVE_SET", 0x17995000u), Global6000Tuning.KEventWrite("G6K_ADF2_SET", 1799.5));
    }

    [Fact]
    public void Squawk_WritesBcd16()
    {
        Assert.Equal(("XPNDR_SET", 8192u), Global6000Tuning.KEventWrite("G6K_SQUAWK_SET", Parsed(TuningField.Squawk, "2000")));
        Assert.Equal(("XPNDR_SET", 4608u), Global6000Tuning.KEventWrite("G6K_SQUAWK_SET", Parsed(TuningField.Squawk, "1200")));
        Assert.Equal(("XPNDR_SET", 0x0422u), Global6000Tuning.KEventWrite("G6K_SQUAWK_SET", Parsed(TuningField.Squawk, "422")));
    }

    [Theory]
    [InlineData("1280")]
    [InlineData("12a4")]
    [InlineData("77777")]
    [InlineData("abc")]
    [InlineData("")]
    public void Squawk_RefusesAnythingButOneToFourOctalDigits(string text) =>
        Assert.Equal("Squawk must be four digits, each 0 to 7.", Refused(TuningField.Squawk, text));

    [Fact]
    public void Squawk_IsSpokenFromTheBcdWord() => Assert.Equal("2000", Global6000Tuning.Format(TuningField.Squawk, 8192));

    [Fact]
    public void Minimums_RoundToTheStepAndKeepTheirRanges()
    {
        Assert.Equal(650, Parsed(TuningField.BaroMinimums, "653"));
        Assert.Equal(18000, Parsed(TuningField.BaroMinimums, "18000"));
        Assert.Equal(10, Parsed(TuningField.BaroMinimums, "10"));
        Assert.Equal("Baro minimums must be 10 to 18000 feet.", Refused(TuningField.BaroMinimums, "5"));
        Assert.Equal("Baro minimums must be 10 to 18000 feet.", Refused(TuningField.BaroMinimums, "18010"));
        Assert.Equal(999, Parsed(TuningField.RadioMinimums, "999"));
        Assert.Equal(5, Parsed(TuningField.RadioMinimums, "5"));
        Assert.Equal("Radio minimums must be 5 to 999 feet.", Refused(TuningField.RadioMinimums, "4"));
        Assert.Equal(("SET_DECISION_ALTITUDE_MSL", 650u), Global6000Tuning.KEventWrite("G6K_MINS_BARO_SET", 650));
        Assert.Equal(("SET_DECISION_HEIGHT", 200u), Global6000Tuning.KEventWrite("G6K_MINS_RADIO_SET", 200));
    }

    [Fact]
    public void Ranges_AtBothEnds()
    {
        Assert.Equal("VHF frequency must be 118.000 to 136.975.", Refused(TuningField.Vhf, "117.995"));
        Assert.Equal(118.0, Parsed(TuningField.Vhf, "118.0"));
        Assert.Equal(136.975, Parsed(TuningField.Vhf, "136.975"));
        Assert.Equal("VHF frequency must be 118.000 to 136.975.", Refused(TuningField.Vhf, "136.98"));
        Assert.Equal("NAV frequency must be 108.00 to 117.95.", Refused(TuningField.Nav, "107.95"));
        Assert.Equal(108.0, Parsed(TuningField.Nav, "108"));
        Assert.Equal(117.95, Parsed(TuningField.Nav, "117.95"));
        Assert.Equal("NAV frequency must be 108.00 to 117.95.", Refused(TuningField.Nav, "118.0"));
        Assert.Equal("ADF frequency must be 190.0 to 1799.5.", Refused(TuningField.Adf, "189.9"));
        Assert.Equal(190.0, Parsed(TuningField.Adf, "190"));
        Assert.Equal(1799.5, Parsed(TuningField.Adf, "1799.5"));
        Assert.Equal("ADF frequency must be 190.0 to 1799.5.", Refused(TuningField.Adf, "1800"));
        Assert.Equal(350.1, Parsed(TuningField.Adf, "350.12"));
        Assert.Equal("Radar tilt must be -15 to +15 degrees.", Refused(TuningField.RadarTilt, "15.2"));
        Assert.Equal(-2.5, Parsed(TuningField.RadarTilt, "-2.3"));
        Assert.Equal(15.0, Parsed(TuningField.RadarTilt, "15"));
    }

    [Theory]
    [InlineData(TuningField.Vhf)]
    [InlineData(TuningField.Nav)]
    [InlineData(TuningField.Adf)]
    [InlineData(TuningField.BaroMinimums)]
    [InlineData(TuningField.RadioMinimums)]
    [InlineData(TuningField.RadarTilt)]
    public void NotANumber_IsRefused(TuningField field) => Assert.Equal("Type a number.", Refused(field, "abc"));

    [Fact]
    public void Formats()
    {
        Assert.Equal("121.500", Global6000Tuning.Format(TuningField.Vhf, 121.5));
        Assert.Equal("113.90", Global6000Tuning.Format(TuningField.Nav, 113.9));
        Assert.Equal("350.0", Global6000Tuning.Format(TuningField.Adf, 350));
        Assert.Equal("650", Global6000Tuning.Format(TuningField.BaroMinimums, 650));
        Assert.Equal("+2.0", Global6000Tuning.Format(TuningField.RadarTilt, 2));
        Assert.Equal("-1.0", Global6000Tuning.Format(TuningField.RadarTilt, -1));
        Assert.Equal("0.0", Global6000Tuning.Format(TuningField.RadarTilt, 0));
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    public void CommaDecimalCulture_ParsesAndSpeaksInvariant(string culture)
    {
        var (c, ui) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
            Assert.Equal(121.5, Parsed(TuningField.Vhf, "121,5"));
            Assert.Equal("121.500", Global6000Tuning.Format(TuningField.Vhf, 121.5));
            Assert.Equal("+2.5", Global6000Tuning.Format(TuningField.RadarTilt, 2.5));
            Assert.Equal("127.850", Global6000Tuning.FormatValue("G6K_VHF1_ACTIVE", 127.85));
        }
        finally
        {
            CultureInfo.CurrentCulture = c;
            CultureInfo.CurrentUICulture = ui;
        }
    }

    [Fact]
    public void NavChangeSpeaks_OnlyOnManual()
    {
        Assert.True(Global6000Tuning.NavChangeSpeaks(1));
        Assert.False(Global6000Tuning.NavChangeSpeaks(0));
        Assert.False(Global6000Tuning.NavChangeSpeaks(null));
    }

    [Fact]
    public void NavTuningKeyFor_MapsEachNavFrequency()
    {
        Assert.Equal("INI_NAV1_TUNING_MAN", Global6000Tuning.NavTuningKeyFor["G6K_NAV1_ACTIVE"]);
        Assert.Equal("INI_NAV1_TUNING_MAN", Global6000Tuning.NavTuningKeyFor["G6K_NAV1_STBY_SET"]);
        Assert.Equal("INI_NAV2_TUNING_MAN", Global6000Tuning.NavTuningKeyFor["G6K_NAV2_ACTIVE"]);
        Assert.Equal("INI_NAV2_TUNING_MAN", Global6000Tuning.NavTuningKeyFor["G6K_NAV2_STBY_SET"]);
        Assert.Equal(4, Global6000Tuning.NavTuningKeyFor.Count);
    }

    [Fact]
    public void IsUnchanged_ComparesWithWhatTheAircraftShows()
    {
        Assert.True(Global6000Tuning.IsUnchanged(121.5, 121.5, TuningField.Vhf));
        Assert.False(Global6000Tuning.IsUnchanged(null, 121.5, TuningField.Vhf));
        Assert.False(Global6000Tuning.IsUnchanged(124.85, 121.5, TuningField.Vhf));
        Assert.True(Global6000Tuning.IsUnchanged(8192, 2000, TuningField.Squawk));
        Assert.True(Global6000Tuning.IsUnchanged(121.50000001, 121.5, TuningField.Vhf));
    }

    [Fact]
    public void FieldFor_TheTypedKeys()
    {
        Assert.Equal(TuningField.Vhf, Global6000Tuning.FieldFor("G6K_VHF2_STBY_SET"));
        Assert.Equal(TuningField.Adf, Global6000Tuning.FieldFor("G6K_ADF1_SET"));
        Assert.Equal(TuningField.RadarTilt, Global6000Tuning.FieldFor("G6K_RADAR_TILT_COPILOT_SET"));
        Assert.Null(Global6000Tuning.FieldFor("G6K_VHF1_ACTIVE"));
        Assert.Null(Global6000Tuning.KEventWrite("G6K_RADAR_TILT_PILOT_SET", 2));
    }

    [Fact]
    public void FormatValue_TypedAndReadOnlyKeysOnly()
    {
        Assert.Equal("127.850", Global6000Tuning.FormatValue("G6K_VHF1_ACTIVE", 127.85));
        Assert.Equal("113.90", Global6000Tuning.FormatValue("G6K_NAV2_ACTIVE", 113.9));
        Assert.Equal("2000", Global6000Tuning.FormatValue("G6K_SQUAWK_SET", 8192));
        Assert.Null(Global6000Tuning.FormatValue("SWITCH_EXT_AC", 1));
    }
}
