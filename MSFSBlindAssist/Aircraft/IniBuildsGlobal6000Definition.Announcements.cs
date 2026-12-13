using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's background announcements. Panel switches and the autopilot state speak from
/// <see cref="ProcessSimVarUpdate"/> (the HS787/MD-11 self-announcing shape), so MainForm's mute
/// wrap (DefAnnounceMuteSets) and echo wrap reach them through <c>announcer.Suppressed</c>.
/// Panel switches pass the burst gate: an EFB panel-state preset flips 30 or more at once, and the
/// pilot hears five names and then one summary line.
/// </summary>
public partial class IniBuildsGlobal6000Definition
{
    /// <summary>How long after the definition's own write a change to that switch is its echo. The
    /// release of a spring position or push-button is written up to 2 s after the press, after
    /// MainForm's echo was used up by the press's own delivery.</summary>
    internal const int OwnWriteEchoMs = 1500;

    /// <summary>How long after a tuning write the aircraft's new value is that write's read-back.</summary>
    internal const int ReadbackWindowMs = 3000;

    /// <summary>The clock the burst gate and the own-write window read (tests set it).</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    private readonly Global6000SwitchBurst _burst = new();
    private readonly Dictionary<string, double> _lastValue = new();
    private readonly Dictionary<string, DateTime> _ownWrites = new();
    private readonly Dictionary<string, (DateTime At, bool SpeakIfUnchanged)> _readbacks = new();
    private HashSet<string>? _panelSwitchKeys;
    private System.Windows.Forms.Timer? _burstTimer;
    private ScreenReaderAnnouncer? _burstAnnouncer;
    private System.Windows.Forms.Timer? _readbackTimer;
    private ScreenReaderAnnouncer? _readbackAnnouncer;
    private DateTime _mirrorSettleUntil = DateTime.MinValue;

    /// <summary>How long after the CAS agent is sent to a view its mirror seeds are taken silently: a
    /// fresh install writes the radar and transponder mirror L:vars (G6K-8), which are not cockpit changes.</summary>
    internal const int MirrorSettleMs = 5000;

    private HashSet<string> PanelSwitchKeys => _panelSwitchKeys ??= GetPanelControls()
        .SelectMany(p => p.Value)
        .Where(k => GetVariables().TryGetValue(k, out var d) && d.IsAnnounced && d.UpdateFrequency == UpdateFrequency.Continuous)
        .ToHashSet();

    /// <summary>Notes a write the definition made to <paramref name="varKey"/>, so its read-back stays silent.</summary>
    internal void NoteOwnWrite(string varKey) => _ownWrites[varKey] = Clock();

    private bool IsOwnWriteEcho(string varKey) =>
        _ownWrites.TryGetValue(varKey, out var at) && (Clock() - at).TotalMilliseconds < OwnWriteEchoMs;

    /// <summary>Marks a tuning write: the next change of <paramref name="varKey"/> within
    /// <see cref="ReadbackWindowMs"/> is its read-back, spoken once from the aircraft's value
    /// (CORE-7), muted row or not, and never counted by the burst gate (G6K-6). When no change comes
    /// (the aircraft kept its value, an unpowered radio), the window's end says the aircraft's value,
    /// unless <paramref name="speakIfUnchanged"/> is false (a side effect that may not happen).</summary>
    internal void ExpectReadback(string varKey, bool speakIfUnchanged = true)
    {
        _readbacks[varKey] = (Clock(), speakIfUnchanged);
        if (_readbackTimer == null)
        {
            _readbackTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _readbackTimer.Tick += (_, _) =>
            {
                foreach (var line in TakeExpiredReadbacks()) _readbackAnnouncer?.Announce(line);
                if (_readbacks.Count == 0) _readbackTimer?.Stop();
            };
        }
        _readbackTimer.Start();
    }

    private bool TakeReadback(string varKey)
    {
        if (!_readbacks.Remove(varKey, out var r)) return false;
        return (Clock() - r.At).TotalMilliseconds <= ReadbackWindowMs;
    }

    /// <summary>The read-backs whose window ended with no change: each says the value the aircraft
    /// still has, or that it gave none, so a typed value is never met with silence.</summary>
    internal List<string> TakeExpiredReadbacks()
    {
        var lines = new List<string>();
        foreach (var (key, r) in _readbacks.ToList())
        {
            if ((Clock() - r.At).TotalMilliseconds <= ReadbackWindowMs) continue;
            _readbacks.Remove(key);
            if (!r.SpeakIfUnchanged || !GetVariables().TryGetValue(key, out var def)) continue;
            lines.Add(_lastValue.TryGetValue(key, out double value) && Describe(def, value, key) is { } line
                ? line
                : $"{def.DisplayName}: no answer from the aircraft");
        }
        return lines;
    }

    /// <summary>The CAS agent is about to be sent to a view: its mirror seeds are taken silently for
    /// <see cref="MirrorSettleMs"/> (G6K-8), so a new flight does not speak the radar's defaults.</summary>
    internal void BeginMirrorSettle() => _mirrorSettleUntil = Clock().AddMilliseconds(MirrorSettleMs);

