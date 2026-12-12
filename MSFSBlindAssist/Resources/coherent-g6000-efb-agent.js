// In-page reader for the iniBuilds Global 6000 EFB (window.__MSFSBA_G6000_EFB), injected over the
// Coherent debugger into the views "INI_G6000_EFB_1" (captain) and "INI_G6000_EFB_2" (first officer)
// by CoherentPmdgEfbClient.ForGlobal6000. The EFB is an ordinary web page under <ini-efb-global>:
// real buttons, switches, sliders and number fields, every page kept in the DOM and the inactive
// ones hidden. Live survey and fixtures: tools/g6000-efb-test (capture.js), 2026-12-12.
//
// ES5 ONLY. Coherent GT is Chromium 49: var (no const/let), no arrow functions, no template
// literals, no String.includes / Array.from / Object.assign. Use indexOf and plain loops.
//
// Contract, identical to coherent-md11-efb-agent.js so the shared FbwEfbForm consumes it:
//   scrape()            -> JSON string {ok, unchanged?, page, elements:[...]}
//   clickElement(idx)   -> click the element carrying that stamped idx
//   setValue(idx, text) -> type into it
// Element: {idx,text,value,controlType,kind,clickable,level,live,disabled,options,min,max,step}
//   kind: 'tab' | 'button' | 'link' | 'heading' (+level) | 'static' | 'alert'
//   controlType: 'text' | 'checkbox' | 'select' | 'range'
// Optional: key (a reconcile key stable across state flips) and announceChange (speak this
// control's new label after the pilot's own press), as the MD-11 reader uses them.
(function () {
  var A = {};
  A.INSTALLED = 'MSFSBA_G6000_EFB_INSTALLED';
  A.ATTR = 'data-g6k-efb-idx';
  A.OFF_TEXT = 'EFB is off or still starting';
  A.FORCE_FULL_EVERY = 20;
  A.OBSERVER_OPTS = { childList: true, subtree: true, characterData: true, attributes: true,
                      attributeFilter: ['class', 'style', 'disabled', 'value', 'checked'] };
  A._dirty = true;
  A._everScraped = false;
  A._pollCount = 0;
  A._idx = 0;
  A._markDirty = function () { A._dirty = true; };

  // ---------------------------------------------------------------------------------
  // small helpers
  // ---------------------------------------------------------------------------------

  A.hasClass = function (el, c) {
    if (!el || el.nodeType !== 1) return false;
    var cn = el.getAttribute('class') || '';
    return (' ' + cn + ' ').indexOf(' ' + c + ' ') >= 0;
  };

  A.isHidden = function (el) {
    if (!el || !el.getBoundingClientRect) return false;
    // Every page stays mounted; the inactive ones are hidden. Reading them would mix pages.
    var r = el.getBoundingClientRect();
    if (r.width <= 0 && r.height <= 0) return true;
    var st = null;
    try { st = window.getComputedStyle(el); } catch (e) { return false; }
    if (!st) return false;
    return st.display === 'none' || st.visibility === 'hidden' || st.opacity === '0';
  };
  A.isVisible = function (el) { return !!el && !A.isHidden(el); };

  // Rendered text of an element, hidden descendants left out. SVG elements have no innerText.
  A.txt = function (el) {
    if (!el) return '';
    var t = el.innerText;
    if (typeof t !== 'string') t = A.visibleText(el);
    return t.replace(/\s+/g, ' ').trim();
  };
  A.visibleText = function (el) {
    var s = '';
    for (var i = 0; i < el.childNodes.length; i++) {
      var n = el.childNodes[i];
      if (n.nodeType === 3) s += n.textContent + ' ';
      else if (n.nodeType === 1 && !A.isHidden(n)) s += A.visibleText(n);
    }
    return s;
  };

  // Text belonging to THIS element rather than its descendants, so no line is read twice.
  A.ownText = function (el) {
    var s = '';
    for (var i = 0; i < el.childNodes.length; i++) {
      var n = el.childNodes[i];
      if (n.nodeType === 3) s += n.textContent + ' ';
    }
    return s.replace(/\s+/g, ' ').trim();
  };

  A.root = function () { return document.querySelector('ini-efb-global') || document.body; };
  A.findRoot = function () { return A.root(); };

  A.stamp = function (node) { node.setAttribute(A.ATTR, String(++A._idx)); return A._idx; };

  // One element record with every contract field present. `node` is stamped with the idx
  // (null for a synthetic element with nothing to click).
  A.el = function (node, f) {
    var o = { idx: node ? A.stamp(node) : ++A._idx, text: '', value: '', controlType: '', kind: '',
              clickable: false, level: 0, live: '', disabled: false, options: null };
    for (var k in f) if (f.hasOwnProperty(k)) o[k] = f[k];
    return o;
  };

  // ---------------------------------------------------------------------------------
  // building blocks: tried on every element before the generic rules; the first whose
  // match() says yes emits for that element and owns its whole subtree. Order is priority.
  // ---------------------------------------------------------------------------------

  A.BLOCKS = [];
  A.block = function (name, match, emit) { A.BLOCKS.push({ name: name, match: match, emit: emit }); };
  A.runBlocks = function (el, els) {
    for (var i = 0; i < A.BLOCKS.length; i++) {
      var b = A.BLOCKS[i];
      if (b.match(el)) { b.emit(el, els); return true; }
    }
    return false;
  };

  // ---------------------------------------------------------------------------------
  // generic rules
  // ---------------------------------------------------------------------------------

  // A card's title (.header-title), a page title (.page-settings__header) or a real heading.
  A.headingLevel = function (el) {
    if (A.hasClass(el, 'page-settings__header')) return 1;
    if (A.hasClass(el, 'header-title')) return 2;
    var m = /^H([1-4])$/.exec(el.tagName);
    return m ? Number(m[1]) : 0;
  };

  A.isControl = function (el) {
    var t = el.tagName;
    return t === 'BUTTON' || t === 'INPUT' || t === 'SELECT' || t === 'TEXTAREA' ||
           (t === 'A' && A.hasClass(el, 'clickable-anchor'));
  };

  A.controlFor = function (el) {
    var t = el.tagName;
    if (t === 'INPUT') {
      var type = (el.getAttribute('type') || 'text').toLowerCase();
      if (type === 'checkbox') return A.el(el, { controlType: 'checkbox', value: el.checked ? 'true' : 'false', disabled: !!el.disabled });
      if (type === 'range') {
        return A.el(el, { controlType: 'range', value: String(el.value),
          min: Number(el.getAttribute('min') || 0), max: Number(el.getAttribute('max') || 100),
          step: Number(el.getAttribute('step') || 1), disabled: !!el.disabled });
      }
      return A.el(el, { controlType: 'text', value: String(el.value == null ? '' : el.value), disabled: !!el.disabled });
    }
    if (t === 'TEXTAREA') return A.el(el, { controlType: 'text', value: String(el.value || ''), disabled: !!el.disabled });
    if (t === 'SELECT') {
      var opts = [];
      for (var i = 0; i < el.options.length; i++) opts.push(A.txt(el.options[i]) || el.options[i].text);
      var sel = el.selectedIndex >= 0 ? opts[el.selectedIndex] : '';
      return A.el(el, { controlType: 'select', value: sel, options: opts, disabled: !!el.disabled });
    }
    if (t === 'A') return A.el(el, { kind: 'link', text: A.txt(el), clickable: true });
    return A.el(el, { kind: 'button', text: A.txt(el), clickable: true, disabled: !!el.disabled });
  };

  A.collect = function () {
    var els = [];
    A._idx = 0;

    // Every scrape restamps from 1 in DOM order; a node no longer walked would keep an old number
    // that collides with a live one, so drop every old stamp first.
    var stale = A.root().querySelectorAll('[' + A.ATTR + ']');
    for (var s = 0; s < stale.length; s++) stale[s].removeAttribute(A.ATTR);

    function walkBody(el) {
      if (A.runBlocks(el, els)) return;
      if (A.isControl(el)) {
        var c = A.controlFor(el);
        if (c.text || c.value || c.controlType) els.push(c);
        return;                                     // never descend into a control
      }
      var lvl = A.headingLevel(el);
      if (lvl > 0) {
        var ht = A.txt(el);
        if (ht) els.push(A.el(el, { kind: 'heading', text: ht, level: lvl }));
        return;
      }
      var own = A.ownText(el);
      if (own) els.push(A.el(el, { kind: 'static', text: own }));
      for (var k = 0; k < el.children.length; k++) walk(el.children[k]);
    }

    function walk(el) {
      if (!el || el.nodeType !== 1) return;
      if (A.isHidden(el)) return;
      walkBody(el);
    }

    walk(A.root());

    // A powered-off or still-loading EFB renders nothing visible: say so rather than show an
    // empty list a pilot would take for a page with nothing on it.
    if (!els.length) els.push(A.el(null, { kind: 'static', text: A.OFF_TEXT }));
    return els;
  };

  A.currentPage = function () { return ''; };

  // The observer is disconnected around collect(): collect() stamps attributes itself, and an
  // observer watching attributes would re-arm the dirty flag from the reader's own bookkeeping,
  // so unchanged:true could never fire (the MD-11 reader's SELF-TRIGGER TRAP).
  A.scrape = function () {
    try {
      A._pollCount++;
      var forceFull = !A._everScraped || (A._pollCount % A.FORCE_FULL_EVERY === 0);
      if (!A._dirty && !forceFull) return JSON.stringify({ ok: true, unchanged: true });
      A._dirty = false;                             // before the walk: a mutation mid-walk dirties the next poll
      A._everScraped = true;

      var page = A.currentPage(), els;
      if (A._obs) { try { A._obs.disconnect(); } catch (e1) {} }
      try { els = A.collect(); }
      finally { if (A._obs) { try { A._obs.observe(A.root(), A.OBSERVER_OPTS); } catch (e2) {} } }
      return JSON.stringify({ ok: true, page: page, elements: els });
    } catch (e) {
      return JSON.stringify({ ok: false, error: String(e && e.message ? e.message : e) });
    }
  };

  // ---------------------------------------------------------------------------------
  // input (Task 5 completes these)
  // ---------------------------------------------------------------------------------

  A.find = function (idx) { return document.querySelector('[' + A.ATTR + '="' + idx + '"]'); };

  A.clickElement = function () { return false; };
  A.setValue = function () { return false; };

  // ---------------------------------------------------------------------------------
  // install: a re-injection replaces A, so the previous observer and listeners are torn down
  // through the handles kept on window.
  // ---------------------------------------------------------------------------------

  try {
    if (window.__MSFSBA_G6000_EFB_OBS && typeof window.__MSFSBA_G6000_EFB_OBS.disconnect === 'function') {
      window.__MSFSBA_G6000_EFB_OBS.disconnect();
    }
  } catch (e) {}
  try {
    var oldH = window.__MSFSBA_G6000_EFB_HANDLERS;
    if (oldH) {
      try { document.removeEventListener('change', oldH.change, true); } catch (eh1) {}
      try { document.removeEventListener('input', oldH.input, true); } catch (eh2) {}
    }
  } catch (e) {}

  try {
    var obs = new MutationObserver(A._markDirty);
    obs.observe(A.root(), A.OBSERVER_OPTS);
    A._obs = obs;
    window.__MSFSBA_G6000_EFB_OBS = obs;
  } catch (e) {
    // No observer -> never gate. Slower, but a stale screen is far worse than a busy one.
    A.scrape = (function (inner) {
      return function () { A._dirty = true; return inner.apply(A, arguments); };
    })(A.scrape);
  }

  // A switch flip changes the checkbox's checked PROPERTY, which no observer sees: listen for it.
  try {
    document.addEventListener('change', A._markDirty, true);
    document.addEventListener('input', A._markDirty, true);
    window.__MSFSBA_G6000_EFB_HANDLERS = { change: A._markDirty, input: A._markDirty };
  } catch (e) {}

  window.__MSFSBA_G6000_EFB = A;
  return A.INSTALLED;
})();
