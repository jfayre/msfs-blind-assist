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

    // The Global FMS window (Shift+M): an A380 MFD-style window over the FMS relay, which reaches the
    // pedestal display through BA's display package (docs/global-6000.md, "The FMS window").
    private CoherentPmdgEfbClient? coherentGlobal6000Fms;
    private Forms.Global6000.Global6000FmsForm? global6000FmsForm;
    private string? global6000FmsReaderSource;
    // The EMS reader the same relay sends EMS 1; null until it is read, and left null when it cannot be,
    // so the FMS still works and the next EMS open tries again (the relay is sent "" meanwhile).
    private string? global6000EmsReaderSource;
    // The EMS window over the EMS relay, which shares the FMS relay client's socket (DBG-9).
    private CoherentRelayChannel? global6000EmsChannel;
    private Forms.Global6000.Global6000EmsForm? global6000EmsForm;
    // Set once BA installed the display package in this run: the simulator loads it only on its next
    // start, so until the display answers the window says to restart.
    private bool global6000FmsPackageInstalled;

    internal const string Global6000FmsOffer =
        "BA needs to add a small display reader to the simulator for the Global's FMS and EMS. Install it now? "
        + "The simulator must be restarted once afterwards.";

    internal const string Global6000FmsRefreshOffer =
        "The Global or BA has been updated, so BA's display reader needs refreshing to match. Refresh it now? "
        + "The simulator must be restarted once afterwards.";

    /// <summary>
    /// Shift+M on the Global: the FMS window. Offers BA's display package first when it is missing or
    /// older than this BA's; the window opens either way once the pilot says yes, and says what it
    /// waits for until the display answers.
    /// </summary>
    public void ShowGlobal6000FmsDialog()
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition) return;
        hotkeyManager.ExitInputHotkeyMode();

        var client = EnsureGlobal6000Relay("Global FMS", "press Shift+M again");
        if (client == null) return;
        var form = global6000FmsForm;
        if (form == null || form.IsDisposed)
        {
            form = new Forms.Global6000.Global6000FmsForm(client, announcer);
            global6000FmsForm = form;
            var f = form;
            f.VisibleChanged += (_, _) => coherentGlobal6000Fms?.SetActive(!f.IsDisposed && f.Visible);
        }
        client.SetActive(true);
        form.ShowForm();
    }

    /// <summary>
    /// The Global windows list's EMS window: the captain's EMS (unit 1), read through the EMS relay the FMS
    /// relay's script builds in the same view (docs/global-6000.md, "The EMS window").
    /// </summary>
    public void ShowGlobal6000EmsDialog()
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition) return;
        hotkeyManager.ExitInputHotkeyMode();

        var client = EnsureGlobal6000Relay("Global EMS", "open the EMS window again");
        if (client == null) return;
        if (string.IsNullOrEmpty(global6000EmsReaderSource))
        {
            // Without its reader the EMS relay can only say "Reading the EMS" for ever: say so instead.
            announcer.AnnounceImmediate("Global EMS not available.");
            return;
        }
        var channel = global6000EmsChannel;
        if (channel == null)
        {
            channel = client.CreateChannel("__MSFSBA_G6000_EMS");
            global6000EmsChannel = channel;
            channel.Start();
        }
        var form = global6000EmsForm;
        if (form == null || form.IsDisposed)
        {
            form = new Forms.Global6000.Global6000EmsForm(channel, announcer);
            global6000EmsForm = form;
            var f = form;
            f.VisibleChanged += (_, _) => global6000EmsChannel?.SetActive(!f.IsDisposed && f.Visible);
        }
        channel.SetActive(true);
        form.ShowForm();
    }

    /// <summary>
    /// The relay both Global display windows read through: offers BA's display package when it is missing or
    /// older than this BA's, reads the readers, and starts the client (its socket stays warm while its own
    /// window is hidden). Null when the window cannot open.
    /// </summary>
    private CoherentPmdgEfbClient? EnsureGlobal6000Relay(string caption, string reopen)
    {
        string? community = Patching.Global6000DuBridgePackage.FindCommunityFolder();
        if (community == null)
        {
            announcer.AnnounceImmediate("Could not find the simulator's Community folder.");
            return null;
        }
        Patching.Global6000DuBridgePackage.CleanUpLeftovers(community);
        // The display and EMS pages are built from the installed aircraft each time, so an aircraft update
        // that changed one shows as an outdated package (null: the aircraft's files were not found).
        string? page = Patching.Global6000DuTemplate.BuildPage(community);
        string? emsPage = Patching.Global6000DuTemplate.BuildEmsPage(community);
        var state = Patching.Global6000DuBridgePackage.GetState(community, page, emsPage);
        if (state != Patching.Global6000DuBridgePackage.PackageState.Current && !global6000FmsPackageInstalled)
        {
            string offer = state == Patching.Global6000DuBridgePackage.PackageState.Missing ? Global6000FmsOffer : Global6000FmsRefreshOffer;
            var answer = MessageBox.Show(this, offer, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return null;
            if (!Patching.Global6000DuBridgePackage.Install(community, Patching.Global6000DuBridgePackage.SourceDirectory, page, emsPage))
            {
                MessageBox.Show(this, "Could not install the display reader. The debug log says why.", caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
            global6000FmsPackageInstalled = true;
            // The client reads the package state at each install of its relay: start it afresh.
            DisposeGlobal6000Fms();
            MessageBox.Show(this, $"Installed. Restart the simulator, then {reopen}.", caption,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        if (global6000FmsReaderSource == null)
        {
            try { global6000FmsReaderSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-g6000-fms-reader.js")); }
            catch (Exception ex)
            {
                Utils.Logging.Log.Warn("Global6000", $"Could not read the FMS reader: {ex.Message}");
                announcer.AnnounceImmediate($"{caption} not available.");
                return null;
            }
        }

        // A reader read now after an earlier try failed: the running relay was installed without it.
        bool emsReaderLate = false;
        if (global6000EmsReaderSource == null)
        {
            try
            {
                global6000EmsReaderSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-g6000-ems-reader.js"));
                emsReaderLate = coherentGlobal6000Fms != null;
            }
            catch (Exception ex)
            {
                Utils.Logging.Log.Warn("Global6000", $"Could not read the EMS reader: {ex.Message}");
            }
        }

        var client = coherentGlobal6000Fms;
        if (client == null)
        {
            string reader = global6000FmsReaderSource;
            client = CoherentPmdgEfbClient.ForGlobal6000Fms(
                () => global6000CasClient?.CurrentPageId,
                () => reader,
                // Read at each install of the relay, so a reader read on a later try goes with the next one.
                () => global6000EmsReaderSource ?? "",
                () => global6000FmsPackageInstalled
                    ? Patching.Global6000DuBridgePackage.PackageState.Outdated
                    : Patching.Global6000DuBridgePackage.GetState(community, page, emsPage));
            coherentGlobal6000Fms = client;
            // Polls only while the FMS window shows; the socket and the relays stay installed meanwhile.
            client.SetActive(false);
            client.Start();
        }
        else if (emsReaderLate)
        {
            client.RequestReinstall();
        }
        return client;
    }

    /// <summary>Both Global display windows, then the EMS channel, then the relay client they share.</summary>
    private void DisposeGlobal6000Fms()
    {
        if (global6000EmsForm is { IsDisposed: false } emsForm) emsForm.Dispose();
        global6000EmsForm = null;
        global6000EmsChannel?.Dispose();
        global6000EmsChannel = null;
        if (global6000FmsForm is { IsDisposed: false } form) form.Dispose();
        global6000FmsForm = null;
        if (coherentGlobal6000Fms is { } client)
        {
            client.Stop();
            client.Dispose();
        }
        coherentGlobal6000Fms = null;
    }

    // The Global windows list (Ctrl+Shift+F in input mode): the FMS and EMS windows.
    private Forms.Global6000.Global6000WindowsForm? global6000WindowsForm;

    /// <summary>Opens the Global windows list, or brings an open one forward.</summary>
    private void ShowGlobal6000Windows()
    {
        hotkeyManager.ExitInputHotkeyMode();
        var list = global6000WindowsForm;
        if (list == null || list.IsDisposed)
        {
            list = new Forms.Global6000.Global6000WindowsForm(
                Forms.Global6000.Global6000Windows.Build(ShowGlobal6000FmsDialog, ShowGlobal6000EmsDialog), announcer);
            global6000WindowsForm = list;
        }
        list.ShowForm();
    }

    /// <summary>Forms first, then their clients, on an aircraft switch and on exit.</summary>
    private void DisposeGlobal6000Efbs()
    {
        if (global6000WindowsForm is { IsDisposed: false } windows) windows.Dispose();
        global6000WindowsForm = null;
        DisposeGlobal6000Fms();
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
    // EXEC pending, FMS messages and the scratchpad's reply, from the CAS agent's poll.
    private readonly Global6000FmsEvents global6000FmsEvents = new();

    /// <summary>Starts the CAS reader (idempotent): on load and on a switch to the Global.</summary>
    private void StartGlobal6000Cas(IniBuildsGlobal6000Definition global)
    {
        // G6K-8: the radar and traffic-mode writes are refused while the agent does not answer; read
        // the field, so the definition follows whichever client runs.
        global.MirrorReachable = () => global6000CasClient?.IsAlive == true;
        if (global6000CasClient != null) return;
        global6000CasTracker.Reset();
        global6000FmsEvents.Reset();
        var client = new CoherentGlobal6000CasClient();
        client.Reconnected += () => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client)) global6000CasTracker.Reset();
        });
        client.ListReceived += list => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client)) OnGlobal6000CasList(list);
        });
        // The FMS's own events, queued (never interrupting a CAS warning); a new subscription is a baseline.
        client.Reconnected += () => SafeBeginInvoke(() =>
        {
            if (ReferenceEquals(global6000CasClient, client)) global6000FmsEvents.Reset();
        });
        client.FmsStateReceived += state => SafeBeginInvoke(() =>
        {
            if (!ReferenceEquals(global6000CasClient, client)) return;
            bool windowShown = global6000FmsForm is { IsDisposed: false, Visible: true };
            foreach (var line in global6000FmsEvents.Take(state, windowShown)) announcer.Announce(line);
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
