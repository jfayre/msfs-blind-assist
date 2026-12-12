using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// The Global's CAS messages window (Output Alt+E): every current message, grouped Warnings,
/// Cautions, Advisories and Status with a count each, as a read-only list (arrow keys read it,
/// Escape closes). A 1 s timer refreshes it in place (DisplayListBox), so the reader's row is kept
/// while messages come and go. The text comes from <see cref="Aircraft.Global6000CasTracker.WindowText"/>.
/// The <c>HS787EicasForm</c> shape, kept separate so the 787's window is untouched.
/// </summary>
public sealed class Global6000CasForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Func<string> _provider;
    private readonly DisplayListBox _box;
    private readonly System.Windows.Forms.Timer _timer;
    private IntPtr _previousWindow;

    public Global6000CasForm(Func<string> provider)
    {
        _provider = provider;
        Text = "Global 6000 CAS messages";
        Size = new Size(480, 360);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        MinimizeBox = true;
        ShowInTaskbar = true;
        KeyPreview = true;

        _box = new DisplayListBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10f),
            AccessibleName = "CAS messages",
            TabIndex = 0
        };
        Controls.Add(_box);

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => RefreshText();

        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); } };
        FormClosing += (_, _) =>
        {
            _timer.Stop();
            if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow);
        };
    }

    public void ShowForm()
    {
        _previousWindow = GetForegroundWindow();
        RefreshText();
        Show();
        BringToFront();
        Activate();
        TopMost = true;
        TopMost = false;
        _box.Focus();
        _timer.Start();
    }

    private void RefreshText()
    {
        string text;
        try { text = _provider() ?? ""; } catch { return; }
        _box.SetText(text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
