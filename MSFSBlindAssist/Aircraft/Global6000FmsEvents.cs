namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// What the Global's FMS says without its window open (docs/global-6000.md, "The FMS window"), from the
/// CAS agent's poll: a flight plan change waiting for EXEC, a new FMS message, and the scratchpad's reply
/// to an entry. The first state of an agent subscription is a silent baseline (as G6K-7's CAS list), so
/// a reload never re-reads what already shows.
/// </summary>
public sealed class Global6000FmsEvents
{
    /// <summary>One poll's FMS state: EXEC pending on either FMS, each keypad's scratchpad message, the unseen FMS messages.</summary>
    public sealed record FmsState(bool ExecPending, string? PilotMessage, string? CopilotMessage, IReadOnlyList<string> Messages);

    internal const string ExecPendingLine = "Flight plan modified, EXEC to confirm";

    private bool _baselined;
    private bool _exec;
    private string _pilot = "";
    private string _copilot = "";
    private HashSet<string> _messages = new(StringComparer.Ordinal);

    /// <summary>The lines to speak for this state, in order; none for the first state after construction or <see cref="Reset"/>.
    /// <paramref name="windowShown"/>: the FMS window is open and reads the scratchpad message as its own alert, so it is
    /// noted here but not spoken twice.</summary>
    public IReadOnlyList<string> Take(FmsState state, bool windowShown = false)
    {
        var lines = new List<string>();
        string pilot = state.PilotMessage?.Trim() ?? "";
        string copilot = state.CopilotMessage?.Trim() ?? "";
        var messages = new HashSet<string>(state.Messages.Where(m => !string.IsNullOrWhiteSpace(m)), StringComparer.Ordinal);

        if (_baselined)
        {
            if (state.ExecPending && !_exec) lines.Add(ExecPendingLine);
            // A scratchpad message speaks when it appears; the same text again only after it cleared.
            if (!windowShown && pilot.Length > 0 && pilot != _pilot) lines.Add(pilot);
            if (!windowShown && copilot.Length > 0 && copilot != _copilot && copilot != pilot) lines.Add(copilot);
            foreach (var m in state.Messages)
                if (messages.Contains(m) && !_messages.Contains(m)) lines.Add("FMS message: " + m);
        }

        _baselined = true;
        _exec = state.ExecPending;
        _pilot = pilot;
        _copilot = copilot;
        _messages = messages;
        return lines;
    }

    /// <summary>A new agent subscription: the next state is a baseline.</summary>
    public void Reset() => _baselined = false;
}
