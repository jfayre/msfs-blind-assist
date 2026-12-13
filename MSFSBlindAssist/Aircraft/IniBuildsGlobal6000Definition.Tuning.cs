using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Radios, Transponder and Minimums write paths. A typed field is checked by
/// <see cref="Global6000Tuning"/>, sent with <c>SendEvent</c> and its exact parameter (the calculator
/// path is float32), and read back once from the aircraft (<see cref="ExpectReadback"/>), so BA never
/// reports a value the aircraft did not take. A swap reads back the new active frequency.
/// </summary>
public partial class IniBuildsGlobal6000Definition
{
    /// <summary>What a typed tuning field does: speak now (an error, or a value already shown), or
    /// send an event, or run an RPN write.</summary>
    internal readonly record struct TypedWrite(string? Speak, (string Event, uint Param)? Event, string? Rpn);

    /// <summary>The write for <paramref name="text"/> typed into <paramref name="varKey"/>, or null when
    /// the key is not a tuning field.</summary>
    internal TypedWrite? PlanTypedWrite(string varKey, string text)
    {
        if (Global6000Tuning.FieldFor(varKey) is not { } field) return null;
        if (!Global6000Tuning.TryParse(field, text, out double value, out string error))
            return new TypedWrite(error, null, null);
        if (MirrorRefusal(varKey, value) is { } refusal) return new TypedWrite(refusal, null, null);

        double? cached = _lastValue.TryGetValue(varKey, out double c) ? c : null;
        if (Global6000Tuning.IsUnchanged(cached, value, field)
            && GetVariables().TryGetValue(varKey, out var def))
            return new TypedWrite(Describe(def, cached!.Value, varKey), null, null);

        return new TypedWrite(null, Global6000Tuning.KEventWrite(varKey, value), TypedRpn(varKey, value));
    }

    /// <summary>The RPN write of a typed field that is not a K: event: the radar tilt, BA's own L:var
    /// mirror (G6K-8), written alone. Null for the others.</summary>
    private string? TypedRpn(string varKey, double value) =>
        Global6000Tuning.FieldFor(varKey) == TuningField.RadarTilt && GetVariables().TryGetValue(varKey, out var def)
            ? Global6000Radar.WriteRpn(def.Name, value)
            : null;

    /// <summary>Whether the CAS agent answers (<c>CoherentGlobal6000CasClient.IsAlive</c>), set by MainForm
    /// while the client runs. Null (no client) counts as not answering.</summary>
    internal Func<bool>? MirrorReachable { get; set; }

    internal const string MirrorDownText = "Not available: BA has no connection to the aircraft's displays.";

    /// <summary>Why a write to a bus-mirrored setting cannot reach the aircraft now, or null. The radar
    /// and the transponder's traffic modes (TA Only, TA/RA, Auto) travel only through the CAS agent
    /// (G6K-8): with it down, BA would report a value the aircraft never got. Standby and On need only the
    /// transponder state, which BA writes itself.</summary>
    internal string? MirrorRefusal(string varKey, double value)
    {
        bool needsAgent = varKey == "G6K_XPDR_MODE" ? value >= 2 : IsMirrorKey(varKey);
        return needsAgent && MirrorReachable?.Invoke() != true ? MirrorDownText : null;
    }

    public override bool HandleUITypedText(string varKey, string text, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        _readbackAnnouncer = announcer;
        if (PlanTypedWrite(varKey, text) is not { } plan) return base.HandleUITypedText(varKey, text, varDef, simConnect, announcer);

        if (plan.Speak != null)
        {
            // A validation error, or the value already shown: no read-back will come (CORE-7).
            announcer.Announce(plan.Speak);
            return true;
        }

        if (plan.Event is { } evt)
        {
            ExpectReadback(varKey);
            simConnect.SendEvent(evt.Event, evt.Param);
            return true;
        }

        if (plan.Rpn is { } rpn)
        {
            if (!simConnect.CanExecuteCalculatorCode)
            {
                announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
                return true;
            }
            ExpectReadback(varKey);
            simConnect.ExecuteCalculatorCodeUnique(rpn);
            return true;
        }

        Log.Debug("Global6000", $"Typed field {varKey} has no write");
        return true;
    }

