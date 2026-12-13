using System.Globalization;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Aircraft;

/// <summary>A typed tuning field of the Global's Radios, Transponder, Minimums and Weather Radar panels.</summary>
public enum TuningField { Vhf, Nav, Adf, Squawk, BaroMinimums, RadioMinimums, RadarTilt }

/// <summary>
/// The Global's tuning values: what a typed field accepts, the exact event parameter it sends, and
/// how a value is spoken. Measured on the tuning panel 2026-12-12 (docs/global-6000.md): the stock
/// standby events take hertz, <c>XPNDR_SET</c> takes BCD16 (decimal 2000 showed 0750),
/// <c>ADF_ACTIVE_SET</c> BCD32 of kHz × 10000 (350.0 = 0x03500000), and the decision altitude only
/// takes <c>SET_DECISION_ALTITUDE_MSL</c>. Ranges and steps are the tuning panel's own. Every number
/// is parsed with <see cref="NumberParsing.TryParseTyped"/> and spoken invariant (CORE-17, CORE-21).
/// </summary>
internal static class Global6000Tuning
{
    internal const double VhfMin = 118.000, VhfMax = 136.975;
    internal const double NavMin = 108.00, NavMax = 117.95;
    internal const double AdfMin = 190.0, AdfMax = 1799.5;
    internal const double BaroMinFt = 10, BaroMaxFt = 18000, BaroStepFt = 10;
    internal const double RadioMinFt = 5, RadioMaxFt = 999;
    internal const double TiltMaxDeg = 15.0, TiltStepDeg = 0.5;

    internal const string NotANumber = "Type a number.";
    internal const string SquawkError = "Squawk must be four digits, each 0 to 7.";

    private static readonly Dictionary<string, TuningField> TypedKeys = new()
    {
        ["G6K_VHF1_STBY_SET"] = TuningField.Vhf,
        ["G6K_VHF2_STBY_SET"] = TuningField.Vhf,
        ["G6K_NAV1_STBY_SET"] = TuningField.Nav,
        ["G6K_NAV2_STBY_SET"] = TuningField.Nav,
        ["G6K_ADF1_SET"] = TuningField.Adf,
        ["G6K_ADF2_SET"] = TuningField.Adf,
        ["G6K_SQUAWK_SET"] = TuningField.Squawk,
        ["G6K_MINS_BARO_SET"] = TuningField.BaroMinimums,
        ["G6K_MINS_RADIO_SET"] = TuningField.RadioMinimums,
        ["G6K_RADAR_TILT_PILOT_SET"] = TuningField.RadarTilt,
        ["G6K_RADAR_TILT_COPILOT_SET"] = TuningField.RadarTilt,
    };

    /// <summary>The read-only frequency rows, spoken in their radio's format.</summary>
    private static readonly Dictionary<string, TuningField> ReadOnlyKeys = new()
    {
        ["G6K_VHF1_ACTIVE"] = TuningField.Vhf,
        ["G6K_VHF2_ACTIVE"] = TuningField.Vhf,
        ["G6K_NAV1_ACTIVE"] = TuningField.Nav,
        ["G6K_NAV2_ACTIVE"] = TuningField.Nav,
    };

    private static readonly Dictionary<string, string> KEvents = new()
    {
        ["G6K_VHF1_STBY_SET"] = "COM_STBY_RADIO_SET_HZ",
        ["G6K_VHF2_STBY_SET"] = "COM2_STBY_RADIO_SET_HZ",
        ["G6K_NAV1_STBY_SET"] = "NAV1_STBY_SET_HZ",
        ["G6K_NAV2_STBY_SET"] = "NAV2_STBY_SET_HZ",
        ["G6K_ADF1_SET"] = "ADF_ACTIVE_SET",
        ["G6K_ADF2_SET"] = "ADF2_ACTIVE_SET",
        ["G6K_SQUAWK_SET"] = "XPNDR_SET",
        ["G6K_MINS_BARO_SET"] = "SET_DECISION_ALTITUDE_MSL",
        ["G6K_MINS_RADIO_SET"] = "SET_DECISION_HEIGHT",
    };

    /// <summary>Each NAV frequency key and the L:var saying whether its radio is on Manual (1) or Auto (0).</summary>
    internal static readonly IReadOnlyDictionary<string, string> NavTuningKeyFor = new Dictionary<string, string>
    {
        ["G6K_NAV1_ACTIVE"] = "INI_NAV1_TUNING_MAN",
        ["G6K_NAV1_STBY_SET"] = "INI_NAV1_TUNING_MAN",
        ["G6K_NAV2_ACTIVE"] = "INI_NAV2_TUNING_MAN",
        ["G6K_NAV2_STBY_SET"] = "INI_NAV2_TUNING_MAN",
    };

    internal static TuningField? FieldFor(string varKey) => TypedKeys.TryGetValue(varKey, out var f) ? f : null;

