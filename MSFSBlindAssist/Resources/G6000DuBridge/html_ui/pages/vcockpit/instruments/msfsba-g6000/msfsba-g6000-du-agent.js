// MSFS Blind Assist - Global 6000 display loader (package version 3).
// Loaded into each INI_G6000_DU display unit and each INI_G6000_EMS unit by this package's copies of
// ini-g6000-du.html and ini-g6000-ems.html: iniBuilds' own templates plus this one script. Neither instrument
// is reliably listed by the Coherent debugger, but they share the aircraft's synced WT EventBus, so BA reaches
// them over the bus. A display unit uses the msfsba_du_ topics, an EMS unit the msfsba_ems_ topics, so an EMS
// (index 1 or 2) can never answer the FMS relay, which looks for display 4 (the instrument's templateID says
// which one this is):
//   publishes  <pre>hello {uid, idx, ver, reader, at}        every 2 s (idx: the DU's index, the EMS's unit)
//   listens    <pre>req   {to, reqId, op, arg}
//                op 'install'  arg {version, source}: BA's reader, kept until a new version comes
//                op 'call'     arg {fn, args}: calls the reader's exported function fn
//   replies    <pre>resp  {uid, reqId, ok, result}
// The loader holds no reader logic, so a reader fix ships with BA and needs no simulator restart.
// ES5 only (Coherent GT is Chromium 49).
(function () {
  if (window.__msfsbaDuBridge) return;
  window.__msfsbaDuBridge = true;
  var VERSION = 3;
  var uid = null;
  var bus = null, idx = null, ems = false;
  var pre = 'msfsba_du_';
  var readerGlobal = '__MSFSBA_G6000_FMS_READER';
  var readerVersion = null;

  function findBus() {
    var all = document.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var e = all[i];
      var b = e.eventBus || e.bus;
      if (b && typeof b.getPublisher === 'function' && typeof b.getSubscriber === 'function') {
        ems = e.templateID === 'INI_G6000_EMS';
        if (ems) idx = e.emsIndex;
        else idx = e.instrumentIndex !== undefined ? e.instrumentIndex : (e.urlConfig && e.urlConfig.index);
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
      if (readerVersion !== null && readerVersion === a.version && window[readerGlobal]) return readerVersion;
      var reader = (0, eval)(String(a.source));
      if (!reader || typeof reader !== 'object') throw new Error('the reader did not evaluate to an object');
      window[readerGlobal] = reader;
      readerVersion = a.version;
      return readerVersion;
    }
    if (r.op === 'call') {
      var rd = window[readerGlobal];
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
    pub(pre + 'resp', out);
  }

  function hello() {
    pub(pre + 'hello', { uid: uid, idx: idx, ver: VERSION, reader: readerVersion, at: Date.now() });
  }

  function start() {
    bus = findBus();
    if (!bus) { setTimeout(start, 1000); return; }
    if (ems) { pre = 'msfsba_ems_'; readerGlobal = '__MSFSBA_G6000_EMS_READER'; }
    uid = (ems ? 'ems-' : 'du-') + Math.floor(Math.random() * 1e9).toString(36);
    bus.getSubscriber().on(pre + 'req').handle(onReq);
    hello();
    setInterval(hello, 2000);
  }

  if (document.readyState === 'complete') setTimeout(start, 2000);
  else window.addEventListener('load', function () { setTimeout(start, 2000); });
})();
