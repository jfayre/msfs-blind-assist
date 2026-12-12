using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist;

/// <summary>
/// iniBuilds Global 6000 windows and menu entry.
/// </summary>
public partial class MainForm
{
    /// <summary>
    /// The Global's monitor manager (Ctrl+M): mute individual auto-announced variables. Rebuilt from
    /// the live definition each time it is created. Guarded on the aircraft, as the MD-11's is, so a
    /// queued call that runs after a switch never lists another aircraft's variables under this list.
    /// </summary>
    public void ShowGlobal6000MonitorManagerDialog()
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition global) return;
        hotkeyManager.ExitOutputHotkeyMode();
        if (global6000MonitorManagerForm == null || global6000MonitorManagerForm.IsDisposed)
            global6000MonitorManagerForm = new Forms.Global6000.Global6000MonitorManagerForm(global.GetVariables());
        global6000MonitorManagerForm.ShowForm();
    }

    /// <summary>
    /// The Global's EFB (Shift+T the captain's, Ctrl+Shift+T the first officer's), through the
    /// shared FbwEfbForm over the Coherent debugger. Each side is its own view, so each gets its own
    /// client and window; Coherent allows one inspector socket per view (DBG-9).
    /// </summary>
    public void ShowGlobal6000EfbDialog(bool firstOfficer)
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition) return;
        hotkeyManager.ExitInputHotkeyMode();

        int side = firstOfficer ? 1 : 0;
        var client = coherentGlobal6000Efb[side];
        if (client == null)
        {
            client = CoherentPmdgEfbClient.ForGlobal6000(firstOfficer);
            coherentGlobal6000Efb[side] = client;
            client.Start();
        }
        var form = global6000EfbForm[side];
        if (form == null || form.IsDisposed)
        {
            string title = firstOfficer ? "Global 6000 EFB, First Officer" : "Global 6000 EFB, Captain";
            form = new Forms.FBWA380.FbwEfbForm(client, announcer, title, "EFB", "EFB");
            global6000EfbForm[side] = form;
            // Scrape only while the window shows; the socket and the installed reader stay warm.
            var f = form;
            f.VisibleChanged += (_, _) => coherentGlobal6000Efb[side]?.SetActive(!f.IsDisposed && f.Visible);
        }
        client.SetActive(true);   // covers a re-Show of an already-visible window
        form.ShowForm();
    }

    /// <summary>Forms first, then their clients, on an aircraft switch and on exit.</summary>
    private void DisposeGlobal6000Efbs()
    {
        for (int i = 0; i < 2; i++)
        {
            if (global6000EfbForm[i] is { IsDisposed: false } form) form.Dispose();
            global6000EfbForm[i] = null;
            if (coherentGlobal6000Efb[i] is { } client)
            {
                client.Stop();
                client.Dispose();
            }
            coherentGlobal6000Efb[i] = null;
        }
    }

    private void IniBuildsGlobal6000MenuItem_Click(object? sender, EventArgs e)
    {
        SwitchAircraft(new IniBuildsGlobal6000Definition());
    }
}