    /// <summary>Reads what the pilot typed into <paramref name="field"/>: the value to send, or the
    /// error to speak. Minimums round to the panel's step, tilt to 0.5°, ADF to 0.1 kHz.</summary>
    internal static bool TryParse(TuningField field, string text, out double value, out string error)
    {
        value = 0;
        error = string.Empty;
        if (field == TuningField.Squawk) return TryParseSquawk(text, out value, out error);

        if (!NumberParsing.TryParseTyped(text, out double v) || double.IsNaN(v) || double.IsInfinity(v))
        {
            error = NotANumber;
            return false;
        }

        (double min, double max, string message) = field switch
        {
            TuningField.Vhf => (VhfMin, VhfMax, "VHF frequency must be 118.000 to 136.975."),
            TuningField.Nav => (NavMin, NavMax, "NAV frequency must be 108.00 to 117.95."),
            TuningField.Adf => (AdfMin, AdfMax, "ADF frequency must be 190.0 to 1799.5."),
            TuningField.BaroMinimums => (BaroMinFt, BaroMaxFt, "Baro minimums must be 10 to 18000 feet."),
            TuningField.RadioMinimums => (RadioMinFt, RadioMaxFt, "Radio minimums must be 5 to 999 feet."),
            _ => (-TiltMaxDeg, TiltMaxDeg, "Radar tilt must be -15 to +15 degrees."),
        };
        // A tiny tolerance, so 136.975 typed is never refused for its binary representation.
        if (v < min - 1e-9 || v > max + 1e-9)
        {
            error = message;
            return false;
        }

        value = field switch
        {
            TuningField.Adf => Math.Round(v, 1, MidpointRounding.AwayFromZero),
            TuningField.BaroMinimums => Math.Round(v / BaroStepFt, MidpointRounding.AwayFromZero) * BaroStepFt,
            TuningField.RadioMinimums => Math.Round(v, MidpointRounding.AwayFromZero),
            TuningField.RadarTilt => Math.Round(v / TiltStepDeg, MidpointRounding.AwayFromZero) * TiltStepDeg,
            _ => v,
        };
        // Rounding to the step can only land inside the range again (both ends are on a step).
        return true;
    }

    /// <summary>One to four digits, each 0 to 7, padded to four ("422" is 0422).</summary>
    private static bool TryParseSquawk(string text, out double value, out string error)
    {
        value = 0;
        error = SquawkError;
        string t = (text ?? string.Empty).Trim();
        if (t.Length is < 1 or > 4 || t.Any(c => c < '0' || c > '7')) return false;
        value = int.Parse(t, CultureInfo.InvariantCulture);
        error = string.Empty;
        return true;
    }

    /// <summary>How <paramref name="value"/> is spoken and shown. A squawk is the BCD16 word the
    /// aircraft reads back.</summary>
    internal static string Format(TuningField field, double value) => field switch
    {
        TuningField.Vhf => value.ToString("F3", CultureInfo.InvariantCulture),
        TuningField.Nav => value.ToString("F2", CultureInfo.InvariantCulture),
        TuningField.Adf => value.ToString("F1", CultureInfo.InvariantCulture),
        TuningField.Squawk => SquawkFromBcd16(value),
        TuningField.RadarTilt => (value > 0 ? "+" : "") + value.ToString("F1", CultureInfo.InvariantCulture),
        _ => value.ToString("F0", CultureInfo.InvariantCulture),
    };

    /// <summary>The spoken value of a typed or read-only tuning key, or null for any other key.</summary>
    internal static string? FormatValue(string varKey, double value) =>
        TypedKeys.TryGetValue(varKey, out var f) || ReadOnlyKeys.TryGetValue(varKey, out f) ? Format(f, value) : null;

    /// <summary>The K: event and its exact parameter for a typed key, or null when the key is written
    /// another way (the radar tilt is an L:var). Send it with <c>SendEvent</c>: the calculator path is
    /// float32 and cannot carry every frequency in hertz (DBG-3).</summary>
    internal static (string Event, uint Param)? KEventWrite(string varKey, double value)
    {
        if (!KEvents.TryGetValue(varKey, out var evt)) return null;
        uint param = TypedKeys[varKey] switch
        {
            TuningField.Vhf or TuningField.Nav => (uint)Math.Round(value * 1_000_000),
            TuningField.Adf => Bcd((long)Math.Round(value * 10_000)),
            TuningField.Squawk => Bcd((long)Math.Round(value)),
            _ => (uint)Math.Round(value),
        };
        return (evt, param);
    }

    /// <summary>True when the typed value is what the aircraft already shows, so no read-back will
    /// come and the value is spoken straight away. A squawk's cached value is the BCD16 word. Compared
    /// as spoken: SimConnect hands a frequency back with float noise (121.5 as 121.49999237).</summary>
    internal static bool IsUnchanged(double? cached, double typed, TuningField field)
    {
        if (cached is not double c) return false;
        if (field == TuningField.Squawk) return SquawkFromBcd16(c) == ((int)typed).ToString("D4", CultureInfo.InvariantCulture);
        return Format(field, c) == Format(field, typed);
    }

    /// <summary>A NAV frequency change speaks only while its radio is on Manual (1); on Auto the FMS
    /// retunes it, and an unknown state is treated as Auto (the owner's choice, 2026-12-12).</summary>
    internal static bool NavChangeSpeaks(double? tuningMan) => tuningMan == 1;

    /// <summary>The digits of <paramref name="n"/> as packed BCD.</summary>
    private static uint Bcd(long n)
    {
        uint result = 0;
        int shift = 0;
        foreach (char c in n.ToString(CultureInfo.InvariantCulture).Reverse())
        {
            result |= (uint)(c - '0') << shift;
            shift += 4;
        }
        return result;
    }

    private static string SquawkFromBcd16(double word)
    {
        int w = (int)Math.Round(word);
        return string.Concat(((w >> 12) & 0xF).ToString(CultureInfo.InvariantCulture),
            ((w >> 8) & 0xF).ToString(CultureInfo.InvariantCulture),
            ((w >> 4) & 0xF).ToString(CultureInfo.InvariantCulture),
            (w & 0xF).ToString(CultureInfo.InvariantCulture));
    }
}
