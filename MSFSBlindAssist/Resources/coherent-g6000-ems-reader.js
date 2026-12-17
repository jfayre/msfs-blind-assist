// MSFS Blind Assist - iniBuilds Global 6000 EMS reader.
// Sent by BA's display relay over the aircraft's bus into EMS unit 1, where BA's loader (package v3) keeps it
// (docs/global-6000.md, "The EMS window"). It reads the EMS screen and presses the EMS's own keys; it never
// writes a test, breaker or bus-isolation variable (the EMS does that from its keys).
//
// Contract (the EFB readers' shape, as the FMS reader's):
//   scrape()       -> JSON {ok, unchanged?, page, elements:[...]}
//   pressKey(name) -> 'ok' | 'off' (unpowered or starting) | 'unavailable' (not a key the window offers)
// Elements (key: identity across reads):
//   title          {kind:'heading', key:'title'}
//   a row          {kind:'row', role:'row', key:'row:<n>', text:<name[, bus][, panel]>, value:<state>, tag:'selected'|''}
//   an index link  {kind:'button', role:'link', key:'lsk:<n>'|'rsk:<n>', text}
//   no rows        {kind:'static', key:'empty'}            ("NO CIRCUIT BREAKERS OUT")
//   page           {kind:'static', key:'pages', text:'Page 1 of 2'} only with two or more
//   message        {kind:'static', key:'message', live:'polite'}
//   dark screen    one {kind:'static', key:'state', text:'EMS off'|'EMS starting'}
// Measured on aircraft 1.0.3, 2026-12-16 (fixtures/ems-pages.json): .ems-lcd.kind-(index|cb|ctrl) holds
// .ems-title, .ems-page ("1/2"), .ems-rows > .ems-row[.sel] at top 19.9% + 12.4% per line, with span.nm,
// span.bus, span.loc and span.st, or .ems-empty; then .ems-msg. Keys reach the EMS as interaction events
// "Global_EMS_<unit>_<KEY>"; in standby the first one only wakes it.
//
// ES5 ONLY (Coherent GT is Chromium 49).
(function () {
  var R = { version: 1 };
  R.FORCE_FULL_EVERY = 10;
  R._lastSig = null;
  R._polls = 0;
  R._ids = {};
  R._nextId = 1;
  R.KEYS = {
    LSK1: 1, LSK2: 1, LSK3: 1, LSK4: 1, LSK5: 1, LSK6: 1,
    RSK1: 1, RSK2: 1, RSK3: 1, RSK4: 1, RSK5: 1, RSK6: 1,
    STAT: 1, SYS: 1, BUS: 1, CNTL: 1, TEST: 1, EMER: 1, PREV_PG: 1, NEXT_PG: 1
  };

  R.inst = function () { return document.querySelector('ini-g6000-ems'); };
  R.system = function () { var i = R.inst(); return i && i.emsSystem ? i.emsSystem : null; };

  // 'on', 'off' or 'starting', from the EMS's own state.
  R.power = function (sys) {
    if (!sys.power || !sys.power.on) return 'off';
    if (sys.startingUp && sys.startingUp.get()) return 'starting';
    return 'on';
  };

  R.text = function (el) {
    return el ? String(el.textContent || '').replace(/\s+/g, ' ').replace(/^ | $/g, '') : '';
  };

  // An element keeps its idx while its key lives.
  R.idFor = function (key) {
    if (!R._ids.hasOwnProperty(key)) R._ids[key] = R._nextId++;
    return R._ids[key];
  };

  R.el = function (f) {
    var o = { idx: R.idFor(f.key), text: '', value: '', controlType: '', kind: 'static', clickable: false, disabled: false,
              key: '', role: '', tag: '', level: 0, live: '', options: null };
    for (var k in f) if (f.hasOwnProperty(k)) o[k] = f[k];
    return o;
  };

  // The row's line, 1..6, from its place on the screen.
  R.line = function (row, fallback) {
    var m = /top:\s*([\d.]+)%/.exec(row.getAttribute('style') || '');
    if (!m) return fallback;
    var n = Math.round((parseFloat(m[1]) - 19.9) / 12.4) + 1;
    return n >= 1 && n <= 6 ? n : fallback;
  };

  R.collect = function (lcd) {
    var out = [];
    var title = R.text(lcd.querySelector('.ems-title'));
    if (title) out.push(R.el({ kind: 'heading', key: 'title', text: title }));
    var index = /(^|\s)kind-index(\s|$)/.test(lcd.className || '');
    var rows = lcd.querySelectorAll('.ems-rows .ems-row');
    for (var i = 0; i < rows.length; i++) {
      var row = rows[i], n = R.line(row, i + 1);
      var nm = R.text(row.querySelector('.nm')), st = R.text(row.querySelector('.st'));
      if (index) {
        if (nm) out.push(R.el({ kind: 'button', role: 'link', clickable: true, key: 'lsk:' + n, text: nm }));
        if (st) out.push(R.el({ kind: 'button', role: 'link', clickable: true, key: 'rsk:' + n, text: st }));
        continue;
      }
      var name = nm, bus = R.text(row.querySelector('.bus')), loc = R.text(row.querySelector('.loc'));
      if (bus) name += ', ' + bus;
      if (loc) name += ', ' + loc;
      out.push(R.el({ kind: 'row', role: 'row', clickable: true, key: 'row:' + n, text: name, value: st,
                      tag: /(^|\s)sel(\s|$)/.test(row.className || '') ? 'selected' : '' }));
    }
    var empty = R.text(lcd.querySelector('.ems-rows .ems-empty'));
    if (empty) out.push(R.el({ key: 'empty', text: empty }));
    var pg = /^(\d+)\s*\/\s*(\d+)$/.exec(R.text(lcd.querySelector('.ems-page')));
    if (pg && parseInt(pg[2], 10) > 1) out.push(R.el({ key: 'pages', text: 'Page ' + pg[1] + ' of ' + pg[2] }));
    var msg = R.text(lcd.querySelector('.ems-msg'));
    if (msg) out.push(R.el({ key: 'message', text: msg, live: 'polite' }));
    return { page: title, els: out };
  };

  R.scrape = function () {
    try {
      R._polls++;
      var sys = R.system();
      if (!sys) return JSON.stringify({ ok: false, error: 'no EMS' });
      var page, els, power = R.power(sys);
      if (power !== 'on') {
        page = '';
        els = [R.el({ key: 'state', text: power === 'off' ? 'EMS off' : 'EMS starting' })];
      } else {
        var lcd = document.querySelector('.ems-lcd');
        if (!lcd) return JSON.stringify({ ok: false, error: 'no EMS screen' });
        var c = R.collect(lcd);
        page = c.page; els = c.els;
      }
      var sig = page + '\n' + JSON.stringify(els);
      var force = R._polls % R.FORCE_FULL_EVERY === 0;
      if (sig === R._lastSig && !force) return JSON.stringify({ ok: true, unchanged: true });
      R._lastSig = sig;
      return JSON.stringify({ ok: true, page: page, elements: els });
    } catch (e) {
      return JSON.stringify({ ok: false, error: String(e && e.message ? e.message : e) });
    }
  };

  R.pressKey = function (name) {
    name = String(name);
    if (!R.KEYS.hasOwnProperty(name)) return 'unavailable';
    var inst = R.inst(), sys = R.system();
    if (!inst || !sys || R.power(sys) !== 'on') return 'off';
    var ev = 'Global_EMS_' + sys.index + '_' + name;
    // In standby the EMS takes the first key as a wake only: send it again so the pilot's press lands.
    if (sys.standby && sys.standby.get()) inst.onInteractionEvent([ev]);
    inst.onInteractionEvent([ev]);
    R._lastSig = null;
    return 'ok';
  };

  return R;
})()
