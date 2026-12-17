---
paths:
  - "MSFSBlindAssist/Aircraft/IniBuildsGlobal6000*.cs"
  - "MSFSBlindAssist/Aircraft/Global6000*.cs"
  - "MSFSBlindAssist/Forms/Global6000/**"
  - "MSFSBlindAssist/MainForm.Global6000.cs"
  - "tests/MSFSBlindAssist.Tests/Global6000/**"
  - "MSFSBlindAssist/Resources/coherent-g6000-efb-agent.js"
  - "MSFSBlindAssist/Resources/coherent-g6000-cas-agent.js"
  - "MSFSBlindAssist/Resources/coherent-g6000-fms-*.js"
  - "MSFSBlindAssist/Resources/coherent-g6000-ems-*.js"
  - "MSFSBlindAssist/SimConnect/CoherentGlobal6000CasClient.cs"
  - "MSFSBlindAssist/Patching/Global6000*.cs"
  - "MSFSBlindAssist/Resources/G6000DuBridge/**"
  - "tools/g6000-efb-test/**"
---
# iniBuilds Global 6000 rules

Loaded when Claude reads matching code. Background: docs/global-6000.md (measurements, write path, control inventory). Full text of each rule: docs/invariants/global-6000.md.

- [G6K-1] A Global switch write is the L:var + H: pair (`SwitchRpn`), one control per unique calculator call, unless `HandleUIVariableSet` finds another kind first (an InputEvent, `KEventWrites`, `HEventWrites`); never the L:var alone: the packs, crossfeed and autobrake move in the cockpit but drive nothing without the H: event. Full: docs/invariants/global-6000.md#g6k-1
- [G6K-2] Never read the Global's power from the stock electrical simvars: they do not report it. Read INI_AC_POWER_AVAILABLE and the INI_* bus variables. Full: docs/invariants/global-6000.md#g6k-2
- [G6K-3] Never write the APU knob back to RUN from the app (`SpringPositions` and `MomentaryHold` leave KNOB_APU out): the aircraft springs START back to RUN itself, and a RUN written during the start cuts it short. Full: docs/invariants/global-6000.md#g6k-3
- [G6K-4] Set the selected altitude with `AltitudeSetRpn` (the AUTOPILOT ALTITUDE LOCK VAR simvar), never the stock altitude set event: on the Global that steps the preselector one notch instead of setting the value. Full: docs/invariants/global-6000.md#g6k-4
- [G6K-5] `GetPanelStructure` and each panel's controls follow the manual's Normal Procedures order, a guard directly before its switch; a new control goes where the flows first name it, never at the end (`Global6000PanelTests`). Full: docs/invariants/global-6000.md#g6k-5
- [G6K-6] `Global6000SwitchBurst` counts only outside panel-switch changes: never an app echo (`NoteOwnWrite`, or the announcer's Suppressed window) and never the autopilot state or a configuration announcement, which always speak. Full: docs/invariants/global-6000.md#g6k-6
- [G6K-7] `CoherentGlobal6000CasClient` never uses an EFB view (`IsUsableView`, DBG-9); `Global6000CasTracker` takes the first list of a new agent subscription silently (`Reset` on `Reconnected`, raised when the agent's `inst` changes, never on a reinstall alone), so a reload never re-reads what shows and a blip never drops what posted in it. Full: docs/invariants/global-6000.md#g6k-7
- [G6K-8] The `MSFSBA_G6K_RADAR_*` and `MSFSBA_G6K_XPDR_MODE` L:vars are BA's own mirror of bus settings, bridged only by the CAS agent's poll: write them alone (`Global6000Radar.WriteRpn`, never `SwitchRpn`); the agent seeds them without publishing and holds each write until it reads back, so loading BA never moves the radar or traffic mode. Full: docs/invariants/global-6000.md#g6k-8
- [G6K-9] BA's display package (`Global6000DuBridgePackage`) stays a loader: the FMS reader travels over the bus, so a reader fix needs no sim restart. The relay (`CoherentPmdgEfbClient.ForGlobal6000Fms`) never takes the CAS reader's view, an EFB view or one without a bus (DBG-9), and every press stays in display 4's FMS pane. Full: docs/invariants/global-6000.md#g6k-9
- [G6K-10] Never ship the Global's display page as the only copy: `Global6000DuTemplate.BuildPage` builds it from the installed aircraft's own ini-g6000-du.html plus the loader line, and `GetState` calls a package whose page differs Outdated; the copy in Resources is only the fallback when the aircraft cannot be read. Full: docs/invariants/global-6000.md#g6k-10
- [G6K-11] The EMS window (`ShowGlobal6000EmsDialog`, `Global6000EmsForm`) reads EMS 1 through the EMS relay the FMS relay's script builds in the same view, over the FMS client's socket; never a client or view of its own (DBG-9). BA's loader answers an EMS only on the msfsba_ems_ topics, a display only on msfsba_du_. Full: docs/invariants/global-6000.md#g6k-11
- [G6K-12] BA never writes the EMS's logic variables (INI_EMS_TEST_CMD, a breaker's or a bus isolation's): the EMS window only presses EMS keys (`Global6000EmsView`), and the test announcements only read (`Global6000EmsTests`). The EMS writes its own variables from its keys, as in the cockpit. Full: docs/invariants/global-6000.md#g6k-12
