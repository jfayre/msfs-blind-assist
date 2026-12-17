using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// The Global EMS window, from the Global windows list (Ctrl+Shift+F): the captain's EMS (unit 1) as a list
/// of its screen's lines, with its mode keys as buttons. Enter presses a line's left key (select a row,
/// follow a link), Shift+Enter its right key (act on the selected row: run a test, pull or reset a breaker,
/// switch a control). The lines come from <see cref="Global6000EmsView"/>; the EMS reader
/// (coherent-g6000-ems-reader.js) answers through the EMS relay. docs/global-6000.md, "The EMS window".
/// </summary>
public class Global6000EmsForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const string StateTypeConnected = "fbw_efb_connected";
    private const string StateTypeElements = "fbw_efb_elements";
    private const int ReadbackWindowMs = 2500;

    private static readonly (string Key, string Label)[] ModeButtons =
    {
        ("STAT", "STAT (Alt+S)"), ("SYS", "SYS (Alt+Y)"), ("BUS", "BUS (Alt+B)"),
        ("CNTL", "CNTL (Alt+C)"), ("TEST", "TEST (Alt+T)"), ("EMER", "EMER (Alt+E)"),
        ("PREV_PG", "Previous page (Page Up)"), ("NEXT_PG", "Next page (Page Down)"),
    };

    private readonly IMcduBridge _client;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly System.Windows.Forms.Timer _statusTimer;
    private IntPtr _previousWindow = IntPtr.Zero;

    private TextBox _status = null!;
    private ListBox _display = null!;

    private IReadOnlyList<Global6000FmsItem> _items = Array.Empty<Global6000FmsItem>();
    private IReadOnlyList<EmsLine> _lines = Array.Empty<EmsLine>();
    private readonly HashSet<string> _spokenAlerts = new();
    private string _title = "";
    private string _pages = "";
    private bool _gotElements;
    private bool _resetToTop;
    // The row a press was made on, and its text then: its next change is read back once (CORE-7: a state the
    // screen reader cannot say), while the pilot stays on that page.
    private string? _readbackId;
    private string? _readbackText;
    private DateTime _readbackUntil;

    public Global6000EmsForm(IMcduBridge client, ScreenReaderAnnouncer announcer)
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
        Text = "Global EMS";
        ClientSize = new Size(640, 560);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;

        _display = new ListBox
        {
            Location = new Point(10, 10),
            Size = new Size(620, 400),
            Font = new Font("Consolas", 11f),
            BackColor = Color.Black,
            ForeColor = Color.Lime,
            IntegralHeight = false,
            AccessibleName = "EMS display",
            AccessibleDescription = "One line per row of the EMS. Enter presses the line's left key, Shift+Enter its right key."
        };
        _display.KeyDown += DisplayKeyDown;
        Controls.Add(_display);

        int x = 10, y = 420;
        foreach (var (key, label) in ModeButtons)
        {
            var b = new Button
            {
                Text = label,
                Location = new Point(x, y),
                Size = new Size(150, 30),
                AccessibleName = label
            };
            string k = key;
            b.Click += (_, _) => PressKey(k);
            Controls.Add(b);
            x += 156;
            if (x > 500) { x = 10; y += 36; }
        }

        // VAT-13: the status is a read-only TextBox, in the tab order.
        _status = new TextBox
        {
            Location = new Point(10, 500),
            Size = new Size(620, 25),
            ReadOnly = true,
            Text = "EMS: connecting…",
            AccessibleName = "EMS status"
        };
        Controls.Add(_status);

        FormClosing += (_, e) =>
        {
            // Real app or OS shutdown goes through (a cancel here stalls the updater); else hide.
            if (e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
                return;
            e.Cancel = true;
            _readbackId = null;     // a press's read-back ends with the window
            Hide();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
        ResumeLayout(true);
    }

    // ---- incoming --------------------------------------------------------

    private void SafeBeginInvoke(Action action)
    {
        // A380C-6: the push arrives on the channel's pool thread; the handle can go mid-flight.
        try { if (IsHandleCreated) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void OnStateUpdated(object? sender, EFBStateUpdateEventArgs e)
    {
        if (e.Type == StateTypeConnected) { SafeBeginInvoke(UpdateStatus); return; }
        if (e.Type != StateTypeElements) return;
        var data = new Dictionary<string, string>(e.Data);
        // A read already in flight when the pilot closed the window still arrives: drop it, or the hidden
        // window speaks over the one the pilot went back to. Reopening asks for the page afresh (ShowForm).
        SafeBeginInvoke(() => { if (Visible) ApplyElements(data); });
    }

    private void ApplyElements(IReadOnlyDictionary<string, string> data)
    {
        _gotElements = true;
        _items = Global6000FmsView.Parse(data);
        string title = data.TryGetValue("page", out var p) ? (p ?? "").Trim() : "";
        var lines = Global6000EmsView.Lines(_items);
        string pages = lines.FirstOrDefault(l => l.Id == "pages")?.Text ?? "";

        // What changed, said once: a new page by its title (and its page number when it has more than one),
        // another sheet of the same page by its number, else the pressed row's new state.
        if (title != _title)
        {
            _resetToTop = true;
            _readbackId = null;
            if (title.Length > 0) _announcer.Announce(pages.Length > 0 ? title + ", " + pages : title);
            else if (lines.Count == 1 && lines[0].Id == "state") _announcer.Announce(lines[0].Text);
        }
        else if (pages != _pages && pages.Length > 0)
        {
            _resetToTop = true;
            _readbackId = null;
            _announcer.Announce(pages);
        }
        else if (_readbackId != null)
        {
            var row = lines.FirstOrDefault(l => l.Id == _readbackId);
            if (DateTime.UtcNow > _readbackUntil || row == null) _readbackId = null;
            else if (row.Text != _readbackText) { _announcer.Announce(row.Text); _readbackId = null; }
        }
        _title = title;
        _pages = pages;

        foreach (var alert in Global6000FmsView.NewAlerts(_items, _spokenAlerts)) _announcer.Announce(alert);
        Rebuild(lines);
        UpdateStatus();
    }

    private void Rebuild(IReadOnlyList<EmsLine> lines)
    {
        string? keepId = SelectedLine()?.Id;
        int keepIndex = _display.SelectedIndex;
        _lines = lines;
        DisplayList.UpdateInPlace(_display, _lines.Select(l => l.Text).ToList());
        int target = -1;
        if (_lines.Count > 0)
        {
            if (_resetToTop) target = 0;
            else
            {
                target = Math.Clamp(keepIndex, 0, _lines.Count - 1);
                for (int i = 0; i < _lines.Count; i++) if (_lines[i].Id == keepId) { target = i; break; }
            }
        }
        _resetToTop = false;
        if (target >= 0 && _display.SelectedIndex != target) _display.SelectedIndex = target;
    }

    private void UpdateStatus()
    {
        string text = !_client.IsBridgeConnected
            ? "EMS not connected. Make sure the simulator is running and the Global is loaded."
            : _gotElements ? $"EMS connected{(_title.Length > 0 ? ", " + _title : "")}" : "EMS connected, reading the EMS…";
        if (_status.Text != text) _status.Text = text;
    }

    // ---- actions ---------------------------------------------------------

    private EmsLine? SelectedLine()
    {
        int i = _display.SelectedIndex;
        return i >= 0 && i < _lines.Count ? _lines[i] : null;
    }

    private void PressKey(string key)
    {
        _client.EnqueueCommand("press_key", new Dictionary<string, string> { ["value"] = key });
        ScheduleRefresh();
    }

    // Re-read twice after a press (as the FMS window), so its result shows even when the first read lands
    // before the EMS has redrawn.
    private void ScheduleRefresh()
    {
        foreach (int delay in new[] { 250, 700 })
        {
            var t = new System.Windows.Forms.Timer { Interval = delay };
            t.Tick += (_, _) => { t.Stop(); t.Dispose(); _client.EnqueueCommand("get_display_elements"); };
            t.Start();
        }
    }

    private void PressLine(bool right)
    {
        var line = SelectedLine();
        string? key = line == null ? null : right ? Global6000EmsView.RightKey(line) : Global6000EmsView.LeftKey(line);
        if (line == null || key == null) { _announcer.Announce("No key on this line"); return; }
        if (line.Id.StartsWith("row:", StringComparison.Ordinal))
        {
            _readbackId = line.Id;
            _readbackText = line.Text;
            _readbackUntil = DateTime.UtcNow.AddMilliseconds(ReadbackWindowMs);
        }
        PressKey(key);
    }

    private void DisplayKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Return || (e.Modifiers != Keys.None && e.Modifiers != Keys.Shift)) return;
        PressLine(right: e.Modifiers == Keys.Shift);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5) { _client.EnqueueCommand("get_display_elements"); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        if (Global6000EmsView.KeyForShortcut(keyData) is { } key) { PressKey(key); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _client.StateUpdated -= OnStateUpdated;
            _statusTimer.Stop();
            _statusTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