    /// <summary>A key whose L:var is BA's own mirror of a bus setting (G6K-8).</summary>
    private bool IsMirrorKey(string varKey) =>
        GetVariables().TryGetValue(varKey, out var d)
        && (Global6000Radar.IsMirror(d.Name) || d.Name == TransponderModeLvar);

    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        if (base.ProcessSimVarUpdate(varName, value, announcer)) return true;
        _readbackAnnouncer = announcer;

        bool panelSwitch = PanelSwitchKeys.Contains(varName);
        bool navTuning = Global6000Tuning.NavTuningKeyFor.Values.Contains(varName);
        if (!panelSwitch && !AutopilotStateKeys.Contains(varName))
        {
            // The NAV gate reads a radio's tuning mode even when it is not a panel control.
            if (navTuning) _lastValue[varName] = value;
            return false;
        }
        var def = GetVariables()[varName];

        // The first value is the cockpit as found (seeded silently, as the generic path does), and
        // an unchanged one is no change.
        bool seen = _lastValue.TryGetValue(varName, out double previous);
        _lastValue[varName] = value;
        if (!seen || previous == value) return true;

        // The read-back of the pilot's own tuning write: once, past the mute, never counted.
        if (TakeReadback(varName))
        {
            if (Describe(def, value, varName) is { } readback)
            {
                bool wasSuppressed = announcer.Suppressed;
                announcer.Suppressed = false;
                try { announcer.Announce(readback); }
                finally { announcer.Suppressed = wasSuppressed; }
            }
            return true;
        }

        // The CAS agent's seed of a mirror L:var just after it was sent to a view: kept, not spoken or counted.
        if (Clock() < _mirrorSettleUntil && IsMirrorKey(varName)) return true;

        // A NAV frequency the FMS retuned on Auto: kept, never spoken or counted (owner, 2026-12-12).
        if (Global6000Tuning.NavTuningKeyFor.TryGetValue(varName, out var tuningKey)
            && !Global6000Tuning.NavChangeSpeaks(_lastValue.TryGetValue(tuningKey, out double tuning) ? tuning : null))
            return true;

        // An app echo or a Ctrl+M mute: the state is kept, nothing is spoken or counted.
        if (announcer.Suppressed || IsOwnWriteEcho(varName)) return true;

        string? line = Describe(def, value, varName);
        if (line == null) return true;

        if (panelSwitch)
        {
            _burstAnnouncer = announcer;
            if (!_burst.Record(Clock()))
            {
                EnsureBurstTimer();
                return true;
            }
        }
        announcer.Announce(line);
        return true;
    }

    /// <summary>"Name: position", a tuning value in its own format (<see cref="Global6000Tuning.FormatValue"/>),
    /// or the value invariant-formatted when no position matches.</summary>
    internal static string? Describe(SimVarDefinition def, double value, string varKey)
    {
        if (Global6000Tuning.FormatValue(varKey, value) is { } tuned) return $"{def.DisplayName}: {tuned}";
        if (def.ValueDescriptions.TryGetValue(value, out var position)) return $"{def.DisplayName}: {position}";
        if (def.OnlyAnnounceValueDescriptionMatches) return null;
        return string.Create(CultureInfo.InvariantCulture, $"{def.DisplayName}: {value:0.###}");
    }

    /// <summary>Speaks the burst summary once the burst has gone quiet. Runs on the timer, outside
    /// MainForm's mute wrap; a muted switch is never counted, so every switch the summary counts is
    /// one the pilot hears.</summary>
    internal void TickBurstSummary(ScreenReaderAnnouncer announcer)
    {
        if (_burst.TakeSummary(Clock()) is not { } summary) return;
        _burstTimer?.Stop();
        announcer.Announce(summary);
    }

    private void EnsureBurstTimer()
    {
        if (_burstTimer == null)
        {
            _burstTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _burstTimer.Tick += (_, _) => { if (_burstAnnouncer != null) TickBurstSummary(_burstAnnouncer); };
        }
        _burstTimer.Start();
    }

    /// <summary>Drops everything pending, so nothing reaches the aircraft that follows.</summary>
    private void ResetAnnouncements()
    {
        _burstTimer?.Stop();
        _burstTimer?.Dispose();
        _burstTimer = null;
        _burstAnnouncer = null;
        _burst.Reset();
        _lastValue.Clear();
        _ownWrites.Clear();
        _readbacks.Clear();
        _readbackTimer?.Stop();
        _readbackTimer?.Dispose();
        _readbackTimer = null;
        _readbackAnnouncer = null;
        _mirrorSettleUntil = DateTime.MinValue;
    }

    public override void OnVariableCacheCleared()
    {
        base.OnVariableCacheCleared();
        // A reconnect re-delivers every value: seed them again rather than speak them.
        _lastValue.Clear();
    }
}
