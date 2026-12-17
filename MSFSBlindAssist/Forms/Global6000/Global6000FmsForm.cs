using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// The Global FMS window (Shift+M), laid out and keyed like the FlyByWire A380's MFD window
/// (FBWA380MCDUForm): a "Go to FMS page" list, one display line per item of the FMS page on the pedestal
/// display, a scratchpad, and the keypad's keys as buttons. The lines come from
/// <see cref="Global6000FmsView"/>; the reader on display 4 (coherent-g6000-fms-reader.js) answers the
/// client's commands. docs/global-6000.md, "The FMS window".
/// </summary>
public class Global6000FmsForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const string StateTypeConnected = "fbw_efb_connected";
    private const string StateTypeElements = "fbw_efb_elements";
    private const string PageKey = "choice:Page";

    private readonly IMcduBridge _client;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly System.Windows.Forms.Timer _statusTimer;
    private readonly System.Windows.Forms.Timer _pageNavTimer = new() { Interval = 350 };
    private IntPtr _previousWindow = IntPtr.Zero;

    private Label _status = null!;
    private ComboBox _pagePicker = null!;
    private ListBox _display = null!;
    private TextBox _scratchpad = null!;

    private IReadOnlyList<Global6000FmsItem> _items = Array.Empty<Global6000FmsItem>();
    private IReadOnlyList<Global6000FmsLine> _lines = Array.Empty<Global6000FmsLine>();
    private readonly HashSet<string> _spokenAlerts = new();
    private string? _expandedKey;
    private string? _selectId;          // a line to land on at the next rebuild (a collapsed choice)
    private string _page = "";
    private string? _popup;             // the open pop-up's title; the window shows only it
    private string? _beforePopupId;     // the page line to come back to when it closes
    private bool _resetToTop;
    private bool _gotElements;
    private bool _syncingPicker;

    public Global6000FmsForm(IMcduBridge client, ScreenReaderAnnouncer announcer)
    {
        _client = client;
        _announcer = announcer;
        InitializeComponent();
        _statusTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        _client.StateUpdated += OnStateUpdated;
    }

    public void ShowForm()
    {
        _previousWindow = GetForegroundWindow();
        if (!Visible) Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        _client.EnqueueCommand("get_display_elements");
        _display.Focus();
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        Text = "Global FMS";
        ClientSize = new Size(640, 640);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;

        _status = new Label
        {
            Text = "FMS: connecting…",
            Location = new Point(10, 10),
            Size = new Size(400, 50),
            AutoSize = false,
            AccessibleName = "FMS status"
        };
        Controls.Add(_status);

        _pagePicker = new ComboBox
        {
            Location = new Point(420, 10),
            Size = new Size(210, 25),
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Go to FMS page",
            AccessibleDescription = "Jump to any FMS page."
        };
        // As the A380 window: a closed list fires per arrow key, so go to the page only once the pilot
        // stops arrowing (350 ms), never to each page passed over.
        _pageNavTimer.Tick += (_, _) => { _pageNavTimer.Stop(); GoToPickedPage(); };
        _pagePicker.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPicker) return;
            _pageNavTimer.Stop();
            _pageNavTimer.Start();
        };
        Controls.Add(_pagePicker);

        _display = new ListBox
        {
            Location = new Point(10, 66),
            Size = new Size(620, 440),
            Font = new Font("Consolas", 11f),
            BackColor = Color.Black,
            ForeColor = Color.Lime,
            IntegralHeight = false,
            AccessibleName = "FMS display",
            AccessibleDescription = "One field per line. Enter sends the scratchpad here, or activates the line. Delete clears a field."
        };
        _display.KeyDown += DisplayKeyDown;
        Controls.Add(_display);

        _scratchpad = new TextBox
        {
            Location = new Point(10, 514),
            Size = new Size(620, 25),
            AccessibleName = "Scratchpad input",
            AccessibleDescription = "Type here, then go to the display and press Enter on the field. Enter here sends to the selected field. Escape clears."
        };
        _scratchpad.KeyDown += ScratchpadKeyDown;
        Controls.Add(_scratchpad);

        int x = 10, y = 548;
        foreach (var (key, label) in Global6000FmsKeys.Buttons)
        {
            var b = new Button
            {
                Text = label,
                Location = new Point(x, y),
                Size = new Size(74, 30),
                AccessibleName = label.Replace("&", "")
            };
            string k = key;
            b.Click += (_, _) => PressKey(k);
            Controls.Add(b);
            x += 78;
        }

        FormClosing += (_, e) =>
        {
            // Real app or OS shutdown goes through (a cancel here stalls the updater); else hide.
            if (e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
                return;
            e.Cancel = true;
            Hide();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
        ResumeLayout(true);
    }

    // ---- incoming --------------------------------------------------------

    private void SafeBeginInvoke(Action action)
    {
        // A380C-6: the push arrives on the client's pool thread; the handle can go mid-flight.
        try { if (IsHandleCreated) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void OnStateUpdated(object? sender, EFBStateUpdateEventArgs e)
    {
        if (e.Type == StateTypeConnected) { SafeBeginInvoke(UpdateStatus); return; }
        if (e.Type != StateTypeElements) return;
        var data = new Dictionary<string, string>(e.Data);
        SafeBeginInvoke(() => ApplyElements(data));
    }

    private void ApplyElements(IReadOnlyDictionary<string, string> data)
    {
        _gotElements = true;
        _items = Global6000FmsView.Parse(data);
        string page = data.TryGetValue("page", out var p) ? (p ?? "").Trim() : "";
        if (page.Length > 0 && page != _page)
        {
            _page = page;
            _expandedKey = null;
            _resetToTop = true;
            _announcer.Announce(page);
        }
        bool popupOpened = TrackPopup();
        if (_expandedKey != null && !_items.Any(i => i.Key == _expandedKey && i.IsChoice)) _expandedKey = null;
        foreach (var alert in Global6000FmsView.NewAlerts(_items, _spokenAlerts)) _announcer.Announce(alert);
        SyncPagePicker();
        int before = _display.SelectedIndex;
        Rebuild();
        if (popupOpened) FocusPopup(before);
        UpdateStatus();
    }

    /// <summary>
    /// Notes a pop-up opening or closing; true when one opened (or another replaced it). Opening, the list
    /// starts at its top and the page line in use is kept; closing, that line is selected again.
    /// </summary>
    private bool TrackPopup()
    {
        string? popup = Global6000FmsView.PopupTitle(_items);
        if (popup == _popup) return false;
        bool opened = popup != null;
        if (opened)
        {
            if (_popup == null) _beforePopupId = SelectedLine()?.Id;
            _expandedKey = null;
            _resetToTop = true;
        }
        else
        {
            _selectId = _beforePopupId;
            _beforePopupId = null;
        }
        _popup = popup;
        return opened;
    }

    // The focus goes to the pop-up's first line, which the screen reader then reads; said aloud only when
    // it would not be (the window in the background, or the list already on its first line).
    private void FocusPopup(int indexBefore)
    {
        if (ContainsFocus && !_display.Focused) { _display.Focus(); return; }
        if (!ContainsFocus || indexBefore == 0) _announcer.Announce(_popup!);
    }

    /// <summary>Closes the open pop-up: its Close key, else IDX for INDEX (which has none); false with none open.</summary>
    private bool ClosePopup()
    {
        if (_popup == null) return false;
        var close = Global6000FmsView.PopupClose(_items);
        if (close != null) Send("click_display_element", close.Idx);
        else if (_popup == "INDEX") PressKey("IDX");
        else _announcer.Announce("This pop-up has no close button");
        return true;
    }

    private void Rebuild()
    {
        string? keepId = _selectId ?? SelectedLine()?.Id;
        int keepIndex = _display.SelectedIndex;
        _selectId = null;
        _lines = Global6000FmsView.Lines(_items, _expandedKey);
        DisplayList.UpdateInPlace(_display, _lines.Select(l => l.Text).ToList());
        int target = _resetToTop ? (_lines.Count > 0 ? 0 : -1) : Global6000FmsView.Restore(_lines, keepId, keepIndex);
        _resetToTop = false;
        if (target >= 0 && _display.SelectedIndex != target) _display.SelectedIndex = target;
    }

    private void SyncPagePicker()
    {
        var page = _items.FirstOrDefault(i => i.Key == PageKey);
        if (page == null) return;
        _syncingPicker = true;
        try
        {
            if (!_pagePicker.Items.Cast<string>().SequenceEqual(page.Options))
            {
                _pagePicker.Items.Clear();
                foreach (var o in page.Options) _pagePicker.Items.Add(o);
            }
            // Never move the list under the pilot: not while it is open, focused or about to go to a page.
            int at = page.Options.ToList().IndexOf(page.Value);
            bool inUse = _pagePicker.DroppedDown || _pagePicker.Focused || _pageNavTimer.Enabled;
            if (!inUse && _pagePicker.SelectedIndex != at) _pagePicker.SelectedIndex = at;
        }
        finally { _syncingPicker = false; }
    }

    private void UpdateStatus()
    {
        string text = !_client.IsBridgeConnected
            ? "FMS not connected. Make sure the simulator is running, the Global is loaded and its displays are powered."
            : _gotElements ? $"FMS connected{(_page.Length > 0 ? ", " + _page : "")}" : "FMS connected, reading the display…";
        if (_status.Text != text) _status.Text = text;
    }

    // ---- actions ---------------------------------------------------------

    private Global6000FmsLine? SelectedLine()
    {
        int i = _display.SelectedIndex;
        return i >= 0 && i < _lines.Count ? _lines[i] : null;
    }

    private void Send(string command, int idx, string? value = null)
    {
        var payload = new Dictionary<string, string> { ["index"] = idx.ToString() };
        if (value != null) payload["value"] = value;
        _client.EnqueueCommand(command, payload);
        ScheduleRefresh();
    }

    private void PressKey(string key)
    {
        _client.EnqueueCommand("press_key", new Dictionary<string, string> { ["value"] = key });
        ScheduleRefresh();
    }

    private void GoToPickedPage()
    {
        if (_syncingPicker || _pagePicker.SelectedItem is not string target) return;
        var page = _items.FirstOrDefault(i => i.Key == PageKey);
        if (page == null || target == page.Value) return;
        Send("set_element_value", page.Idx, target);
    }

    // Re-read twice after an action (the A380 window's 250/700 ms), so its result shows even when the
    // first read lands before the display has redrawn.
    private void ScheduleRefresh()
    {
        foreach (int delay in new[] { 250, 700 })
        {
            var t = new System.Windows.Forms.Timer { Interval = delay };
            t.Tick += (_, _) => { t.Stop(); t.Dispose(); _client.EnqueueCommand("get_display_elements"); };
            t.Start();
        }
    }

    private void Collapse(Global6000FmsItem choice)
    {
        _expandedKey = null;
        _selectId = choice.Key;
        Rebuild();
    }

    /// <summary>The scratchpad's text into a field or choice; false when the line takes no entry.</summary>
    private bool SendEntry(Global6000FmsItem? item)
    {
        string text = _scratchpad.Text;
        if (item == null || !(item.IsField || item.IsChoice)) return false;
        if (item.Disabled) { _announcer.Announce("Unavailable"); return true; }
        Send("set_element_value", item.Idx, text);
        _scratchpad.Text = "";
        _announcer.Announce(text);
        if (item.IsChoice && _expandedKey == item.Key) Collapse(item);
        return true;
    }

    private void Clear(Global6000FmsItem? item)
    {
        if (item == null || !item.IsField) { _announcer.Announce("Cannot be cleared"); return; }
        if (item.Disabled) { _announcer.Announce("Unavailable"); return; }
        Send("delete_element_value", item.Idx);
        _announcer.Announce("Cleared");
    }

    private void DisplayKeyDown(object? sender, KeyEventArgs e)
    {
        var line = SelectedLine();
        var item = line?.Item;
        switch (e.KeyCode)
        {
            case Keys.Return when e.Modifiers == Keys.None:
                ActivateLine(line);
                break;
            case Keys.Escape when _expandedKey != null:
                var open = _items.FirstOrDefault(i => i.Key == _expandedKey);
                if (open != null) Collapse(open); else { _expandedKey = null; Rebuild(); }
                break;
            case Keys.Escape when _popup != null:
                ClosePopup();
                break;
            case Keys.Delete:
                Clear(line?.Option != null ? null : item);
                break;
            case Keys.Back:
                // CLR, as the A380 window: the scratchpad first, then the selected field.
                if (_scratchpad.Text.Length > 0) { _scratchpad.Text = ""; _announcer.Announce("Scratchpad cleared"); }
                else Clear(line?.Option != null ? null : item);
                break;
            default:
                return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void ActivateLine(Global6000FmsLine? line)
    {
        var item = line?.Item;
        if (line == null || item == null) return;
        if (line.Option != null)
        {
            // An option of an expanded choice: choose it (said back, as the A380 window says an entry).
            if (item.Disabled || line.Option.EndsWith(", unavailable", StringComparison.Ordinal)) { _announcer.Announce("Unavailable"); return; }
            Send("set_element_value", item.Idx, line.Option);
            _announcer.Announce(line.Option);
            Collapse(item);
            return;
        }
        if (_scratchpad.Text.Length > 0 && SendEntry(item)) return;
        if (!(item.IsField || item.IsChoice || item.IsButton)) return;
        if (item.Disabled) { _announcer.Announce("Unavailable"); return; }
        if (item.IsChoice)
        {
            _expandedKey = item.Key;
            _selectId = item.Key + "\u001f" + (item.Options.Contains(item.Value) ? item.Value : item.Options.FirstOrDefault() ?? "");
            Rebuild();
            return;
        }
        if (item.IsField)
        {
            // Measured 2026-12-13: pressing a field with an empty scratchpad copies its value into the
            // FMS's own scratchpad, which the pilot cannot see here. Do that in BA's scratchpad instead,
            // so the value can be edited and sent back with Enter.
            _scratchpad.Text = item.Value;
            _scratchpad.Focus();
            _scratchpad.SelectAll();
            return;
        }
        Send("click_display_element", item.Idx);
    }

    private void ScratchpadKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return && e.Modifiers == Keys.None)
        {
            if (_scratchpad.Text.Length > 0 && !SendEntry(SelectedLine()?.Item))
                _announcer.Announce("Choose a field first");
        }
        else if (e.KeyCode == Keys.Escape)
        {
            if (_scratchpad.Text.Length > 0) { _scratchpad.Text = ""; _announcer.Announce("Scratchpad cleared"); }
            else if (!ClosePopup()) return;
        }
        else return;
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5) { _client.EnqueueCommand("get_display_elements"); return true; }
        // Escape on a keypad button or the page list closes an open pop-up; the display and the scratchpad
        // handle their own Escape first (collapse a choice, clear the scratchpad).
        if (keyData == Keys.Escape && !_display.Focused && !_scratchpad.Focused && !_pagePicker.DroppedDown && ClosePopup()) return true;
        if (keyData == (Keys.Alt | Keys.S)) { _scratchpad.Focus(); return true; }
        if (keyData == (Keys.Control | Keys.Up)) keyData = Keys.PageUp;
        else if (keyData == (Keys.Control | Keys.Down)) keyData = Keys.PageDown;
        if (Global6000FmsKeys.KeyFor(keyData) is { } key)
        {
            PressKey(key);
            if (key == "PREV") _announcer.Announce("Previous page");
            else if (key == "NEXT") _announcer.Announce("Next page");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _client.StateUpdated -= OnStateUpdated;
            _statusTimer.Stop();
            _statusTimer.Dispose();
            _pageNavTimer.Stop();
            _pageNavTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
