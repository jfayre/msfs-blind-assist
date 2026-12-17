// BA's FMS reader for the iniBuilds Global 6000's pedestal display (display 4). It is not injected
// over the Coherent debugger: the display units are not reliably listed there. The relay
// (coherent-g6000-fms-agent.js) sends this file over the aircraft's synced EventBus to BA's display
// loader (Community package zzz-msfsba-g6000-du-bridge), which evaluates it inside the display and
// calls its functions by name. Its evaluation is the reader object itself.
// Measurements: docs/global-6000.md, "The FMS window"; fixtures: tools/g6000-efb-test/fixtures/fms-*.html.
//
// ES5 ONLY. Coherent GT is Chromium 49: var (no const/let), no arrow functions, no template
// literals, no String.includes / Array.from / Object.assign. Use indexOf and plain loops.
//
// Contract (the EFB readers' shape, so the relay can hand it to FbwEfbForm unchanged):
//   scrape()             -> JSON string {ok, unchanged?, page, elements:[...]}
//   clickElement(idx)    -> 'ok' | 'stale' | 'unavailable' | 'not a control' | 'failed'
//   setValue(idx, text)  -> 'sent' (a field: cleared, typed, clicked) | 'ok' (a choice) | refusal
//   deleteValue(idx)     -> 'sent' | 'stale' | 'unavailable' | 'cannot delete'
//   pressKey(name)       -> 'ok' | 'unavailable' | 'no such key' | 'failed' (the window's keypad keys)
// Element: {idx, text, value, controlType, kind, clickable, disabled, key, level, live, options}
(function () {
  var R = { version: 3 };
  R.ATTR = 'data-g6k-fms-idx';
  R.FORCE_FULL_EVERY = 20;
  R._idx = 0;
  R._synth = {};
  R._latest = {};
  R._lastSig = null;
  R._polls = 0;
  R._sp = { pilot: null, copilot: null };
  // The scratchpad message's alert key carries a count that steps on the first message after each of
  // the reader's own presses on a field: the window speaks an alert once per key, so a second refusal
  // in the same words is still heard, and a message left over from before an accepted entry is not.
  R._spSeq = { pilot: 0, copilot: 0 };
  R._spAwait = { pilot: false, copilot: false };
  // Each element's row content at the last two reads: a press is refused when the row the pilot saw
  // is not the row now there (a reused node on a page turn keeps its stamp).
  R._prevRows = {};

  // ---------------------------------------------------------------------------------
  // the bus: typing, delete and the scratchpad's state ride it (measured 2026-12-13)
  // ---------------------------------------------------------------------------------

  R.findBus = function () {
    var all = document.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var b = all[i].eventBus || all[i].bus;
      if (b && typeof b.getPublisher === 'function' && typeof b.getSubscriber === 'function') return b;
    }
    if (document.body && document.body.eventBus) return document.body.eventBus;
    return null;
  };
  R.bus = R.findBus();
  R.pub = function (topic, data, sync) {
    if (!R.bus) R.bus = R.findBus();
    if (!R.bus) throw new Error('no bus');
    R.bus.getPublisher().pub(topic, data, sync !== false, false);
  };
  (function subscribe() {
    if (!R.bus) return;
    var sides = ['pilot', 'copilot'];
    for (var i = 0; i < sides.length; i++) {
      (function (side) {
        try {
          R.bus.getSubscriber().on('mkp_scratchpad_display_' + side).handle(function (v) {
            if (v && v.message && R._spAwait[side]) { R._spSeq[side]++; R._spAwait[side] = false; }
            R._sp[side] = v;
          });
        } catch (e) { }
      })(sides[i]);
    }
  })();

  // ---------------------------------------------------------------------------------
  // small helpers
  // ---------------------------------------------------------------------------------

  R.cls = function (el) { return (el && el.getAttribute && el.getAttribute('class')) || ''; };
  R.hasClass = function (el, c) { return (' ' + R.cls(el) + ' ').indexOf(' ' + c + ' ') >= 0; };
  R.classEnds = function (el, suffix) {
    var t = R.cls(el).split(/\s+/);
    for (var i = 0; i < t.length; i++) if (t[i].length >= suffix.length && t[i].slice(-suffix.length) === suffix) return true;
    return false;
  };
  R.textOf = function (el) { return el ? String(el.textContent || '').replace(/\s+/g, ' ').trim() : ''; };

  // Hidden by the display's own classes or style. Never by layout: a closed list is width 0 yet
  // real, and the tests run without layout.
  R.isHidden = function (el) {
    if (!el || el.nodeType !== 1) return false;
    if (el.hasAttribute('hidden')) return true;
    var t = R.cls(el).split(/\s+/);
    for (var i = 0; i < t.length; i++) {
      if (t[i] === 'hidden') return true;
      if (t[i].length > 8 && t[i].slice(-8) === '--hidden') return true;
    }
    var st = el.style;
    if (st && (st.display === 'none' || st.visibility === 'hidden')) return true;
    try {
      var cs = window.getComputedStyle(el);
      if (cs && (cs.display === 'none' || cs.visibility === 'hidden')) return true;
    } catch (e) { }
    return false;
  };

  R.isDisabled = function (el) {
    return !!el.disabled || el.getAttribute('aria-disabled') === 'true' || R.hasClass(el, 'disabled') ||
      R.classEnds(el, '--disabled') || R.hasClass(el, 'mkp-input--readonly');
  };

  // An element keeps its idx while it lives, so an unchanged page reads unchanged and an index
  // the pilot holds still means the same control; a re-rendered element gets a new one.
  // The stamp is "<this reader's token>:<idx>": a newer reader installed over an older one (a BA update)
  // takes the older one's stamps as none, so two nodes never share an index.
  R._token = new Date().getTime().toString(36) + Math.floor(Math.random() * 1e6).toString(36);
  R.stamp = function (node) {
    var v = node.getAttribute(R.ATTR);
    if (v && v.indexOf(R._token + ':') === 0) return parseInt(v.substring(R._token.length + 1), 10);
    node.setAttribute(R.ATTR, R._token + ':' + (++R._idx));
    return R._idx;
  };
  R.stamped = function (idx) { return document.querySelector('[' + R.ATTR + '="' + R._token + ':' + idx + '"]'); };
  R.synth = function (key) { if (!R._synth[key]) R._synth[key] = ++R._idx; return R._synth[key]; };

  // ---------------------------------------------------------------------------------
  // the pane: the first whose "M" menu shows the FMS (display 4 has two; the other one keeps an
  // FMS page mounted, marked active, under its MAP)
  // ---------------------------------------------------------------------------------

  R.windowOf = function (pane) { return R.textOf(pane.querySelector('.m-button .list-item--active')); };
  R.panes = function () { return document.querySelectorAll('.mfw-pane'); };
  R.fmsPane = function () {
    var ps = R.panes();
    for (var i = 0; i < ps.length; i++) if (R.windowOf(ps[i]) === 'FMS') return ps[i];
    return null;
  };
  R.sideOf = function (pane) { return pane && pane.getAttribute('data-mkp-mouse-side') === 'copilot' ? 'copilot' : 'pilot'; };

  // ---------------------------------------------------------------------------------
  // the walk
  // ---------------------------------------------------------------------------------

  R.SKIP_TAGS = { SVG: 1, svg: 1, SCRIPT: 1, STYLE: 1, CANVAS: 1 };
  R.BLOCK = { DIV: 1, LI: 1, P: 1, H1: 1, H2: 1, H3: 1, H4: 1, TABLE: 1, TBODY: 1, TD: 1, TH: 1, UL: 1 };

  // A row: its pieces join into lines, and a control in it is named by its label.
  R.isRow = function (el) {
    if (el.tagName === 'TR') return true;
    var t = R.cls(el).split(/\s+/);
    for (var i = 0; i < t.length; i++) {
      if (/(__|-)row(--|$)/.test(t[i])) return true;
      if (/cell-stack$/.test(t[i])) return true;
    }
    return false;
  };
  R.isValuePiece = function (el, stop) {
    for (var a = el; a && a !== stop; a = a.parentNode) {
      if (a.nodeType === 1 && /value/.test(R.cls(a))) return true;
    }
    return false;
  };
  R.isButton = function (el) {
    return el.tagName === 'BUTTON' || R.hasClass(el, 'clickable-button') || R.hasClass(el, 'list-item');
  };
  R.buttonLabel = function (el) {
    var l = el.querySelector('.cb-label');
    var t = R.textOf(l || el);
    if (!t && R.hasClass(el, 'close-button')) t = 'Close';
    return t;
  };

  // A field's kind from its own class ("fpln-setup-page__isa-deviation-input" -> "ISA DEVIATION").
  R.HINT_NAMES = { 'mod-origin': 'FPLN ORIG' };
  R.hintOf = function (el) {
    var t = R.cls(el).split(/\s+/);
    for (var i = 0; i < t.length; i++) {
      var m = /__([a-z0-9-]+)-input$/.exec(t[i]);
      if (m && m[1] !== 'cell') return m[1];
    }
    return '';
  };
  // A table cell's own kind ("...cell--include" -> "INCLUDE"), for a control alone in its cell.
  R.CELL_SKIP = { id: 1, pos: 1, load: 1, 'pos-pad-left': 1 };
  R.cellHint = function (el, stop) {
    for (var a = el.parentNode; a && a !== stop; a = a.parentNode) {
      if (a.tagName === 'TD') {
        var t = R.cls(a).split(/\s+/);
        for (var i = t.length - 1; i >= 0; i--) {
          var m = /--([a-z0-9-]+)$/.exec(t[i]);
          if (m && !R.CELL_SKIP[m[1]]) return m[1];
        }
        return '';
      }
    }
    return '';
  };
  R.upper = function (s) { return String(s).replace(/-/g, ' ').toUpperCase(); };

  function Walk(section) {
    this.section = section;
    this.els = [];
    this.buf = [];
    this.frames = [{ el: section, lastLabel: '', root: true }];
    this.lastLineLabel = '';
    this.used = {};
  }
  Walk.prototype.frame = function () { return this.frames[this.frames.length - 1]; };

  Walk.prototype.add = function (node, f) {
    var idx = node ? R.stamp(node) : R.synth(f.key || f.text);
    if (this.used[idx]) idx = R.synth('dup:' + (f.key || f.text) + ':' + this.els.length);
    this.used[idx] = true;
    var o = { idx: idx, text: '', value: '', controlType: '', kind: '', clickable: false, disabled: false,
              key: '', level: 0, live: '', options: null };
    for (var k in f) if (f.hasOwnProperty(k)) o[k] = f[k];
    this.els.push(o);
    R._latest[idx] = { el: node, role: f.role || 'static', row: node ? R.rowText(node) : '' };
    return o;
  };

  // Pieces in order: labels join with a space, a value after labels reads "label: value", values
  // join with commas, and a label after a value starts a new line.
  Walk.prototype.flush = function () {
    var line = null, self = this;
    function emit() {
      if (!line) return;
      var text = line.labels.join(' ');
      if (line.values.length) text = text ? text + ': ' + line.values.join(', ') : line.values.join(', ');
      if (text) {
        self.add(line.node, { kind: 'static', text: text });
        if (line.labels.length) self.lastLineLabel = line.labels.join(' ');
      }
      line = null;
    }
    for (var i = 0; i < this.buf.length; i++) {
      var p = this.buf[i];
      if (!line || (!p.value && line.values.length)) { emit(); line = { node: p.node, labels: [], values: [] }; }
      if (p.value) line.values.push(p.text); else line.labels.push(p.text);
    }
    emit();
    this.buf = [];
  };

  Walk.prototype.piece = function (node, text, isValue) {
    text = text.replace(/\s+/g, ' ').trim();
    if (!text || text === 'null') return;
    this.buf.push({ node: node, text: text, value: isValue, frame: this.frame() });
    if (!isValue) this.frame().lastLabel = text;
  };

  // The label naming a control: the label just read in its row, else the row's last label, else
  // the row's first label after it.
  Walk.prototype.labelFor = function (allowLastLine) {
    var f = this.frame();
    var last = this.buf.length ? this.buf[this.buf.length - 1] : null;
    if (last && !last.value && last.frame === f) { this.buf.pop(); return last.text; }
    if (!f.root && f.lastLabel) return f.lastLabel;
    if (!f.root) {
      var fwd = R.firstLabel(f.el);
      if (fwd) return fwd;
    }
    return allowLastLine ? this.lastLineLabel : '';
  };

  R.firstLabel = function (row) {
    var found = '';
    (function scan(n) {
      for (var i = 0; i < n.childNodes.length && !found; i++) {
        var c = n.childNodes[i];
        if (c.nodeType === 3) {
          var t = c.textContent.replace(/\s+/g, ' ').trim();
          if (t && !R.isValuePiece(n, row)) found = t;
        } else if (c.nodeType === 1 && !R.isHidden(c) && !R.isControl(c)) scan(c);
      }
    })(row);
    return found;
  };

  R.isControl = function (el) {
    return R.hasClass(el, 'mkp-input') || R.hasClass(el, 'toggle-options') || R.isButton(el);
  };

  Walk.prototype.node = function (el) {
    if (el.nodeType === 3) { this.piece(el.parentNode, el.textContent, R.isValuePiece(el.parentNode, this.frame().el)); return; }
    if (el.nodeType !== 1 || R.SKIP_TAGS[el.tagName] || R.isHidden(el)) return;
    if (R.hasClass(el, 'fms-page-footer')) return;                          // read last, under "Page keys"
    if (R.hasClass(el, 'fpln-setup-page__viato-header-persistent-mount')) return;   // the route header, twice
    if (R.hasClass(el, 'mkp-input')) { this.field(el); return; }
    if (R.hasClass(el, 'toggle-options')) { this.choice(el); return; }
    if (R.isSegGroup(el)) { this.segChoice(el); return; }
    if (R.isButton(el)) { this.button(el); return; }

    var row = R.isRow(el);
    var block = !row && R.BLOCK[el.tagName] && this.frame().root;
    if (row) { this.flush(); this.frames.push({ el: el, lastLabel: '', root: false }); }
    else if (block) this.flush();
    for (var i = 0; i < el.childNodes.length; i++) this.node(el.childNodes[i]);
    if (row) { this.flush(); this.frames.pop(); }
    else if (block) this.flush();
  };

  R.legOf = function (el, section) {
    var row = el.closest ? el.closest('.fpln-setup-page__row--viato') : null;
    if (!row) return 0;
    var rows = section.querySelectorAll('.fpln-setup-page__row--viato');
    var n = 0;
    for (var i = 0; i < rows.length; i++) {
      if (!rows[i].querySelector('.fpln-setup-page__via-input, .fpln-setup-page__to-input')) continue;
      n++;
      if (rows[i] === row) return n;
    }
    return 0;
  };

  R.fieldValue = function (el) {
    var v = el.querySelector('.mkp-input-value');
    if (!v || R.hasClass(v, 'mkp-input-value--template-empty')) return '';
    return R.textOf(v);
  };

  Walk.prototype.field = function (el) {
    var name, hint = R.hintOf(el);
    if (hint === 'via' || hint === 'to') {
      var leg = R.legOf(el, this.section);
      name = leg ? 'Leg ' + leg + ' ' + hint : R.upper(hint);
      this.frame().lastLabel = this.frame().lastLabel || '';
    } else if (R.HINT_NAMES[hint]) {
      name = R.HINT_NAMES[hint];
    } else {
      var label = this.labelFor(false);
      var h = hint ? R.upper(hint) : R.upper(R.cellHint(el, this.frame().el));
      name = label ? (h && h !== label ? label + ' ' + h : label) : (h || 'Field');
    }
    this.flush();
    var value = R.fieldValue(el);
    if (R.isDisabled(el)) {
      this.add(el, { kind: 'static', text: name + ': ' + (value || 'empty'), role: 'locked', name: name });
    } else {
      this.add(el, { controlType: 'text', text: name, value: value, key: 'field:' + name, role: 'field', name: name });
    }
  };

  Walk.prototype.choice = function (el) {
    var label = this.labelFor(true);
    var h = R.upper(R.cellHint(el, this.frame().el));
    var name = label ? (h && h !== label ? label + ' ' + h : label) : (h || 'Choice');
    this.flush();
    var c = R.readChoice(el);
    this.add(el, { controlType: 'select', text: name, value: c.value, options: c.options, key: 'choice:' + name, role: 'choice', name: name });
  };

  // The second kind of choice (DEP PERF, measured 2026-12-13): separate .fms-seg-toggle segments, the
  // selected one --active, in a group whose children hold at most one segment each (the engine bleed
  // group wraps each segment in a cell). A row holding two groups is not a group.
  R.isSegGroup = function (el) {
    if (R.hasClass(el, 'fms-seg-toggle')) return false;
    var segs = el.querySelectorAll('.fms-seg-toggle');
    if (segs.length < 2) return false;
    for (var i = 0; i < el.children.length; i++) {
      var c = el.children[i];
      var n = c.querySelectorAll('.fms-seg-toggle').length + (R.hasClass(c, 'fms-seg-toggle') ? 1 : 0);
      if (n > 1) return false;
    }
    return true;
  };
  // Their names sit in header rows laid out above them by position, which a reader without layout
  // cannot pair, so a group is named from its own class: the display's header words, matched to each
  // group by the order the headers list them (DEP PERF, 2026-12-13). The 0/1/2 group's class says
  // "trim-digits", but its header column is THRUST REV (TRIM is a read-out beside it).
  R.SEG_NAMES = [
    ['dep-perf-page__overspeed-toggle', 'OVERSPEED'],
    ['dep-perf-page__multi-toggle--outflaps', 'SLATS/FLAPS'],
    ['dep-perf-page__multi-toggle--trim-digits', 'THRUST REV'],
    ['dep-perf-page__eng-bleed-toggle', 'ENG BLEED'],
    ['dep-perf-page__rwy-cond-toggle--norm-flex', 'THRUST MODE'],
    ['dep-perf-page__rwy-cond-toggle--off-on', 'APU'],
    ['dep-perf-page__clb-grad-toggle', 'CLB GRAD UNITS'],
    ['dep-perf-page__rwy-cond-toggle', 'RWY CONDITION']
  ];
  R.segName = function (el) {
    for (var i = 0; i < R.SEG_NAMES.length; i++) if (R.hasClass(el, R.SEG_NAMES[i][0])) return R.SEG_NAMES[i][1];
    var t = R.cls(el).split(/\s+/);
    for (var j = 0; j < t.length; j++) {
      var m = /__([a-z0-9-]+?)-toggle(--[a-z0-9-]+)?$/.exec(t[j]);
      if (m) return R.upper(m[1]);
    }
    return '';
  };
  Walk.prototype.segChoice = function (el) {
    var name = R.segName(el) || this.labelFor(true) || 'Choice';
    this.flush();
    var segs = el.querySelectorAll('.fms-seg-toggle'), opts = [], value = '';
    for (var i = 0; i < segs.length; i++) {
      var lab = R.textOf(segs[i].querySelector('.fms-seg-toggle__label') || segs[i]);
      if (R.hasClass(segs[i], 'fms-seg-toggle--active')) value = lab;
      opts.push(R.isDisabled(segs[i]) ? lab + ', unavailable' : lab);
    }
    this.add(el, { controlType: 'select', text: name, value: value, options: opts, key: 'choice:' + name, role: 'seg', name: name });
  };

  R.readChoice = function (el) {
    var items = el.querySelectorAll('.toggle-options__item');
    var opts = [], value = '';
    for (var i = 0; i < items.length; i++) {
      var lab = R.textOf(items[i].querySelector('.toggle-options__item-label') || items[i]);
      if (R.hasClass(items[i], 'toggle-options__item--active') || R.hasClass(items[i], 'toggle-options__item--act')) value = lab;
      opts.push(R.hasClass(items[i], 'toggle-options__item--disabled') ? lab + ', unavailable' : lab);
    }
    return { value: value, options: opts };
  };

  Walk.prototype.button = function (el) {
    var t = R.buttonLabel(el);
    if (!t) return;                                   // an unlabelled icon: nothing to name it by
    this.flush();
    var dis = R.isDisabled(el);
    var f = this.frame();
    // A list's chosen item (the DEP/ARR runways and procedures) carries a --selected class; the key stays
    // the bare name, so choosing it never rebuilds the button under the pilot's focus.
    var sel = R.classEnds(el, '--selected');
    this.add(el, { kind: 'button', clickable: !dis, disabled: dis,
                   text: t + (sel ? ', selected' : '') + (dis ? ', unavailable' : ''), key: 'button:' + t,
                   role: 'button', rowLabel: f.root ? '' : (f.lastLabel || R.firstLabel(f.el)) });
  };

  // A key whose label repeats on the page ("LOAD" on every sensor row) says which row; a field
  // name that repeats is numbered.
  R.disambiguate = function (els) {
    var count = {}, seen = {}, i, e;
    for (i = 0; i < els.length; i++) { e = els[i]; if (e.kind === 'button' || e.controlType) count[e.kind + '|' + e.text] = (count[e.kind + '|' + e.text] || 0) + 1; }
    for (i = 0; i < els.length; i++) {
      e = els[i];
      var k = e.kind + '|' + e.text;
      if (e.kind === 'button' && count[k] > 1 && e.rowLabel) { e.text = e.text + ', ' + e.rowLabel; if (e.key) e.key = e.key + ', ' + e.rowLabel; }
      else if (e.controlType && count[k] > 1) {
        seen[k] = (seen[k] || 0) + 1;
        if (seen[k] > 1) { e.text = e.text + ' ' + seen[k]; e.key = e.key + ':' + seen[k]; }
      }
      delete e.rowLabel;
      delete e.role;
      delete e.name;
    }
    // The window reconciles by key: a button key still shared (no row label to tell them apart) is numbered.
    var used = {};
    for (i = 0; i < els.length; i++) {
      e = els[i];
      if (e.kind !== 'button' || !e.key) continue;
      if (used[e.key]) { used[e.key]++; e.key = e.key + ':' + used[e.key]; } else used[e.key] = 1;
    }
    return els;
  };

  // ---------------------------------------------------------------------------------
  // collect
  // ---------------------------------------------------------------------------------

  // The page's sheets: the shown page field beside the page menu, its number, its total and the button
  // beside it that turns to the next sheet (wrapping); null when the pane shows none.
  R.pager = function (pane) {
    var host = pane.querySelector('.submenu-fms-host') || pane;
    var pag = host.querySelectorAll('.submenu-fms__pagination');
    for (var p = 0; p < pag.length; p++) {
      if (R.isHidden(pag[p])) continue;
      var total = parseInt(R.textOf(pag[p].querySelector('.submenu-fms__pagination-total-value')), 10);
      return { current: R.textOf(pag[p].querySelector('.paginator-field .mkp-input-value')),
               total: isNaN(total) ? 0 : total,
               button: pag[p].querySelector('.paginator-field__dsk-btn') };
    }
    return null;
  };

  R.collect = function (pane) {
    var w = new Walk(pane.querySelector('.fms-page-section.active') || pane);
    var side = R.sideOf(pane);
    var sp = R._sp[side];
    if (sp && sp.message) w.add(null, { kind: 'alert', live: 'assertive', text: String(sp.message), key: 'alert:message:' + R._spSeq[side] });

    // An open pop-up's lines carry tag 'popup' (its Close key 'popup-close'): the window shows only them.
    var modals = pane.querySelectorAll('.mfw-overlay-root .modal');
    for (var m = 0; m < modals.length; m++) {
      if (R.isHidden(modals[m])) continue;
      var from = w.els.length;
      var h3 = modals[m].querySelector('.modal__title h3') || modals[m].querySelector('.modal__title');
      if (h3) w.add(h3, { kind: 'heading', level: 2, text: R.textOf(h3) });
      var close = modals[m].querySelector('.modal__title .close-button');
      var closeAt = -1;
      if (close) { closeAt = w.els.length; w.button(close); }
      var body = modals[m].querySelector('.modal__body');
      if (body) { w.node(body); w.flush(); }
      for (var e = from; e < w.els.length; e++) w.els[e].tag = e === closeAt ? 'popup-close' : 'popup';
    }

    var host = pane.querySelector('.submenu-fms-host') || pane;
    var combo = host.querySelector('.submenu-fms .combo-box');
    if (combo) {
      var items = combo.querySelectorAll('.combo-box__item'), opts = [];
      for (var i = 0; i < items.length; i++) opts.push(R.textOf(items[i]));
      w.add(combo, { controlType: 'select', text: 'Page', value: R.textOf(combo.querySelector('.combo-box__selected')),
                     options: opts, key: 'choice:Page', role: 'page' });
    }
    var plan = host.querySelector('.submenu-fms .toggle-options');
    if (plan) {
      var c = R.readChoice(plan);
      w.add(plan, { controlType: 'select', text: 'Plan', value: c.value, options: c.options, key: 'choice:Plan', role: 'choice' });
    }
    var pager = R.pager(pane);
    if (pager && pager.total > 1) w.add(null, { kind: 'static', text: 'Page ' + pager.current + ' of ' + pager.total, key: 'pages' });

    w.node(w.section);
    w.flush();

    var footer = w.section.querySelector('.fms-page-footer');
    if (footer && !R.isHidden(footer)) {
      w.add(null, { kind: 'heading', level: 2, text: 'Page keys', key: 'heading:keys' });
      w.frames = [{ el: footer, lastLabel: '', root: true }];
      for (var k = 0; k < footer.childNodes.length; k++) w.node(footer.childNodes[k]);
      w.flush();
    }
    return R.disambiguate(w.els);
  };

  R.notFms = function (pane) {
    var shown = R.windowOf(pane) || 'another window';
    var w = new Walk(pane);
    w.add(null, { kind: 'alert', live: 'assertive', text: 'The pedestal display is showing ' + shown + ', not the FMS.', key: 'alert:notfms' });
    var items = pane.querySelectorAll('.m-button .dropdown-menu__item');
    for (var i = 0; i < items.length; i++) {
      if (R.textOf(items[i]) === 'FMS') { w.add(items[i], { kind: 'button', clickable: true, text: 'Show FMS', role: 'button' }); break; }
    }
    return { page: shown, els: R.disambiguate(w.els) };
  };

  R.scrape = function () {
    try {
      R._polls++;
      var pane = R.fmsPane(), page, els;
      R._prevRows = {};
      for (var k in R._latest) if (R._latest.hasOwnProperty(k)) R._prevRows[k] = R._latest[k].row;
      R._latest = {};
      if (pane) {
        page = R.textOf(pane.querySelector('.submenu-fms .combo-box__selected'));
        els = R.collect(pane);
      } else {
        var ps = R.panes();
        if (!ps.length) return JSON.stringify({ ok: false, error: 'no display pane' });
        var nf = R.notFms(ps[0]);
        page = nf.page; els = nf.els;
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

  // ---------------------------------------------------------------------------------
  // input
  // ---------------------------------------------------------------------------------

  R.fire = function (el, type, Ctor, x, y) {
    var ev, init = { bubbles: true, cancelable: true, view: window, clientX: x, clientY: y, button: 0,
                     buttons: type.indexOf('down') > 0 ? 1 : 0 };
    try { ev = new Ctor(type, init); }
    catch (e) { ev = document.createEvent('Event'); ev.initEvent(type, true, true); }
    el.dispatchEvent(ev);
  };
  // The pointer and mouse sequence the display's controls listen for, then ONE real click.
  R.click = function (el) {
    var r = el.getBoundingClientRect ? el.getBoundingClientRect() : { left: 0, top: 0, width: 0, height: 0 };
    var x = r.left + r.width / 2, y = r.top + r.height / 2;
    var P = window.PointerEvent || window.MouseEvent;
    R.fire(el, 'pointerdown', P, x, y);
    R.fire(el, 'mousedown', window.MouseEvent, x, y);
    R.fire(el, 'pointerup', P, x, y);
    R.fire(el, 'mouseup', window.MouseEvent, x, y);
    if (typeof el.click === 'function') el.click(); else R.fire(el, 'click', window.MouseEvent, x, y);
  };

  // What tells a reused node apart after the display shows other content in it: the page number, and
  // the values of the fields in the element's row (its table row, else a row-classed block, else its
  // parent). Never the row's plain text: fuel, ETA and distance figures there change all flight.
  R.rowText = function (el) {
    var n = el;
    while (n && n.nodeType === 1) {
      if (n.tagName === 'TR' || /(__|-)row(--|$|\s)/.test(n.className || '')) break;
      n = n.parentNode;
    }
    if (!n || n.nodeType !== 1) n = el.parentNode || el;
    var pane = R.fmsPane();
    var host = pane && (pane.querySelector('.submenu-fms-host') || pane);
    var pg = host && host.querySelector('.submenu-fms__pagination .paginator-field .mkp-input-value');
    var out = [pg ? R.textOf(pg) : ''];
    var vals = n.querySelectorAll ? n.querySelectorAll('.mkp-input-value') : [];
    for (var i = 0; i < vals.length; i++) out.push(R.textOf(vals[i]));
    if (vals.length === 0 && R.hasClass(el, 'mkp-input')) out.push(R.textOf(el));
    return out.join('|');
  };

  // Only an index the latest read gave, on an element still in the page, in a row showing what it
  // showed at that read AND at the read before it (the relay is one read behind, so the pilot sees
  // that one).
  R.target = function (idx) {
    var t = R._latest[idx];
    if (!t || !t.el) return t ? { refusal: 'not a control' } : { refusal: 'stale' };
    var el = R.stamped(idx);
    if (!el || el !== t.el) return { refusal: 'stale' };
    if (R.rowText(el) !== t.row) return { refusal: 'stale' };
    if (R._prevRows.hasOwnProperty(idx) && R._prevRows[idx] !== t.row) return { refusal: 'stale' };
    return { el: el, role: t.role };
  };

  R.clickElement = function (idx) {
    var t = R.target(idx);
    if (t.refusal) return t.refusal;
    if (t.role === 'static' || t.role === 'locked') return 'not a control';
    if (R.isDisabled(t.el)) return 'unavailable';
    try { R.click(t.el); R._lastSig = null; return 'ok'; } catch (e) { return 'failed'; }
  };

  R.pickItem = function (items, want, labelSel) {
    want = String(want).replace(/, unavailable$/, '').replace(/\s+/g, ' ').trim();
    for (var i = 0; i < items.length; i++) {
      var lab = R.textOf(labelSel ? (items[i].querySelector(labelSel) || items[i]) : items[i]);
      if (lab !== want) continue;
      if (R.isDisabled(items[i])) return 'unavailable';
      R.click(items[i]); R._lastSig = null; return 'ok';
    }
    return 'no such option';
  };

  R.setValue = function (idx, text) {
    var t = R.target(idx);
    if (t.refusal) return t.refusal;
    try {
      if (t.role === 'page') return R.pickItem(t.el.querySelectorAll('.combo-box__item'), text);
      if (t.role === 'choice') return R.pickItem(t.el.querySelectorAll('.toggle-options__item'), text, '.toggle-options__item-label');
      if (t.role === 'seg') return R.pickItem(t.el.querySelectorAll('.fms-seg-toggle'), text, '.fms-seg-toggle__label');
      if (t.role === 'locked') return 'unavailable';
      if (t.role !== 'field') return 'not a field';
      if (R.isDisabled(t.el)) return 'unavailable';
      var s = String(text).toUpperCase();
      if (!s) return 'empty';
      // Clear whatever the scratchpad holds, type the entry, then click the field: the FMS takes
      // the scratchpad into it, or refuses with a scratchpad message the next read speaks.
      var side = R.sideOf(R.fmsPane());
      R.pub('mkp_scratchpad_line_edit', { side: side, kind: 'clrLine' });
      for (var i = 0; i < s.length; i++) R.pub('mkp_scratchpad_line_edit', { side: side, kind: 'append', char: s.charAt(i) });
      R._spAwait[side] = true;
      R.click(t.el);
      R._lastSig = null;
      return 'sent';
    } catch (e) { return 'failed'; }
  };

  R.deleteValue = function (idx) {
    var t = R.target(idx);
    if (t.refusal) return t.refusal;
    if (t.role === 'locked') return 'unavailable';
    if (t.role !== 'field') return 'not a field';
    if (!R.hasClass(t.el, 'mkp-input--deletes')) return 'cannot delete';
    if (R.isDisabled(t.el)) return 'unavailable';
    try {
      var dside = R.sideOf(R.fmsPane());
      R.pub('mkp_scratchpad_delete_armed_' + dside, true);
      R._spAwait[dside] = true;
      R.click(t.el);
      R._lastSig = null;
      return 'sent';
    } catch (e) { return 'failed'; }
  };

  // The window's keypad keys (Global6000FmsKeys). A key with its page key shown at the foot of the
  // page (IDX, EXEC, CNCL, MSG) is pressed there; any other goes to the keypad of the seat the display
  // follows (data-mkp-mouse-side; measured 2026-12-13: only that keypad drives it). IDX is no keypad key.
  R.KEYS = { EXEC: 'exec', CNCL: 'cncl', DIR: '', DEP_ARR: '', ROUTE: '', FMS: '', MSG: 'msg', IDX: 'idx', PREV: '', NEXT: '' };
  R.KEYPAD_LESS = { IDX: 1 };
  R.pressKey = function (name) {
    name = String(name);
    if (!R.KEYS.hasOwnProperty(name)) return 'no such key';
    var pane = R.fmsPane() || R.panes()[0];
    try {
      var soft = R.KEYS[name];
      if (soft && pane) {
        var sec = pane.querySelector('.fms-page-section.active') || pane;
        var sk = sec.querySelector('.fms-page-footer__sk--' + soft);
        if (sk && !R.isHidden(sk) && !R.isDisabled(sk)) { R.click(sk); R._lastSig = null; return 'ok'; }
      }
      // NEXT and PREV on a page with sheets press the page-turn button beside the page number (measured
      // 2026-12-16 on aircraft 1.0.3: the keypad's NEXT no longer turns FPLN SETUP). It cycles forward and
      // wraps, so PREV is the rest of the way round.
      if ((name === 'NEXT' || name === 'PREV') && pane) {
        var pager = R.pager(pane);
        if (pager && pager.total > 1 && pager.button && !R.isDisabled(pager.button)) {
          var turns = name === 'NEXT' ? 1 : pager.total - 1;
          for (var t = 0; t < turns; t++) R.click(pager.button);
          R._lastSig = null;
          return 'ok';
        }
      }
      if (R.KEYPAD_LESS[name]) return 'unavailable';
      if (!window.SimVar || typeof window.SimVar.SetSimVarValue !== 'function') return 'failed';
      window.SimVar.SetSimVarValue('H:Global_MKP_' + (R.sideOf(pane) === 'copilot' ? 2 : 1) + '_' + name, 'number', 0);
      R._lastSig = null;
      return 'ok';
    } catch (e) { return 'failed'; }
  };

  return R;
})();
