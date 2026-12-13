// MSFS Blind Assist: iniBuilds Global 6000 CAS agent (G6K-7).
// Injected over the Coherent debugger into a non-EFB Global view (the fuel panel first) by
// CoherentGlobal6000CasClient. The aircraft's WT EventBus is synced across its views, so this view
// hears proline_cas_active_set, the displayed CAS list: [{uuid, priority}], republished about once a
// second (measured 2026-12-12). poll() returns the latest list and a counter that steps once per
// publish; the client diffs the lists. ES5 only (Coherent GT is Chromium 49).
(function () {
  var TOPIC = 'proline_cas_active_set';
  var state = window.__MSFSBA_G6000_CAS_STATE;

  function findBus() {
    var all = document.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      if (all[i].eventBus && typeof all[i].eventBus.getSubscriber === 'function') return all[i].eventBus;
    }
    return null;
  }

  if (!state) {
    var bus = findBus();
    if (bus) {
      // inst names this subscription: a reinstall into the same window keeps it, so the client
      // carries on from its last list; a fresh window gets a new one, and the client starts over (G6K-7).
      state = { inst: new Date().getTime() + '-' + Math.floor(Math.random() * 1e9), seq: 0, active: null };
      bus.getSubscriber().on(TOPIC).handle(function (list) {
        var copy = [];
        if (list && list.length) {
          for (var i = 0; i < list.length; i++) {
            if (list[i] && typeof list[i].uuid === 'string') {
              var p = list[i].priority;
              // A priority that is not a whole number would fail the client's parse of the whole list.
              copy.push({ uuid: list[i].uuid, priority: (typeof p === 'number' && p % 1 === 0) ? p : 3 });
            }
          }
        }
        state.active = copy;
        state.seq++;
      });
      window.__MSFSBA_G6000_CAS_STATE = state;
    }
  }

  // The weather radar mirror (G6K-8). The radar has no sim variable: its settings live only on the bus
  // (wx_radar_*), so BA's own L:vars MSFSBA_G6K_RADAR_<SETTING>_<SIDE> follow each topic, and a change BA
  // writes to one is published on the next poll. Seeding never publishes, so loading BA never moves the
  // radar. SetSimVarValue lands asynchronously, seconds late during an aircraft load: after each write
  // the row holds until the L:var reads back what was written, so the old value is never taken for BA's
  // change; a write unconfirmed after CONFIRM_MS is sent again, never published.
  var CONFIRM_MS = 5000;
  var POWER = ['STBY', 'ON', 'TEST'];
  var MODE = ['WX', 'WX_TURB', 'TURB', 'MAP'];
  var SETTINGS = [
    // [L:var setting, topic part, panel default code or null, kind]
    ['POWER', 'power_mode', 0, 'list', POWER],
    ['MODE', 'submode', 0, 'list', MODE],
    ['GAIN', 'gain', 0, 'number'],
    ['TILT', 'tilt', null, 'number'],
    ['AUTOTILT', 'tilt_auto', 1, 'bool']
  ];

  function encode(setting, value) {
    if (setting[3] === 'list') { var i = setting[4].indexOf(value); return i < 0 ? null : i; }
    if (setting[3] === 'bool') return typeof value === 'boolean' ? (value ? 1 : 0) : null;
    return (typeof value === 'number' && isFinite(value)) ? value : null;
  }

  function decode(setting, code) {
    if (typeof code !== 'number' || !isFinite(code)) return null;
    if (setting[3] === 'list') return (code % 1 === 0 && code >= 0 && code < setting[4].length) ? setting[4][code] : null;
    if (setting[3] === 'bool') return code !== 0;
    return code;
  }

  // A mirror row ({lvar, last, pending, pendingAt}): writeMirror records what the agent wrote;
  // confirmed reads it back and says whether the row may be compared (its write landed).
  function writeMirror(row, code) {
    row.last = code;
    row.pending = code;
    row.pendingAt = Date.now();
    SimVar.SetSimVarValue(row.lvar, 'number', code);
  }

  function confirmed(row, code) {
    if (row.pending === null) return true;
    if (code === row.pending) { row.pending = null; return true; }
    if (Date.now() - row.pendingAt >= CONFIRM_MS) writeMirror(row, row.pending);
    return false;
  }

  function installRadar(s, bus) {
    if (s.radar || !bus || typeof SimVar === 'undefined') return;
    var radar = { rows: [] };
    s.radar = radar;
    var sides = ['PILOT', 'COPILOT'];
    for (var si = 0; si < SETTINGS.length; si++) {
      for (var di = 0; di < sides.length; di++) {
        var setting = SETTINGS[si];
        var row = {
          setting: setting,
          lvar: 'L:MSFSBA_G6K_RADAR_' + setting[0] + '_' + sides[di],
          topic: 'wx_radar_' + setting[1] + '_' + sides[di].toLowerCase(),
          last: null,
          pending: null,
          pendingAt: 0
        };
        radar.rows.push(row);
        // The panel's own value before anything was published; the tilt has none, so it keeps the L:var.
        if (setting[2] !== null) writeMirror(row, setting[2]);
        else row.last = SimVar.GetSimVarValue(row.lvar, 'number');
        // The bus replays a cached topic on subscribe, which overrides the default above.
        bus.getSubscriber().on(row.topic).handle(heard(row));
      }
    }
  }

  function heard(row) {
    return function (value) {
      var code = encode(row.setting, value);
      if (code !== null) writeMirror(row, code);
    };
  }

  function pollRadar(s, bus) {
    if (!s.radar || !bus) return;
    for (var i = 0; i < s.radar.rows.length; i++) {
      var row = s.radar.rows[i];
      var code = SimVar.GetSimVarValue(row.lvar, 'number');
      if (!confirmed(row, code) || code === row.last) continue;
      var value = decode(row.setting, code);
      if (value === null) continue;
      row.last = code;
      bus.getPublisher().pub(row.topic, value, true, true);
    }
  }

  // The transponder mode mirror (G6K-8). The tuning panel's mode word is TRANSPONDER STATE:1 (3 ON, 4 ALT
  // or 5 GROUND is on) combined with the traffic setting, a WT user setting synced across views on
  // usersetting_sync_cross_trafficOperatingMode as {value, syncTime}; a view takes the newest syncTime
  // (ini-g6000-ctp.js, measured 2026-12-13). L:MSFSBA_G6K_XPDR_MODE holds the word: 0 STBY, 1 ON, 2 TA
  // ONLY, 3 TA/RA, 4 AUTO. BA writes the transponder state itself; this publishes the traffic setting.
  var TRAFFIC_SYNC = 'usersetting_sync_cross_trafficOperatingMode';
  var ALTITUDE_SYNC = 'usersetting_sync_cross_trafficAltitudeMode';
  var TRAFFIC_FOR_CODE = ['Standby', 'Standby', 'TAOnly', 'Operating', 'Auto'];

  function transponderOn() {
    var st = SimVar.GetSimVarValue('TRANSPONDER STATE:1', 'number');
    return st === 3 || st === 4 || st === 5;
  }

  function xpdrCode(x) {
    if (!transponderOn()) return 0;
    if (x.traffic === 'TAOnly') return 2;
    if (x.traffic === 'Operating') return 3;
    if (x.traffic === 'Auto') return 4;
    return 1;
  }

  function installXpdr(s, bus) {
    if (s.xpdr || !bus || typeof SimVar === 'undefined') return;
    var x = { lvar: 'L:MSFSBA_G6K_XPDR_MODE', traffic: 'Standby', last: 0, pending: null, pendingAt: 0, expectOn: null, expectAt: 0 };
    s.xpdr = x;
    // The bus replays the last sync; with none heard, the setting is at its default, Standby.
    bus.getSubscriber().on(TRAFFIC_SYNC).handle(function (v) {
      if (v && typeof v.value === 'string') x.traffic = v.value;
    });
    writeMirror(x, xpdrCode(x));
  }

  function pollXpdr(s, bus) {
    var x = s.xpdr;
    if (!x || !bus) return;
    var code = SimVar.GetSimVarValue(x.lvar, 'number');
    if (!confirmed(x, code)) return;
    if (code !== x.last) {
      if (typeof code !== 'number' || code % 1 !== 0 || code < 0 || code >= TRAFFIC_FOR_CODE.length) return;
      // BA's choice: publish the traffic part, then hold the cockpit side until BA's transponder
      // state write lands (or CONFIRM_MS passes).
      x.last = code;
      x.expectOn = code !== 0;
      x.expectAt = Date.now();
      var traffic = TRAFFIC_FOR_CODE[code];
      if (traffic === x.traffic) return;
      var pub = bus.getPublisher();
      // Leaving AUTO puts the traffic altitude band back to Unrestricted, as the tuning panel does.
      if (x.traffic === 'Auto') pub.pub(ALTITUDE_SYNC, { value: 'Unrestricted', syncTime: Date.now() }, true, true);
      x.traffic = traffic;
      pub.pub(TRAFFIC_SYNC, { value: traffic, syncTime: Date.now() }, true, true);
      return;
    }
    if (x.expectOn !== null) {
      if (transponderOn() !== x.expectOn && Date.now() - x.expectAt < CONFIRM_MS) return;
      x.expectOn = null;
    }
    // A cockpit change: mirror it.
    var now = xpdrCode(x);
    if (now !== x.last) writeMirror(x, now);
  }

  // The FMS's own events (Global6000FmsEvents speaks them): EXEC pending and the message list of
  // each FMS, and each keypad's scratchpad reply. Shapes measured live 2026-12-13: EXEC pending is a
  // bool; the message set is {new:[{descriptor:{text}}], old:[...]} and only "new" (unseen) counts.
  function installFms(s, bus) {
    if (s.fms || !bus) return;
    var f = { exec: [false, false], msgs: [[], []], sp: { pilot: '', copilot: '' } };
    s.fms = f;
    var sub = bus.getSubscriber();
    [1, 2].forEach(function (n) {
      sub.on('fms_modified_pending_exec_' + n).handle(function (v) { f.exec[n - 1] = v === true; });
      sub.on('fms_message_active_set_' + n).handle(function (v) {
        var out = [];
        var list = v && v['new'];
        if (list && list.length) {
          for (var i = 0; i < list.length; i++) {
            var t = list[i] && list[i].descriptor && list[i].descriptor.text;
            if (typeof t === 'string' && t) out.push(t);
          }
        }
        f.msgs[n - 1] = out;
      });
    });
    ['pilot', 'copilot'].forEach(function (side) {
      sub.on('mkp_scratchpad_display_' + side).handle(function (v) {
        f.sp[side] = (v && typeof v.message === 'string') ? v.message : '';
      });
    });
  }

  function fmsState(s) {
    var f = s.fms;
    if (!f) return { execPending: false, scratchpad: { pilot: '', copilot: '' }, messages: [] };
    var seen = {}, msgs = [];
    for (var n = 0; n < 2; n++) {
      for (var i = 0; i < f.msgs[n].length; i++) {
        var t = f.msgs[n][i];
        if (!seen.hasOwnProperty(t)) { seen[t] = 1; msgs.push(t); }
      }
    }
    return { execPending: f.exec[0] || f.exec[1], scratchpad: { pilot: f.sp.pilot, copilot: f.sp.copilot }, messages: msgs };
  }

  var radarBus = findBus();
  if (state) {
    try { installFms(state, radarBus); } catch (e) { /* the CAS list keeps working without the FMS events */ }
    try { installRadar(state, radarBus); } catch (e) { /* the CAS list keeps working without the radar */ }
    try { installXpdr(state, radarBus); } catch (e) { /* as above */ }
  }

  window.__MSFSBA_G6000_CAS = {
    poll: function () {
      var s = window.__MSFSBA_G6000_CAS_STATE;
      if (!s) return { ok: false, error: 'no bus' };
      try { pollRadar(s, radarBus); } catch (e) { /* as above */ }
      try { pollXpdr(s, radarBus); } catch (e) { /* as above */ }
      return { ok: true, inst: s.inst, seq: s.seq, active: s.active, fms: fmsState(s) };
    }
  };

  return state ? 'MSFSBA_G6000_CAS_INSTALLED' : 'MSFSBA_G6000_CAS_NO_BUS';
})();
