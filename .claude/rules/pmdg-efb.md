---
paths:
  - "MSFSBlindAssist/SimConnect/CoherentPmdgEfbClient.cs"
  - "MSFSBlindAssist/Resources/coherent-pmdg-efb-agent.js"
  - "tests/MSFSBlindAssist.Tests/**/*PmdgEfb*.cs"
  - "MSFSBlindAssist/Patching/EFBModPackageManager.cs"
  - "MSFSBlindAssist/Patching/LegacyEfbBridgeCleanup.cs"
---
# PMDG EFB over the Coherent debugger rules

Loaded when Claude reads matching code. Background: docs/pmdg-efb.md. Full text of each rule: docs/invariants/pmdg-efb.md.

- [PEFB-1] The PMDG EFB is driven purely over the Coherent GT remote debugger: no injection, no HTTP bridge, no HTML patching, no sim restart; never reintroduce a Community-folder mod for it. Full: docs/invariants/pmdg-efb.md#pefb-1
- [PEFB-2] `collect()` must drop truly-anonymous buttons (no text/icon/title/aria/id/row-pair), or post-SimBrief-load leaflet overlay buttons flood the readout as "(button)". Full: docs/invariants/pmdg-efb.md#pefb-2
- [PEFB-3] Drop single-character glyph text BEFORE the same-row merge, or the Take-Off page's per-character runway-designator spans combine into garbage. Full: docs/invariants/pmdg-efb.md#pefb-3
- [PEFB-4] A field label must contain letters; a value-display label (e.g. a weather temperature "28") must never be mistaken for a field label. Full: docs/invariants/pmdg-efb.md#pefb-4
- [PEFB-5] Exclude `.opt-output`/`.groundops_ui_outputlabel` value cells from the generic measurement-value path: a value owned by a dedicated output pass must never also emit as an orphan duplicate line. Full: docs/invariants/pmdg-efb.md#pefb-5
- [PEFB-6] Capture an alert/confirmation card as ONE assertive item and skip its heading/message subtree in the main collect loop; the app must `AnnounceImmediate` a dynamically-injected alert, since WebView2 aria-live isn't reliable for it. Full: docs/invariants/pmdg-efb.md#pefb-6
- [PEFB-7] Unit toggles must read the LIVE `el.checked` state, never the lagging `Settings` object or a `::after` CSS caption: the toggles are textless and `Settings` only commits on Save Preferences. Full: docs/invariants/pmdg-efb.md#pefb-7
- [PEFB-8] `window.Settings` is ALWAYS false on the live PMDG view; code reading it must fall back to the bare global, never a `window.Settings`-only check, which silently no-ops live. Full: docs/invariants/pmdg-efb.md#pefb-8
- [A380C-13] Never detect the PMDG EFB settings page's unit toggles (`coherent-pmdg-efb-agent.js`) with a universal "checked=metric" rule; direction differs per toggle id, so use the per-id `UNIT_PAIRS` map. Full: docs/invariants/pmdg-efb.md#a380c-13

Mirrored from md11.md (they govern the MD-11 view, key and `announceChange` plumbing in CoherentPmdgEfbClient.cs; change them there and here together):
- [MD11-13] Stepper options come from the FIRST React fiber with `options`, never hand-listed and never past an empty array; a press is the pointer sequence plus `el.click()` and NOTHING ELSE; refuse targets under `pointer-events-none` (`A.isInert`); stamp a stable `key` in the reader, never a shared-shell text heuristic. (more: see full) Full: docs/invariants/md11.md#md11-13
- [MD11-26] The EFB shell speaks a pressed control's changed label ONLY where the reader flags it `announceChange: true` (the two stepper arrows, the tile button, the state tile's ACTION button), never unconditionally and never by suffix or by who was pressed; the per-item `live` hint cannot do this job. Full: docs/invariants/md11.md#md11-26

Mirrored from global-6000.md (they govern the Global FMS factory and the EMS channel in CoherentPmdgEfbClient.cs; change them there and here together):
- [G6K-9] BA's display package (`Global6000DuBridgePackage`) stays a loader: the FMS reader travels over the bus, so a reader fix needs no sim restart. The relay (`CoherentPmdgEfbClient.ForGlobal6000Fms`) never takes the CAS reader's view, an EFB view or one without a bus (DBG-9), and every press stays in display 4's FMS pane. Full: docs/invariants/global-6000.md#g6k-9
- [G6K-11] The EMS window (`ShowGlobal6000EmsDialog`, `Global6000EmsForm`) reads EMS 1 through the EMS relay the FMS relay's script builds in the same view, over the FMS client's socket; never a client or view of its own (DBG-9). BA's loader answers an EMS only on the msfsba_ems_ topics, a display only on msfsba_du_. Full: docs/invariants/global-6000.md#g6k-11
