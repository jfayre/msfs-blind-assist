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

    // The Global's CAS messages (G6K-7): the client reads the displayed list from a non-EFB view,
    // the tracker (UI thread only) decides what is spoken, and Output Alt+E shows the list.
    private CoherentGlobal6000CasClient? global6000CasClient;
    private readonly Global6000CasTracker global6000CasTracker = new();
    private Forms.Global6000.Global6000CasForm? global6000CasForm;
    private System.Windows.Forms.Timer? global6000CasSummaryTimer;

    /// <summary>Starts the CAS reader (idempotent): on load and on a switch to the Global.</summary>
    private void StartGlobal6000Cas(IniBuildsGlobal6000Definition global)
    {
        // G6K-8: the radar and traffic-mode writes are refused while the agent does not answer; read
        // the field, so the definition follows whichever client runs.
        global.MirrorReachable = () => global6000CasClient?.IsAlive == true;
        if (global6000CasClient != null) return;
        global6000CasTracker.Reset();
        var client = new CoherentGlobal6000CasClient();
        client.Reconnected += () => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client)) global6000CasTracker.Reset();
        });
        client.ListReceived += list => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client)) OnGlobal6000CasList(list);
        });
        // G6K-8: the agent's mirror seeds are taken silently.
        client.Installing += () => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client) && currentAircraft is IniBuildsGlobal6000Definition g) g.BeginMirrorSettle();
        });
        global6000CasClient = client;

        global6000CasSummaryTimer = new System.Windows.Forms.Timer { Interval = 250 };
        global6000CasSummaryTimer.Tick += (_, _) =>
        {
            if (global6000CasTracker.TakeSummary(DateTime.UtcNow) is { } summary) announcer.Announce(summary);
        };
        global6000CasSummaryTimer.Start();
        client.Start();
    }

    /// <summary>Speaks each new message: the first warning interrupts, the rest queue behind it
    /// (Global6000Cas.Speech). A level muted in Ctrl+M stays silent.</summary>
    private void OnGlobal6000CasList(IReadOnlyList<(string Uuid, int Priority)> list)
    {
        var muted = Settings.SettingsManager.Current.Global6000DisabledMonitorVariablesSet;
        var spoken = global6000CasTracker.Update(list, DateTime.UtcNow, level => muted.Contains(Global6000Cas.MuteKeyFor(level)));
        foreach (var (text, immediate) in Global6000Cas.Speech(spoken))
        {
            if (immediate) announcer.AnnounceImmediate(text);
            else announcer.Announce(text);
        }
    }

    /// <summary>Output Alt+E: the CAS messages window.</summary>
    public void ShowGlobal6000CasWindow()
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition) return;
        hotkeyManager.ExitOutputHotkeyMode();
        if (global6000CasClient == null)
        {
            announcer.AnnounceImmediate("CAS messages not available.");
            return;
        }
        if (global6000CasForm == null || global6000CasForm.IsDisposed)
            global6000CasForm = new Forms.Global6000.Global6000CasForm(
                () => Global6000CasTracker.WindowText(global6000CasTracker.Current, global6000CasTracker.HasList));
        global6000CasForm.ShowForm();
    }

    /// <summary>The window, the timer and the client, on a switch away from the Global and on exit.</summary>
    private void DisposeGlobal6000Cas()
    {
        if (global6000CasForm is { IsDisposed: false } form) form.Dispose();
        global6000CasForm = null;
        global6000CasSummaryTimer?.Stop();
        global6000CasSummaryTimer?.Dispose();
        global6000CasSummaryTimer = null;
        global6000CasClient?.Dispose();
        global6000CasClient = null;
        global6000CasTracker.Reset();
    }

    private void IniBuildsGlobal6000MenuItem_Click(object? sender, EventArgs e)
    {
        SwitchAircraft(new IniBuildsGlobal6000Definition());
    }
}