    public override string? FormatTypedFieldSeed(string varKey, double value) => Global6000Tuning.FormatValue(varKey, value);

    /// <summary>BA's own L:var for the tuning panel's transponder mode word: 0 STBY, 1 ON, 2 TA ONLY,
    /// 3 TA/RA, 4 AUTO (G6K-8).</summary>
    internal const string TransponderModeLvar = "MSFSBA_G6K_XPDR_MODE";

    /// <summary>A transponder mode choice: the stock state first (1 standby, 4 on with altitude, as the
    /// tuning panel writes it), then the mirror L:var alone, from which the CAS agent publishes the
    /// traffic setting (ini-g6000-ctp.js; measured 2026-12-13).</summary>
    internal static string[] TransponderModeWrites(double code) => new[]
    {
        string.Create(CultureInfo.InvariantCulture, $"{(code == 0 ? 1 : 4)} (>A:TRANSPONDER STATE:1, number)"),
        Global6000Radar.WriteRpn(TransponderModeLvar, code),
    };

    /// <summary>The tuning combos that are not L:var pairs. True when handled.</summary>
    private bool TryHandleTuningSet(string varKey, double value, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        bool radar = Global6000Radar.IsMirror(varKey);
        if (varKey != "G6K_XPDR_MODE" && !radar) return false;
        if (!simConnect.CanExecuteCalculatorCode)
        {
            announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
            return true;
        }
        if (MirrorRefusal(varKey, value) is { } refusal)
        {
            announcer.AnnounceImmediate(refusal);
            return true;
        }
        // The combo's new value is the screen reader's to say (CORE-7): its read-back stays silent.
        NoteOwnWrite(varKey);
        if (!radar)
        {
            foreach (var rpn in TransponderModeWrites(value)) simConnect.ExecuteCalculatorCodeUnique(rpn);
            return true;
        }

        // BA's own mirror: the L:var alone, never the pair (G6K-8). The agent publishes it on its next poll.
        simConnect.ExecuteCalculatorCodeUnique(Global6000Radar.WriteRpn(varKey, value));
        // Auto tilt coming on is something the screen reader cannot say: spoken once if it changed,
        // never counted.
        foreach (var autoTilt in Global6000Radar.AutoTiltOnPowerOn(varKey, value))
        {
            ExpectReadback(autoTilt, speakIfUnchanged: false);
            simConnect.ExecuteCalculatorCodeUnique(Global6000Radar.WriteRpn(autoTilt, 1));
        }
        return true;
    }

    /// <summary>A swap's read-back is the new active frequency, spoken once from the aircraft. The
    /// standby it moves is the swap's own echo; a NAV swap that takes the radio off Auto says so once.</summary>
    public override void OnPanelButtonFiring(string varKey)
    {
        base.OnPanelButtonFiring(varKey);
        if (!varKey.StartsWith("G6K_", StringComparison.Ordinal) || !varKey.EndsWith("_SWAP", StringComparison.Ordinal)) return;
        string radio = varKey[..^"_SWAP".Length];
        ExpectReadback(radio + "_ACTIVE");
        NoteOwnWrite(radio + "_STBY_SET");
        if (Global6000Tuning.NavTuningKeyFor.TryGetValue(radio + "_ACTIVE", out var tuningKey))
            ExpectReadback(tuningKey, speakIfUnchanged: false);
    }

    /// <summary>Ident has no state to read back, so it says it was pressed (CORE-7).</summary>
    public override void OnPanelButtonFired(string varKey, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        base.OnPanelButtonFired(varKey, simConnect, announcer);
        _readbackAnnouncer = announcer;
        if (varKey == "G6K_XPDR_IDENT") announcer.Announce("Ident pressed");
    }
}
