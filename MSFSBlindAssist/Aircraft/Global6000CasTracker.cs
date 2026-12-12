using System.Globalization;
using System.Text;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Decides which Global CAS messages BA speaks, from the aircraft's displayed list
/// (<c>proline_cas_active_set</c>, republished about once a second). Pure logic with the clock passed
/// in; MainForm feeds it each list the CAS client reads and speaks what <see cref="Update"/> returns.
/// <list type="bullet">
/// <item>A message is new when its uuid was not in the previous list. A clearing is never spoken.</item>
/// <item>The first list after construction or <see cref="Reset"/> (every reconnect) is the cockpit as
/// found: taken silently, so connecting never recites the messages already showing (G6K-7).</item>
/// <item>A uuid that left the list and returns within the repeat window is not spoken again.</item>
/// <item>A level the pilot muted in Ctrl+M is neither spoken nor counted.</item>
/// <item>Non-warnings pass a burst gate: past <c>threshold</c> within the burst window of each other
/// the rest are held, and <see cref="TakeSummary"/> gives one line once the burst has gone quiet.
/// Warnings always speak, first, and are never counted.</item>
/// </list>
/// </summary>
public sealed class Global6000CasTracker
{
    private readonly int _threshold;
    private readonly TimeSpan _burstWindow;
    private readonly TimeSpan _repeatWindow;

    private List<Global6000CasMessage> _current = new();
    private readonly Dictionary<string, DateTime> _leftAt = new();
    private int _count;
    private int _held;
    private bool _inBurst;
    private DateTime _last = DateTime.MinValue;

    public Global6000CasTracker(int threshold = 3, TimeSpan? burstWindow = null, TimeSpan? repeatWindow = null)
    {
        _threshold = threshold;
        _burstWindow = burstWindow ?? TimeSpan.FromMilliseconds(1500);
        _repeatWindow = repeatWindow ?? TimeSpan.FromSeconds(5);
    }

    /// <summary>The last list, in the aircraft's order, for the messages window.</summary>
    public IReadOnlyList<Global6000CasMessage> Current => _current;

    /// <summary>False until the first list arrives (and again after <see cref="Reset"/>).</summary>
    public bool HasList { get; private set; }

    /// <summary>Takes a new list; returns the messages to speak now, warnings first.</summary>
    public IReadOnlyList<Global6000CasMessage> Update(IReadOnlyList<(string Uuid, int Priority)> active,
        DateTime now, Func<Global6000CasLevel, bool> muted)
    {
        var next = active.Select(a => Global6000Cas.From(a.Uuid, a.Priority)).ToList();
        var before = _current.Select(m => m.Uuid).ToHashSet(StringComparer.Ordinal);
        var after = next.Select(m => m.Uuid).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in before.Where(u => !after.Contains(u))) _leftAt[gone] = now;

        bool baseline = !HasList;
        _current = next;
        HasList = true;
        if (baseline) return Array.Empty<Global6000CasMessage>();

        var fresh = new List<Global6000CasMessage>();
        foreach (var m in next)
        {
            if (before.Contains(m.Uuid)) continue;
            bool flapped = _leftAt.TryGetValue(m.Uuid, out var left) && now - left < _repeatWindow;
            _leftAt.Remove(m.Uuid);
            if (flapped || muted(m.Level)) continue;
            fresh.Add(m);
        }

        var spoken = fresh.Where(m => m.Level == Global6000CasLevel.Warning).ToList();
        foreach (var m in fresh.Where(m => m.Level != Global6000CasLevel.Warning))
            if (Record(now)) spoken.Add(m);
        return spoken;
    }

    // The SwitchBurst shape: true means speak; false means held in a burst.
    private bool Record(DateTime now)
    {
        if (!_inBurst && now - _last >= _burstWindow) _count = 0;
        _count++;
        _last = now;
        if (!_inBurst && _count > _threshold) _inBurst = true;
        if (!_inBurst) return true;
        _held++;
        return false;
    }

    /// <summary>"5 more messages", once, when a burst has been quiet for the burst window; otherwise null.</summary>
    public string? TakeSummary(DateTime now)
    {
        if (!_inBurst || now - _last < _burstWindow) return null;
        string line = _held == 1
            ? "1 more message"
            : string.Create(CultureInfo.InvariantCulture, $"{_held} more messages");
        _inBurst = false;
        _count = 0;
        _held = 0;
        return line;
    }

    /// <summary>Forgets everything: the next list is a baseline again.</summary>
    public void Reset()
    {
        _current = new();
        _leftAt.Clear();
        HasList = false;
        _inBurst = false;
        _count = 0;
        _held = 0;
        _last = DateTime.MinValue;
    }

    private static readonly (Global6000CasLevel Level, string Heading)[] Groups =
    {
        (Global6000CasLevel.Warning, "Warnings"),
        (Global6000CasLevel.Caution, "Cautions"),
        (Global6000CasLevel.Advisory, "Advisories"),
        (Global6000CasLevel.Status, "Status"),
    };

    /// <summary>The messages window's text: each level present as "Cautions (2):", then its messages.</summary>
    public static string WindowText(IReadOnlyList<Global6000CasMessage> current, bool hasList)
    {
        if (!hasList) return "Waiting for the aircraft's messages.";
        if (current.Count == 0) return "No messages.";
        var sb = new StringBuilder();
        foreach (var (level, heading) in Groups)
        {
            var group = current.Where(m => m.Level == level).ToList();
            if (group.Count == 0) continue;
            sb.Append(string.Create(CultureInfo.InvariantCulture, $"{heading} ({group.Count}):")).Append('\n');
            foreach (var m in group) sb.Append("  ").Append(m.Words).Append('\n');
        }
        return sb.ToString().TrimEnd('\n');
    }
}
