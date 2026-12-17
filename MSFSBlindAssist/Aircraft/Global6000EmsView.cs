using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// A line of the Global EMS window: <see cref="Id"/> is the reader's key ("title", "row:3", "lsk:2", "pages"),
/// <see cref="Left"/> and <see cref="Right"/> the EMS keys Enter and Shift+Enter press on it (null for none).
/// </summary>
public sealed record EmsLine(string Id, string Text, string? Left, string? Right);

/// <summary>
/// The Global EMS window's lines and keys (docs/global-6000.md, "The EMS window"), from the EMS reader's elements
/// (coherent-g6000-ems-reader.js), parsed as the FMS window's (<see cref="Global6000FmsView.Parse"/>).
/// A row reads "NAME: STATE" with ", selected" when the EMS has it selected; its left key selects it and its
/// right key acts on it. A link of an index page (SYS, BUS) is its own line, and both keys press its side.
/// </summary>
public static class Global6000EmsView
{
    public static IReadOnlyList<EmsLine> Lines(IReadOnlyList<Global6000FmsItem> items)
    {
        var lines = new List<EmsLine>(items.Count);
        foreach (var it in items)
        {
            string id = it.Key;
            if (TryRow(id, "row:", out int n))
            {
                string text = it.Value.Length == 0 ? it.Text : it.Text + ": " + it.Value;
                if (it.Tag == "selected") text += ", selected";
                lines.Add(new EmsLine(id, text, "LSK" + n, "RSK" + n));
            }
            else if (TryRow(id, "lsk:", out n)) lines.Add(new EmsLine(id, it.Text, "LSK" + n, "LSK" + n));
            else if (TryRow(id, "rsk:", out n)) lines.Add(new EmsLine(id, it.Text, "RSK" + n, "RSK" + n));
            else lines.Add(new EmsLine(id, it.Text, null, null));
        }
        return lines;
    }

    private static bool TryRow(string id, string prefix, out int n)
    {
        n = 0;
        return id.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(id.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out n)
            && n >= 1 && n <= 6;
    }

    public static string? LeftKey(EmsLine line) => line.Left;

    public static string? RightKey(EmsLine line) => line.Right;

    /// <summary>The EMS key a window shortcut presses: Alt+S STAT, Alt+Y SYS, Alt+B BUS, Alt+C CNTL, Alt+T TEST,
    /// Alt+E EMER, Page Up PREV_PG, Page Down NEXT_PG; null for any other.</summary>
    public static string? KeyForShortcut(Keys keyData) => keyData switch
    {
        Keys.Alt | Keys.S => "STAT",
        Keys.Alt | Keys.Y => "SYS",
        Keys.Alt | Keys.B => "BUS",
        Keys.Alt | Keys.C => "CNTL",
        Keys.Alt | Keys.T => "TEST",
        Keys.Alt | Keys.E => "EMER",
        Keys.PageUp => "PREV_PG",
        Keys.PageDown => "NEXT_PG",
        _ => null,
    };
}
