namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's EMS test announcements (docs/global-6000.md, "The EMS window"): "Fire test running" when a test
/// starts, "Fire test ended" when it ends, whoever started it (the EMS window, the EMS in the cockpit, the first
/// officer's EMS). Measured 2026-12-16 on aircraft 1.0.3: <c>L:INI_EMS_TEST_ACTIVE</c> holds the running test's
/// id (0 for none); <c>L:INI_EMS_TEST_ENDED_SEQ</c> steps when one ends and <c>L:INI_EMS_TEST_ENDED_ID</c> names
/// it. The first reading of each, after a connect or a reset, is the cockpit as found: silent.
/// </summary>
public sealed class Global6000EmsTests
{
    private double? _active;
    private double? _seq;

    /// <summary>A new value of the running test's id: "&lt;name&gt; running" when a test starts, else null.</summary>
    public string? OnActive(double value)
    {
        double? before = _active;
        _active = value;
        if (before == null || before == value || value == 0) return null;
        return $"{Name((int)value) ?? "EMS test"} running";
    }

    /// <summary>A new value of the ended-test counter, with the ended test's id: "&lt;name&gt; ended" when it
    /// stepped, else null.</summary>
    public string? OnEnded(double seq, double endedId)
    {
        double? before = _seq;
        _seq = seq;
        if (before == null || before == seq) return null;
        return $"{Name((int)endedId) ?? "EMS test"} ended";
    }

    /// <summary>Forgets both readings, so the next ones seed silently.</summary>
    public void Reset()
    {
        _active = null;
        _seq = null;
    }

    /// <summary>The test's name as the EMS's TEST CONTROL page lists it, in sentence case; null for an unknown id.</summary>
    public static string? Name(int id) => id switch
    {
        1 => "Fire test",
        2 => "Stall test",
        3 => "Aural warning test 1",
        4 => "Aural warning test 2",
        5 => "Lamp test 1",
        6 => "Lamp test 2",
        7 => "RAT test",
        _ => null,
    };
}
