using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft;

/// <summary>A Global CAS message's level, as the aircraft's priority numbers it.</summary>
public enum Global6000CasLevel { Warning = 0, Caution = 1, Advisory = 2, Status = 3 }

/// <summary>One CAS message: its uuid, the level spoken, and the words spoken.</summary>
public readonly record struct Global6000CasMessage(string Uuid, Global6000CasLevel Level, string Words);

/// <summary>
/// The Global's CAS messages as BA speaks them. The aircraft's EventBus list carries only a uuid and
/// a priority; the uuid is <c>cas-&lt;system&gt;-&lt;level&gt;-&lt;words&gt;</c>, and its words, hyphens
/// to spaces, are the displayed text for 678 of the core's 689 messages (measured 2026-12-12; the
/// other 11 show an arrow or "L-R" where the uuid says l, r or both). So BA ships no message table.
/// </summary>
public static class Global6000Cas
{
    /// <summary>Ctrl+M keys, one per level, in the Global's disabled-monitor list.</summary>
    public const string MuteWarnings = "G6K_CAS_WARNING";
    public const string MuteCautions = "G6K_CAS_CAUTION";
    public const string MuteAdvisories = "G6K_CAS_ADVISORY";
    public const string MuteStatus = "G6K_CAS_STATUS";

    private static readonly Regex UuidPattern =
        new(@"^cas-[a-z0-9_]+-(?:warning|caution|advisory|status)-(.+)$", RegexOptions.CultureInvariant);

    /// <summary>The level for a priority; anything outside 0 to 3 is read as status.</summary>
    public static Global6000CasLevel LevelFor(int priority) =>
        priority is >= 0 and <= 3 ? (Global6000CasLevel)priority : Global6000CasLevel.Status;

    /// <summary>The words the uuid carries, upper-cased; the uuid itself when it is not in the CAS form.</summary>
    public static string WordsFor(string uuid)
    {
        var m = UuidPattern.Match(uuid ?? "");
        return m.Success ? m.Groups[1].Value.Replace('-', ' ').ToUpperInvariant() : uuid ?? "";
    }

    public static Global6000CasMessage From(string uuid, int priority) => new(uuid, LevelFor(priority), WordsFor(uuid));

    /// <summary>"Caution: R HYD SOV FAIL".</summary>
    public static string Line(Global6000CasMessage m) => $"{m.Level}: {m.Words}";

    /// <summary>Each message's line and whether it interrupts. Only the first warning interrupts: an
    /// interrupting line cuts off the one before it, so a second warning in the same list would
    /// silence the first. The tracker puts warnings first, so the rest queue behind it in order.</summary>
    public static IReadOnlyList<(string Text, bool Immediate)> Speech(IReadOnlyList<Global6000CasMessage> spoken)
    {
        var lines = new List<(string, bool)>(spoken.Count);
        bool interrupted = false;
        foreach (var m in spoken)
        {
            bool immediate = !interrupted && m.Level == Global6000CasLevel.Warning;
            interrupted |= immediate;
            lines.Add((Line(m), immediate));
        }
        return lines;
    }

    public static string MuteKeyFor(Global6000CasLevel level) => level switch
    {
        Global6000CasLevel.Warning => MuteWarnings,
        Global6000CasLevel.Caution => MuteCautions,
        Global6000CasLevel.Advisory => MuteAdvisories,
        _ => MuteStatus,
    };
}
