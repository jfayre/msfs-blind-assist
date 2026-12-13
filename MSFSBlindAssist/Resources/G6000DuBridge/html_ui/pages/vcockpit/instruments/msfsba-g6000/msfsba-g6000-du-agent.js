// MSFS Blind Assist - Global 6000 display loader (package version 2).
// Loaded into each INI_G6000_DU display unit by this package's copy of ini-g6000-du.html: iniBuilds'
// own template plus this one script. The display units are not reliably listed by the Coherent
// debugger, but they share the aircraft's synced WT EventBus, so BA reaches them over the bus:
//   publishes  msfsba_du_hello {uid, idx, ver, reader, at}        every 2 s
//   listens    msfsba_du_req   {to, reqId, op, arg}
//                op 'install'  arg {version, source}: BA's FMS reader, kept until a new version comes
//                op 'call'     arg {fn, args}: calls the reader's exported function fn
//   replies    msfsba_du_resp  {uid, reqId, ok, result}
// The loader holds no reader logic, so a reader fix ships with BA and needs no simulator restart.
// ES5 only (Coherent GT is Chromium 49).
(function () {
  if (window.__msfsbaDuBridge) return;
  window.__msfsbaDuBridge = true;
  var VERSION = 2;
  var uid = 'du-' + Math.floor(Math.random() * 1e9).toString(36);
  var bus = null, idx = null;
  var readerVersion = null;

  function findBus() {
    var all = document.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var e = all[i];
      var b = e.eventBus || e.bus;
      if (b && typeof b.getPublisher === 'function' && typeof b.getSubscriber === 'function') {
        if (idx === null) idx = e.instrumentIndex !== undefined ? e.instrumentIndex : (e.urlConfig && e.urlConfig.index);
        return b;
      }
    }
    return null;
  }

  function pub(topic, data) {
    try { bus.getPublisher().pub(topic, data, true, false); } catch (e) { }
  }

  function run(r) {
    if (r.op === 'install') {
      var a = r.arg || {};
      if (readerVersion !== null && readerVersion === a.version && window.__MSFSBA_G6000_FMS_READER) return readerVersion;
      var reader = (0, eval)(String(a.source));
      if (!reader || typeof reader !== 'object') throw new Error('the reader did not evaluate to an object');
      window.__MSFSBA_G6000_FMS_READER = reader;
      readerVersion = a.version;
      return readerVersion;
    }
    if (r.op === 'call') {
      var rd = window.__MSFSBA_G6000_FMS_READER;
      if (!rd) return { notReady: true };
      var c = r.arg || {};
      if (!Object.prototype.hasOwnProperty.call(rd, c.fn) || typeof rd[c.fn] !== 'function') throw new Error('no reader function ' + c.fn);
      return { value: rd[c.fn].apply(rd, c.args || []) };
    }
    return { unknown: true };
  }

  function onReq(r) {
    if (!r || (r.to !== uid && r.to !== 'all')) return;
    var out = { uid: uid, reqId: r.reqId, ok: true, result: null };
    try {
      var v = run(r);
      if (r.op === 'install') out.result = v;
      else if (v.unknown) { out.ok = false; out.result = 'unknown op'; }
      else if (v.notReady) { out.ok = false; out.result = 'no reader'; }
      else out.result = v.value;
    } catch (e) {
      out.ok = false; out.result = String(e && e.stack || e);
    }
    pub('msfsba_du_resp', out);
  }

  function hello() {
    pub('msfsba_du_hello', { uid: uid, idx: idx, ver: VERSION, reader: readerVersion, at: Date.now() });
  }

  function start() {
    bus = findBus();
    if (!bus) { setTimeout(start, 1000); return; }
    bus.getSubscriber().on('msfsba_du_req').handle(onReq);
    hello();
    setInterval(hello, 2000);
  }

  if (document.readyState === 'complete') setTimeout(start, 2000);
  else window.addEventListener('load', function () { setTimeout(start, 2000); });
})();
