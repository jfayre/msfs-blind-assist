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

  window.__MSFSBA_G6000_CAS = {
    poll: function () {
      var s = window.__MSFSBA_G6000_CAS_STATE;
      if (!s) return { ok: false, error: 'no bus' };
      return { ok: true, inst: s.inst, seq: s.seq, active: s.active };
    }
  };

  return state ? 'MSFSBA_G6000_CAS_INSTALLED' : 'MSFSBA_G6000_CAS_NO_BUS';
})();
