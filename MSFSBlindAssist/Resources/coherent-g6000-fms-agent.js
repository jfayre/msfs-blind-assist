// BA's FMS relay for the iniBuilds Global 6000 (window.__MSFSBA_G6000_FMS), injected over the
// Coherent debugger by CoherentPmdgEfbClient.ForGlobal6000Fms into a Global view the CAS reader does
// not hold (DBG-9). The FMS lives on the pedestal display (display 4), which the debugger does not
// reliably list; BA's display loader (Community package zzz-msfsba-g6000-du-bridge) answers in every
// display over the aircraft's synced EventBus:
//   msfsba_du_hello {uid, idx, ver, reader, at}   every 2 s from each display
//   msfsba_du_req   {to, reqId, op:'install'|'call', arg}
//   msfsba_du_resp  {uid, reqId, ok, result}
// The relay sends the display BA's FMS reader (coherent-g6000-fms-reader.js, set by the client as
// window.__MSFSBA_G6000_FMS_READER_SRC before this script) and speaks the EFB readers' contract to the
// client. Its scrape is ONE POLL BEHIND by design: it returns display 4's latest answer and asks for
// the next. Docs: docs/global-6000.md, "The FMS window".
//
// The same factory builds a second relay, window.__MSFSBA_G6000_EMS, for EMS unit 1 (the captain's
// EMS): its loader answers on msfsba_ems_hello / _req / _resp, and it gets BA's EMS reader
// (coherent-g6000-ems-reader.js, window.__MSFSBA_G6000_EMS_READER_SRC). Both share this view's socket
// (DBG-9); docs/global-6000.md, "The EMS window".
//
// ES5 ONLY. Coherent GT is Chromium 49: var (no const/let), no arrow functions, no template
// literals, no String.includes / Array.from / Object.assign. Use indexOf and plain loops.
(function () {
  var MARKER = 'MSFSBA_G6000_FMS_INSTALLED';
  var FMS = {
    global: '__MSFSBA_G6000_FMS', topic: 'msfsba_du_', display: 4, src: '__MSFSBA_G6000_FMS_READER_SRC', reqPrefix: 'f',
    reading: 'Reading the pedestal display.', silent: 'The pedestal display is not answering.', refusals: {}
  };
  var EMS = {
    global: '__MSFSBA_G6000_EMS', topic: 'msfsba_ems_', display: 1, src: '__MSFSBA_G6000_EMS_READER_SRC', reqPrefix: 'e',
    reading: 'Reading the EMS.', silent: 'The EMS is not answering.',
    refusals: { 'off': 'EMS off.', 'unavailable': 'That key is not on this EMS.' }
  };

  function make(cfg) {
  var old = window[cfg.global];
  if (old && old._subs) {
    for (var o = 0; o < old._subs.length; o++) { try { old._subs[o].destroy(); } catch (e) { } }
  }

  var A = {};
  A.DISPLAY = cfg.display;        // the pedestal display (FMS) or the EMS unit
  A.SILENT_MS = 6000;             // a display unheard this long is not answering
  A.RESEND_MS = 2500;             // a read or install lost on the bus is asked again
  A.NOTICE_MS = 3000;             // how long a refused press's alert stays on the list
  A.source = String(window[cfg.src] || '');
  A.version = (function () { var m = /version\s*:\s*(\d+)/.exec(A.source); return m ? parseInt(m[1], 10) : 0; })();
  A.pkg = String(window.__MSFSBA_G6000_FMS_PACKAGE || 'Current');
  A.startedAt = Date.now();
  A.displays = {};
  A.pending = {};
  A.seq = 0;
  A._subs = [];
  A.reset = function (uid) {
    A.uid = uid;
    A.pending = {};
    A.reply = null;
    A.scrapeReq = null;
    A.installReq = null;
    A.installedFor = null;
    A.forceInstall = false;
    A.lastFull = null;
  };
  A.reset(null);
  A.everHeard = false;
  A.notice = null;

  A.findBus = function () {
    var all = document.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var b = all[i].eventBus || all[i].bus;
      if (b && typeof b.getPublisher === 'function' && typeof b.getSubscriber === 'function') return b;
    }
    return null;
  };
  A.bus = A.findBus();

  A.send = function (op, arg, kind) {
    var id = cfg.reqPrefix + (++A.seq) + '-' + Date.now();
    A.pending[id] = { kind: kind, at: Date.now() };
    A.bus.getPublisher().pub(cfg.topic + 'req', { to: A.uid, reqId: id, op: op, arg: arg }, true, false);
    return id;
  };

  A.onHello = function (h) {
    if (!h || !h.uid) return;
    // order: arrival, which breaks a tie of two hellos in one millisecond (a reloaded display's first).
    A.displays[h.uid] = { uid: h.uid, idx: h.idx, reader: h.reader, heard: Date.now(), order: ++A.seq };
  };
  A.onResp = function (r) {
    if (!r || !A.pending[r.reqId]) return;
    var p = A.pending[r.reqId];
    delete A.pending[r.reqId];
    if (p.kind === 'scrape') { A.scrapeReq = null; A.reply = r; return; }
    if (p.kind === 'install') {
      A.installReq = null;
      if (r.ok) { A.installedFor = r.uid; A.forceInstall = false; }
      return;
    }
    // A press: the client sent it and forgot it, so a refusal is said on the next read.
    var res = r.ok ? String(r.result) : 'failed';
    if (res === 'ok' || res === 'sent') return;
    A.notice = { text: A.REFUSALS[res] || A.REFUSALS.failed, at: Date.now(), shown: false };
  };
  A.REFUSALS = {
    'stale': 'The display changed before the press. Nothing was pressed.',
    'unavailable': 'That is unavailable.',
    'cannot delete': 'That cannot be deleted.',
    'no such option': 'That is not one of the choices.',
    'not a control': 'That cannot be changed.',
    'not a field': 'That cannot be changed.',
    'empty': 'Type a value first.',
    'failed': 'The press did not reach the display.'
  };
  for (var rk in cfg.refusals) if (cfg.refusals.hasOwnProperty(rk)) A.REFUSALS[rk] = cfg.refusals[rk];

  // The pedestal display: the latest to say hello as display 4, heard within SILENT_MS.
  A.display = function () {
    var best = null, now = Date.now();
    for (var k in A.displays) {
      if (!A.displays.hasOwnProperty(k)) continue;
      var d = A.displays[k];
      if (d.idx != A.DISPLAY || now - d.heard > A.SILENT_MS) continue;
      if (!best || d.order > best.order) best = d;
    }
    return best;
  };

  A.line = function (idx, kind, text) {
    return { idx: idx, text: text, value: '', controlType: '', kind: kind, clickable: false, disabled: false,
             key: 'relay:' + kind, level: 0, live: kind === 'alert' ? 'assertive' : '', options: null };
  };
  A.only = function (el) { return JSON.stringify({ ok: true, page: '', elements: [el] }); };

  A.noDisplay = function () {
    if (!A.everHeard && Date.now() - A.startedAt < A.SILENT_MS) return A.only(A.line(900001, 'static', cfg.reading));
    var t = cfg.silent;
    if (!A.everHeard && A.pkg === 'Missing') t = 'BA\'s display reader is not installed.';
    else if (!A.everHeard && A.pkg === 'Outdated') t = 'Restart the simulator to finish installing BA\'s display reader.';
    return A.only(A.line(900002, 'alert', t));
  };

  // A refused press leads the list for NOTICE_MS; the read after it ends is the full list again,
  // so the alert does not linger on a page that has not changed.
  A.withNotice = function (out) {
    var n = A.notice;
    if (!n) return out;
    var parsed = null;
    try { parsed = JSON.parse(out); } catch (e) { return out; }
    if (Date.now() - n.at > A.NOTICE_MS) {
      A.notice = null;
      if (n.shown && parsed && parsed.unchanged && A.lastFull) return JSON.stringify(A.lastFull);
      return out;
    }
    var base = parsed && !parsed.unchanged && parsed.elements ? parsed : A.lastFull;
    if (!base) return out;
    n.shown = true;
    return JSON.stringify({ ok: true, page: base.page, elements: [A.line(900003, 'alert', n.text)].concat(base.elements) });
  };

  A.scrape = function () {
    if (!A.bus) return JSON.stringify({ ok: false, error: 'no bus' });
    var d = A.display();
    if (!d) return A.noDisplay();
    A.everHeard = true;
    if (d.uid !== A.uid) A.reset(d.uid);
    var now = Date.now();

    var out = null;
    if (A.reply) {
      var r = A.reply;
      A.reply = null;
      if (r.ok) {
        out = String(r.result);
        try { var p = JSON.parse(out); if (p && p.ok && !p.unchanged && p.elements) A.lastFull = p; } catch (e) { }
      } else if (String(r.result) === 'no reader') {
        A.forceInstall = true;
        A.installedFor = null;
      }
    }

    var needs = (A.forceInstall || d.reader !== A.version) && A.installedFor !== d.uid;
    if (needs && A.source && (!A.installReq || now - A.pending[A.installReq].at > A.RESEND_MS)) {
      A.installReq = A.send('install', { version: A.version, source: A.source }, 'install');
    }
    if (!A.scrapeReq || !A.pending[A.scrapeReq] || now - A.pending[A.scrapeReq].at > A.RESEND_MS) {
      if (A.scrapeReq) delete A.pending[A.scrapeReq];
      A.scrapeReq = A.send('call', { fn: 'scrape', args: [] }, 'scrape');
    }

    if (out === null) out = A.lastFull ? JSON.stringify({ ok: true, unchanged: true }) : A.only(A.line(900001, 'static', cfg.reading));
    return A.withNotice(out);
  };

  A.call = function (fn, args) {
    if (!A.bus) return 'no bus';
    var d = A.display();
    if (!d) return 'no display';
    if (d.uid !== A.uid) A.reset(d.uid);
    A.send('call', { fn: fn, args: args }, 'press');
    return 'sent';
  };
  A.clickElement = function (idx) { return A.call('clickElement', [idx]); };
  A.setValue = function (idx, text) { return A.call('setValue', [idx, String(text)]); };
  A.deleteValue = function (idx) { return A.call('deleteValue', [idx]); };
  A.pressKey = function (name) { return A.call('pressKey', [String(name)]); };

  if (!A.bus) return false;
  try {
    var sub = A.bus.getSubscriber();
    A._subs.push(sub.on(cfg.topic + 'hello').handle(A.onHello));
    A._subs.push(sub.on(cfg.topic + 'resp').handle(A.onResp));
  } catch (e) { return false; }
  window[cfg.global] = A;
  return true;
  }

  if (!make(FMS)) return 'MSFSBA_G6000_FMS_NO_BUS';
  make(EMS);
  return MARKER;
})();
