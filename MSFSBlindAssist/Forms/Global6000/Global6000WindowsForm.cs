using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// The "Global windows" list (Ctrl+Shift+F in input mode), as the Fenix windows list (FenixWindowsForm): one
/// row per <see cref="Global6000WindowEntry"/>, "Name. Description". Enter or a double-click closes the list and
/// opens the selected window; Escape closes it and hands the foreground back. Nothing is announced beyond a
/// failure to open: the screen reader reads the title, the focused row and the window that opens next.
/// </summary>
public sealed class Global6000WindowsForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly IReadOnlyList<Global6000WindowEntry> _entries;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly ListBox _list;
    private IntPtr _previousWindow;

    public Global6000WindowsForm(IReadOnlyList<Global6000WindowEntry> entries, ScreenReaderAnnouncer announcer)
    {
        _entries = entries;
        _announcer = announcer;

        Text = "Global windows";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        ClientSize = new Size(520, 200);

        _list = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            AccessibleName = "Windows",
        };
        foreach (var entry in entries) _list.Items.Add(ItemText(entry));
        if (entries.Count > 0) _list.SelectedIndex = 0;
        // Claim Enter as an input key so KeyDown reaches us, whatever the form does with dialog keys.
        _list.PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) e.IsInputKey = true; };
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            OpenSelected();
        };
        // Only a double-click ON a row opens it, not one in the empty space under the last row.
        _list.MouseDoubleClick += (_, e) =>
        {
            if (_list.IndexFromPoint(e.Location) >= 0) OpenSelected();
        };
        Controls.Add(_list);
        ActiveControl = _list;
    }

    /// <summary>The shown and spoken text of one row: "Name. Description".</summary>
    public static string ItemText(Global6000WindowEntry entry)
        => string.IsNullOrWhiteSpace(entry.Description) ? entry.Name : $"{entry.Name}. {entry.Description}";

    /// <summary>Shows the list with focus on its first row; on an open list, brings it forward.</summary>
    public void ShowForm()
    {
        // Remembered on the first show only, so a second call from inside the list cannot name the list.
        if (!Visible) _previousWindow = GetForegroundWindow();
        Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        _list.Focus();
    }

    /// <summary>The list closes FIRST, so the window that opens is never behind it; a throw is logged and spoken.</summary>
    private void OpenSelected()
    {
        int index = _list.SelectedIndex;
        if (index < 0 || index >= _entries.Count) return;
        var entry = _entries[index];
        Close();
        try { entry.Open(); }
        catch (Exception ex)
        {
            Log.Error("Global6000", $"Could not open the Global window '{entry.Name}'.", ex);
            _announcer.AnnounceImmediate($"Could not open {entry.Name}.");
        }
    }

    // Escape closes the list, handing the foreground back first while this process still holds it.
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
            Close();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }
}
