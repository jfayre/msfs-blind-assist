# iniBuilds Global 6000 — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/global-6000.md`, which Claude Code loads when it reads matching code. Background: [global-6000.md](../global-6000.md).

## G6K-1

- A Global switch write is the L:var + H: pair, `<v> (>L:X) (>H:X)` (`SwitchRpn`, invariant-formatted), sent one control per call through `ExecuteCalculatorCodeUnique` (MobiFlight drops a string identical to the one before it, VAR-4). `HandleUIVariableSet` takes another kind of write only where the definition names it: an InputEvent the aircraft lists, a stock K: event (`KEventWrites`: the FCP buttons, and the navigation, strobe and logo lights, which have no sheet L:var) or a bare H: event (`HEventWrites`: yoke and thrust-lever buttons, EDM, the autothrottle, CPL). Never the L:var alone: measured 2026-12-11, the packs, trim air, fuel crossfeed, hydraulic pump 3A, continuous ignition, wing landing lights and autobrake move in the cockpit on the L:var but their systems stay unchanged until the H: event comes with it. iniBuilds' L:var sheet states the same rule. The MCP calculator path refused strings longer than about four pairs, so a batch writer must split. → [global-6000.md](../global-6000.md#the-write-path-g6k-1)

## G6K-2

- The stock electrical simvars do not report the Global's electrical system: `EXTERNAL POWER *`, `APU GENERATOR *` and `ELECTRICAL MAIN BUS VOLTAGE` stay at 0 while the aircraft is powered (measured 2026-12-11; the 2026-12-07 "generator needs a reset" reading came from them). Read `L:INI_AC_POWER_AVAILABLE` for AC power, and the `INI_SSPC_n`, `INI_GLC_n_RELAY`, `INI_GTC_*`, `INI_TLC_*` and `INI_ADCPD_BOX_n_RELAY` variables for the buses, for any check that needs to know the aircraft is powered. → [global-6000.md](../global-6000.md#electrical-and-apu-the-open-question-from-2026-12-07-settled)

## G6K-3

- Never write `KNOB_APU` back to RUN from the app, not as a spring release and not as a "make sure" write. The aircraft springs START back to RUN by itself once the start begins; a RUN written straight after START cut the start short and left the APU stuck (`INI_APU_STATE` 1, RPM 0, measured 2026-12-11; OFF, then START, recovers it). `SpringPositions` and `MomentaryHold` leave the knob out for that reason, and the guide tells the pilot to set START and leave it. → [global-6000.md](../global-6000.md#electrical-and-apu-the-open-question-from-2026-12-07-settled)

## G6K-4

- Set the selected altitude by writing the stock autopilot's simvar, `AUTOPILOT ALTITUDE LOCK VAR` (`AltitudeSetRpn`); the aircraft's preselector follows it (measured in flight). The stock altitude set event moves the Global's preselector one step instead of to the value (2026-12-07), so a typed altitude would land on the wrong number. → [global-6000.md](../global-6000.md#autopilot)

## G6K-5

- The panel tree follows the aircraft manual's Normal Procedures: sections Overhead, Glareshield, Main Panel, Pedestal; the panels in a section in the order the flows first visit them (Cockpit Safety Check, Cockpit Preparation, then Before Start through Securing); the controls in a panel in flow order, then the ones the flows never name in physical order; a guard directly before the switch it covers; panels the flows never visit last; each control once. A pilot working down the list follows the flows. A new control goes where the flows first name it, never appended at the end. `Global6000PanelTests` pins the section, panel and guard order. → [global-6000.md](../global-6000.md#the-panel-order-g6k-5)

## G6K-6

- `Global6000SwitchBurst` gates only outside changes to panel switches: more than 5 within 1.5 s of each other are held and summed in one line after 1.5 s of quiet ("34 cockpit switches changed", an EFB panel-state preset). It never counts an app echo: a change delivered with `announcer.Suppressed` set (MainForm's UI echo window or a Ctrl+M mute) or inside the definition's own-write window (`NoteOwnWrite`, 1.5 s, which covers a spring or push-button release MainForm's one-shot echo does not) is silent and not recorded, so a muted or app-made change never inflates the total or tips a burst. It never gates the autopilot state or a configuration announcement: those speak each time, since a pilot must hear the autopilot disconnect even in the middle of a burst. → [global-6000.md](../global-6000.md#announcements-and-the-burst-gate-g6k-6)

## G6K-7

- The CAS reader (`CoherentGlobal6000CasClient`) uses only a non-EFB Global view, in `ViewNeedles` order with the fuel panel first, and never one whose title holds `INI_G6000_EFB` (`IsUsableView`): the Global's EFB windows hold those views' inspector sockets, and Coherent allows one per view (DBG-9), so a CAS reader there would lock an EFB window out. Any listed Global view hears the CAS list, because the aircraft's EventBus is synced across its views (measured 2026-12-12). The agent names its subscription (`inst`, made when it subscribes and kept on the window), and `poll()` returns it. When that id changes (the first subscription, a reloaded view, a reloaded flight) the client raises `Reconnected` before the subscription's first list, and MainForm calls `Global6000CasTracker.Reset`, so that list is the cockpit as found and is taken silently: without it, a view reload mid-flight would recite every message already showing, a dozen status lines at a time. A reinstall that finds the agent's state in place (a poll timing out, a socket dropping and reconnecting to the same view) keeps the id and never resets: the aircraft's list did not restart, only BA's connection blinked, so diffing on from the last list speaks what posted in the gap, where a reset would take it silently (found in review, 2026-12-12). Pinned by `Global6000CasPollTests`, `Global6000CasClientTests`, `Global6000CasTrackerTests` and `cas.test.js`. → [global-6000.md](../global-6000.md#cas-messages-g6k-7)
