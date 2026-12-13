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
    private readonly Dictionary<string, DateTime> _readbacks = new();
    private HashSet<string>? _panelSwitchKeys;
    private System.Windows.Forms.Timer? _burstTimer;
    private ScreenReaderAnnouncer? _burstAnnouncer;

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
    /// (CORE-7), muted row or not, and never counted by the burst gate (G6K-6).</summary>
    internal void ExpectReadback(string varKey) => _readbacks[varKey] = Clock();

    private bool TakeReadback(string varKey)
    {
        if (!_readbacks.Remove(varKey, out var at)) return false;
        return (Clock() - at).TotalMilliseconds <= ReadbackWindowMs;
    }

    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        if (base.ProcessSimVarUpdate(varName, value, announcer)) return true;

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
    }

    public override void OnVariableCacheCleared()
    {
        base.OnVariableCacheCleared();
        // A reconnect re-delivers every value: seed them again rather than speak them.
        _lastValue.Clear();
    }
}
