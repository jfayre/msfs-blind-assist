namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// One item the Global FMS reader (coherent-g6000-fms-reader.js) sends: <see cref="Type"/> is its
/// control type ("text" for a field, "select" for a choice, "" otherwise), <see cref="Kind"/> its kind
/// (button, static, heading, alert). <see cref="Idx"/> is the reader's handle; <see cref="Key"/> its
/// identity across reads.
/// </summary>
public sealed record Global6000FmsItem(int Idx, string Key, string Text, string Value, string Type, string Kind,
                                       bool Disabled, IReadOnlyList<string> Options, string Live)
{
    public bool IsField => Type == "text";
    public bool IsChoice => Type == "select";
    public bool IsButton => Kind == "button";

    /// <summary>The reader's tag: "popup" for a line of an open pop-up, "popup-close" for its Close key.</summary>
    public string Tag { get; init; } = "";
    public bool IsPopup => Tag is "popup" or "popup-close";
    public bool IsPopupClose => Tag == "popup-close";
}

/// <summary>A line of the window: an item, or one option of an expanded choice (<see cref="Option"/>).</summary>
public sealed record Global6000FmsLine(string Text, Global6000FmsItem? Item, string? Option, string Id);

/// <summary>
/// The Global FMS window's lines (docs/global-6000.md, "The FMS window"), worded as the A380 MFD window
/// reads its own: "NAME: value, edit", "NAME: value, combo box, collapsed", an expanded choice's options
/// below it as "OPTION, option", "TEXT, button", ", dimmed" for an unavailable control.
/// </summary>
public static class Global6000FmsView
{
    private const char OptionSeparator = '\u001f';
    private const string ReaderUnavailable = ", unavailable";

    /// <summary>The items of a client elements push (items.N.*), in the reader's order.</summary>
    public static IReadOnlyList<Global6000FmsItem> Parse(IReadOnlyDictionary<string, string> data)
    {
        var byPos = new SortedDictionary<int, Dictionary<string, string>>();
        foreach (var kv in data)
        {
            if (!kv.Key.StartsWith("items.", StringComparison.Ordinal)) continue;
            var parts = kv.Key.Split('.');
            if (parts.Length != 3 || !int.TryParse(parts[1], out int pos)) continue;
            if (!byPos.TryGetValue(pos, out var f)) byPos[pos] = f = new Dictionary<string, string>();
            f[parts[2]] = kv.Value;
        }
        var items = new List<Global6000FmsItem>(byPos.Count);
        foreach (var f in byPos.Values)
        {
            string Get(string k) => f.TryGetValue(k, out var v) ? v ?? "" : "";
            int.TryParse(Get("aidx"), out int idx);
            string opts = Get("options");
            items.Add(new Global6000FmsItem(idx, Get("key"), Get("text"), Get("value"), Get("type"), Get("kind"),
                Get("disabled") == "true", opts.Length == 0 ? Array.Empty<string>() : opts.Split(OptionSeparator), Get("live"))
                { Tag = Get("tag") });
        }
        return items;
    }

    /// <summary>The open pop-up's title (its heading, else its first line), or null with none open.</summary>
    public static string? PopupTitle(IReadOnlyList<Global6000FmsItem> items)
    {
        var popup = items.Where(i => i.IsPopup).ToList();
        if (popup.Count == 0) return null;
        return (popup.FirstOrDefault(i => i.Kind == "heading") ?? popup[0]).Text;
    }

    /// <summary>The open pop-up's Close key, or null when it has none (INDEX) or none is open.</summary>
    public static Global6000FmsItem? PopupClose(IReadOnlyList<Global6000FmsItem> items)
        => items.FirstOrDefault(i => i.IsPopupClose);

    /// <summary>
    /// The window's lines; the choice keyed <paramref name="expandedKey"/> lists its options. While a
    /// pop-up is open, only its lines: the page under it is hidden as it is on the display.
    /// </summary>
    public static IReadOnlyList<Global6000FmsLine> Lines(IReadOnlyList<Global6000FmsItem> items, string? expandedKey)
    {
        if (items.Any(i => i.IsPopup)) items = items.Where(i => i.IsPopup).ToList();
        var lines = new List<Global6000FmsLine>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            string id = it.Key.Length > 0 ? it.Key : "#" + i;
            string dim = it.Disabled ? ", dimmed" : "";
            if (it.IsField)
            {
                lines.Add(new($"{it.Text}: {(it.Value.Length > 0 ? it.Value : "empty")}, edit{dim}", it, null, id));
            }
            else if (it.IsChoice)
            {
                bool open = expandedKey != null && it.Key == expandedKey;
                string value = it.Value.Length > 0 ? it.Value : "none";
                lines.Add(new($"{it.Text}: {value}, combo box, {(open ? "expanded" : "collapsed")}{dim}", it, null, id));
                if (!open) continue;
                foreach (var o in it.Options)
                    lines.Add(new($"{o}, option{(o == it.Value ? ", selected" : "")}", it, o, id + OptionSeparator + o));
            }
            else if (string.IsNullOrWhiteSpace(it.Text))
            {
                continue;
            }
            else if (it.IsButton)
            {
                string text = it.Disabled && it.Text.EndsWith(ReaderUnavailable, StringComparison.Ordinal)
                    ? it.Text[..^ReaderUnavailable.Length] : it.Text;
                lines.Add(new($"{text}, button{dim}", it, null, id));
            }
            else
            {
                lines.Add(new(it.Text, it, null, id));
            }
        }
        return lines;
    }

    /// <summary>The line with identity <paramref name="id"/>, else <paramref name="oldIndex"/> kept in range; -1 with no lines.</summary>
    public static int Restore(IReadOnlyList<Global6000FmsLine> lines, string? id, int oldIndex)
    {
        if (lines.Count == 0) return -1;
        if (id != null)
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Id == id) return i;
        return Math.Clamp(oldIndex, 0, lines.Count - 1);
    }

    /// <summary>
    /// The text of each live item (an FMS reply or refusal, a wrong-page notice) not yet spoken, once per
    /// key and text; one that leaves the page is forgotten, so the alert speaks again if it comes back.
    /// </summary>
    public static IReadOnlyList<string> NewAlerts(IReadOnlyList<Global6000FmsItem> items, ISet<string> spoken)
    {
        var now = new HashSet<string>();
        var speak = new List<string>();
        foreach (var it in items)
        {
            if (it.Live.Length == 0 || string.IsNullOrWhiteSpace(it.Text)) continue;
            // Key and text: the relay keeps one key for its changing waiting messages.
            string key = it.Key + OptionSeparator + it.Text;
            now.Add(key);
            if (!spoken.Contains(key)) speak.Add(it.Text);
        }
        spoken.Clear();
        spoken.UnionWith(now);
        return speak;
    }
}
