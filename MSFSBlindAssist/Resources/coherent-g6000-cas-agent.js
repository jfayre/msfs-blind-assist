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
  // radar. A difference within HOLD_MS of a bus delivery is the L:var write still landing, not BA's change.
  var HOLD_MS = 1000;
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
          heardAt: -Infinity
        };
        radar.rows.push(row);
        // The panel's own value before anything was published; the tilt has none, so it keeps the L:var.
        if (setting[2] !== null) {
          row.last = setting[2];
          SimVar.SetSimVarValue(row.lvar, 'number', setting[2]);
        } else {
          row.last = SimVar.GetSimVarValue(row.lvar, 'number');
        }
        row.heardAt = Date.now();
        // The bus replays a cached topic on subscribe, which overrides the default above.
        bus.getSubscriber().on(row.topic).handle(heard(row));
      }
    }
  }

  function heard(row) {
    return function (value) {
      var code = encode(row.setting, value);
      if (code === null) return;
      row.last = code;
      row.heardAt = Date.now();
      SimVar.SetSimVarValue(row.lvar, 'number', code);
    };
  }

  function pollRadar(s, bus) {
    if (!s.radar || !bus) return;
    for (var i = 0; i < s.radar.rows.length; i++) {
      var row = s.radar.rows[i];
      var code = SimVar.GetSimVarValue(row.lvar, 'number');
      if (code === row.last || Date.now() - row.heardAt < HOLD_MS) continue;
      var value = decode(row.setting, code);
      if (value === null) continue;
      row.last = code;
      bus.getPublisher().pub(row.topic, value, true, true);
    }
  }

  var radarBus = findBus();
  if (state) {
    try { installRadar(state, radarBus); } catch (e) { /* the CAS list keeps working without the radar */ }
  }

  window.__MSFSBA_G6000_CAS = {
    poll: function () {
      var s = window.__MSFSBA_G6000_CAS_STATE;
      if (!s) return { ok: false, error: 'no bus' };
      try { pollRadar(s, radarBus); } catch (e) { /* as above */ }
      return { ok: true, inst: s.inst, seq: s.seq, active: s.active };
    }
  };

  return state ? 'MSFSBA_G6000_CAS_INSTALLED' : 'MSFSBA_G6000_CAS_NO_BUS';
})();
