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

  // Text of an element in the page's own case, hidden descendants left out. Never innerText: it
  // applies CSS text-transform, and the EFB's stylesheet uppercases many captions ("TIRE WEAR"),
  // which a screen reader spells letter by letter.
  A.txt = function (el) {
    if (!el) return '';
    return A.visibleText(el).replace(/\s+/g, ' ').trim();
  };
  // Inline pieces join without a space ("23.7 <small>T</small>" stays "23.7 T" from its own
  // whitespace); block pieces get one, so "<div>Planned</div><div>Loaded</div>" never reads "PlannedLoaded".
  A.INLINE = { SPAN: 1, SMALL: 1, B: 1, I: 1, STRONG: 1, EM: 1, SUB: 1, SUP: 1, A: 1, LABEL: 1 };
  A.visibleText = function (el) {
    var s = '';
    for (var i = 0; i < el.childNodes.length; i++) {
      var n = el.childNodes[i];
      if (n.nodeType === 3) s += n.textContent;
      else if (n.nodeType === 1 && !A.isHidden(n)) {
        var gap = A.INLINE[n.tagName] ? '' : ' ';
        s += gap + A.visibleText(n) + gap;
      }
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

  // A control's own name, its parts joined: the EFB builds a button from several spans ("Call crew"
  // + "Chime the cabin"), and innerText runs inline spans together ("Call crewChime the cabin").
  A.partsText = function (el) {
    var parts = [];
    for (var i = 0; i < el.children.length; i++) {
      var c = el.children[i];
      if (A.isHidden(c)) continue;
      var t = A.txt(c);
      if (t) parts.push(t);
    }
    var own = A.ownText(el);
    if (own) parts.unshift(own);
    return parts.length > 1 ? parts.join(', ') : A.txt(el);
  };

  // Buttons drawn as icons, named by their class. A pushback button is named by its class even
  // when it has text ("STOP"), so the four read as one group.
  A.ICON_NAMES = [
    ['btn-left', 'Pushback left'], ['btn-stop', 'Pushback stop'], ['btn-right', 'Pushback right'],
    ['btn-down', 'Pushback straight back'], ['btn--back', 'Back'], ['btn--hamburger', 'Menu'],
    ['btn-trigger', 'Notifications'], ['btn-zoom-in', 'Zoom in'], ['btn-zoom-out', 'Zoom out'],
    ['btn-follow-plane', 'Follow aircraft'], ['btn-dark-theme', 'Dark theme']
  ];
  A.iconName = function (el) {
    for (var i = 0; i < A.ICON_NAMES.length; i++) if (A.hasClass(el, A.ICON_NAMES[i][0])) return A.ICON_NAMES[i][1];
    return '';
  };

  // A button with no text and no known icon: its most specific "btn-..." class, in words, so it
  // is never an unnamed "button" ("btn-clear-all" -> "Clear all").
  A.GENERIC_BTN = { 'btn-primary': 1, 'btn-secondary': 1, 'btn-square-1': 1, 'btn--nostyle': 1, 'btn-action': 1 };
  A.classDerivedName = function (el) {
    var cls = (el.getAttribute('class') || '').split(/\s+/);
    for (var i = cls.length - 1; i >= 0; i--) {
      var c = cls[i];
      if (!/^btn-{1,2}[a-z]/.test(c) || A.GENERIC_BTN[c] || /^btn--gradient/.test(c)) continue;
      var w = c.replace(/^btn-+/, '').replace(/-/g, ' ');
      return w.charAt(0).toUpperCase() + w.slice(1);
    }
    return '';
  };

  // The label element a slider is named by: its row's caption just before it (a setting-item's
  // <h3>, a throttle option's label). Claimed, so the caption is not read again on its own.
  A.CLAIM = 'data-g6k-efb-label';
  // A sibling holding a control is never the caption: the seat editor's slider follows a field
  // with a "Reset" button, and must not be called "Reset".
  A.rangeLabelEl = function (input) {
    for (var p = input.previousElementSibling; p; p = p.previousElementSibling) {
      if (A.isHidden(p)) continue;
      if (p.querySelector('button, input, select, textarea') || /^(BUTTON|INPUT|SELECT|TEXTAREA)$/.test(p.tagName)) return null;
      if (A.txt(p)) return p;
    }
    return null;
  };
  // "Global Deadzone 5%" -> "Global Deadzone": the value is the slider's own, read as its value.
  A.stripValue = function (s) { return s.replace(/\s+-?[0-9][0-9.,]*\s*%?$/, ''); };
  A.CONTROL_SELECTOR = 'button, input, select, textarea, .dropdown, .switch-button';
  // The label of a field's own wrapper: <div.input-field><label.input-field__label/><input/></div>,
  // the label with no "for". Only a label in the SAME wrapper, never a neighbour's.
  A.wrapperLabel = function (input) {
    var w = input.parentElement;
    if (!w || !A.hasClass(w, 'input-field')) return null;
    var l = w.querySelector('.input-field__label');
    return l && !A.isHidden(l) ? l : null;
  };
  A.markClaims = function (root) {
    var old = root.querySelectorAll('[' + A.CLAIM + ']');
    for (var i = 0; i < old.length; i++) old[i].removeAttribute(A.CLAIM);
    var ranges = root.querySelectorAll('input[type=range]');
    for (var r = 0; r < ranges.length; r++) {
      var l = A.rangeLabelEl(ranges[r]);
      if (l) l.setAttribute(A.CLAIM, '1');
    }
    var fields = root.querySelectorAll('.input-field > input');
    for (var f = 0; f < fields.length; f++) {
      var fl = A.wrapperLabel(fields[f]);
      if (fl) fl.setAttribute(A.CLAIM, '1');
    }
  };

  A.isTab = function (el) {
    return A.hasClass(el, 'tab-item') || A.hasClass(el, 'tab-btn') || A.hasClass(el, 'cabin-scene') ||
           A.hasClass(el, 'multi-options__opt') || A.hasClass(el, 'wx-icao') ||
           (el.tagName === 'BUTTON' && A.hasClass(el, 'btn-secondary-variant'));
  };
  // The weather card's airport selectors show an ICAO once one is set; before that a placeholder
  // ("ORIG", "_ _ _ _"), read as the selector's role.
  A.WX_ROLES = [['wx-origin', 'Origin'], ['wx-destination', 'Destination'], ['wx-alternate', 'Alternate']];
  A.tabName = function (el) {
    if (A.hasClass(el, 'wx-icao')) {
      var t = A.txt(el), role = '';
      for (var i = 0; i < A.WX_ROLES.length; i++) if (A.hasClass(el, A.WX_ROLES[i][0])) role = A.WX_ROLES[i][1];
      if (/^[A-Z0-9]{3,4}$/.test(t) && t !== 'ORIG' && t !== 'DEST') return role ? role + ' ' + t : t;
      return role ? role + ' (not set)' : t;
    }
    var part = el.querySelector('.tab-item__label, .cabin-scene__label, .multi-options__opt-label');
    return A.txt(part || el);
  };
  A.tabSelected = function (el) {
    if (A.hasClass(el, 'wx-icao')) return A.hasClass(el, 'wx-icao--active');
    if (A.hasClass(el, 'multi-options__opt')) {
      var l = el.querySelector('.multi-options__opt-label');
      return !!l && A.hasClass(l, 'active');
    }
    return A.hasClass(el, 'active');
  };

  // An on/off switch: <div.switch-button><label/><input type=checkbox/><div.__track/></div>.
  // Its input is visually hidden, so the generic walk never reaches it. The switch itself is
  // stamped: a press goes to its track (Task 5).
  A.block('switch',
    function (el) { return A.hasClass(el, 'switch-button'); },
    function (el, els) {
      var lab = el.querySelector('.switch-button__label');
      var inp = el.querySelector('input[type=checkbox]');
      if (!inp) return;
      els.push(A.el(el, { controlType: 'checkbox', text: lab ? A.txt(lab) : A.classDerivedName(el),
        value: inp.checked ? 'true' : 'false', disabled: A.isDisabled(inp) }));
    });

  // A toggle button (Ground Services): its state is only its highlight, the "active" class. Its
  // label holds that state, so it carries a stable key and asks the shell to speak the change.
  A.block('toggle',
    function (el) { return el.tagName === 'BUTTON' && A.hasClass(el, 'toggle-btn'); },
    function (el, els) {
      var name = A.txt(el);
      els.push(A.el(el, { kind: 'button', clickable: true, disabled: A.isDisabled(el),
        text: name + ': ' + (A.hasClass(el, 'active') ? 'on' : 'off'),
        key: 'toggle:' + name, announceChange: true }));
    });

  // Tabs and one-of-several choices (page tabs, chart tabs, cabin scenes, time acceleration,
  // throttle options). " (selected)" marks the active one; the shell strips it when keying.
  A.block('tab',
    function (el) { return A.isTab(el); },
    function (el, els) {
      var name = A.tabName(el);
      if (!name) return;
      els.push(A.el(el, { kind: 'tab', clickable: true, disabled: A.isDisabled(el),
        text: name + (A.tabSelected(el) ? ' (selected)' : '') }));
    });

  A.block('icon button',
    function (el) { return el.tagName === 'BUTTON' && !!A.iconName(el); },
    function (el, els) {
      els.push(A.el(el, { kind: 'button', clickable: true, disabled: A.isDisabled(el), text: A.iconName(el) }));
    });

  // A Maintenance card's title and its status button ("Normal", "Alert": only the visible one).
  // One heading, so a pilot can jump card to card and hear each one's state.
  A.block('maintenance header',
    function (el) { return A.hasClass(el, 'maintenance-card__header'); },
    function (el, els) {
      var title = A.txt(el.querySelector('.header-title'));
      var status = '';
      var bs = el.querySelectorAll('.header-button');
      for (var i = 0; i < bs.length; i++) if (!A.isHidden(bs[i])) { status = A.txt(bs[i]); break; }
      if (title) els.push(A.el(el, { kind: 'heading', level: 2, text: title + (status ? ': ' + status : '') }));
    });

  // A Weight & Balance row: <div.section-row> label (+unit), Planned field, Loaded field. The
  // header row (Planned / Loaded) is left out: each field carries its column in its name.
  // A row whose label is generic ("Amount") is named by its section ("Fuel").
  A.rowName = function (row) {
    var nameEl = row.querySelector('.section-row__label-name') || row.querySelector('.section-row__label');
    var name = A.txt(nameEl);
    if (!name || name === 'Amount') {
      var sec = row.parentElement;
      while (sec && !A.hasClass(sec, 'wb-section')) sec = sec.parentElement;
      var head = sec ? sec.querySelector('.wb-section__header') : null;
      if (head) name = A.txt(head);
    }
    return name;
  };
  A.block('weight and balance row',
    function (el) { return A.hasClass(el, 'section-row'); },
    function (el, els) {
      if (A.hasClass(el, 'section-row--header')) return;
      var name = A.rowName(el);
      if (!name) return;
      var unit = A.txt(el.querySelector('.section-row__label-unit'));
      var cols = [['planned', el.querySelector('.section-row__planned input')],
                  ['loaded', el.querySelector('.section-row__loaded input')]];
      for (var i = 0; i < cols.length; i++) {
        var inp = cols[i][1];
        if (!inp || A.isHidden(inp)) continue;
        var label = name + ' ' + cols[i][0];
        var val = String(inp.value == null ? '' : inp.value);
        if (inp.readOnly || inp.hasAttribute('readonly')) {
          els.push(A.el(inp, { kind: 'static', key: 'field:' + label,
            text: label + ': ' + val + (unit ? ' ' + unit : '') }));
          continue;
        }
        var max = inp.getAttribute('max');
        els.push(A.el(inp, { controlType: 'text', key: 'field:' + label, value: val, disabled: A.isDisabled(inp),
          text: label + (max ? ' (max ' + max + (unit ? ' ' + unit : '') + ')' : '') }));
      }
    });

  // A drop-down: <div.dropdown-field><label/><div.dropdown><button.dropdown__trigger>
  // <span.dropdown-label>value</span></button><ul.dropdown__content> option buttons </ul>.
  // The option list is in the DOM even while closed (hidden), so it is read without opening.
  A.dropdownOptions = function (dd) {
    var items = dd.querySelectorAll('.dropdown-item');
    var opts = [];
    for (var i = 0; i < items.length; i++) { var t = A.textOf(items[i]); if (t) opts.push(t); }
    return opts;
  };
  // Text of a node whatever its visibility: a closed list's options are hidden but real.
  A.textOf = function (el) { return el ? String(el.textContent || '').replace(/\s+/g, ' ').trim() : ''; };
  A.block('dropdown',
    function (el) { return A.hasClass(el, 'dropdown-field'); },
    function (el, els) {
      var dd = el.querySelector('.dropdown');
      if (!dd) return;
      var name = A.txt(el.querySelector('.dropdown-field__label'));
      var value = A.txt(dd.querySelector('.dropdown-label'));
      var trig = dd.querySelector('.dropdown__trigger');
      if (!name) return;                            // never a select named by nothing
      els.push(A.el(dd, { controlType: 'select', text: name, value: value,
        options: A.dropdownOptions(dd), disabled: !!trig && A.isDisabled(trig) }));
    });

  // A small group of text holding a value and no control ("Tire Wear" "0" "%", "ZFW" "23.7" "T"),
  // read as ONE line, name first: "Tire Wear: 0 %". Without it a value is three lines, and the
  // number reads alone, cut from its name.
  // Scale marks drawn along a gauge (.lav-gauge__markers, .oil-markers): each a label ("ALMOST
  // EMPTY", "MIN") and sometimes a value ("5.75 qt"). They say where the scale is marked, never the
  // gauge's state, so they read as their own line and are never joined to the reading: "Water Tank:
  // ALMOST EMPTY 28.6/28.6 gal" told a pilot a full tank was almost empty.
  // A gauge's pieces sit in adjacent spans with no space between them ("6.0/6.0" + "qt"); joined
  // with one space each, as they are seen.
  A.spacedText = function (el) {
    if (!el) return '';
    var parts = [];
    (function walk(n) {
      for (var i = 0; i < n.childNodes.length; i++) {
        var c = n.childNodes[i];
        if (c.nodeType === 3) { var t = c.textContent.replace(/\s+/g, ' ').trim(); if (t) parts.push(t); }
        else if (c.nodeType === 1 && !A.isHidden(c)) walk(c);
      }
    })(el);
    return parts.join(' ');
  };
  A.marksLine = function (markers) {
    var ms = markers.children, out = [];
    for (var i = 0; i < ms.length; i++) {
      if (A.isHidden(ms[i])) continue;
      var label = A.txt(ms[i].querySelector('.marker-label'));
      var value = A.spacedText(ms[i].querySelector('.marker-vertical__header-value'));
      var one = label + (label && value ? ' ' : '') + value;
      if (one) out.push(one);
    }
    return out.length ? 'Scale marks: ' + out.join(', ') : '';
  };
  A.block('scale marks',
    function (el) { return A.hasClass(el, 'lav-gauge__markers') || A.hasClass(el, 'oil-markers'); },
    function (el, els) { var t = A.marksLine(el); if (t) els.push(A.el(el, { kind: 'static', text: t })); });

  // A level gauge: <div.lav-gauge><title/><markers/><row><indicator/><values/></row></div>. Its
  // reading is the title and the values; its marks follow as their own line.
  A.block('level gauge',
    function (el) { return A.hasClass(el, 'lav-gauge'); },
    function (el, els) {
      var title = A.txt(el.querySelector('.lav-gauge__title'));
      var vals = A.spacedText(el.querySelector('.lav-gauge__values'));
      if (title || vals) els.push(A.el(el, { kind: 'static', text: title && vals ? title + ': ' + vals : (title || vals) }));
      var mk = el.querySelector('.lav-gauge__markers');
      if (mk && !A.isHidden(mk)) { var t = A.marksLine(mk); if (t) els.push(A.el(mk, { kind: 'static', text: t })); }
    });

  // A throttle axis (Throttle Calibration): "ENG 1" and its lever position, then the calibrated
  // detents, each with where it sits on the axis (its style's bottom, 0-100 %).
  A.block('throttle axis',
    function (el) { return A.hasClass(el, 'throttle-axis') && !!el.querySelector('.throttle-axis__heading'); },
    function (el, els) {
      var head = el.querySelector('.throttle-axis__heading');
      var name = A.txt(head.querySelector('span')), pos = A.txt(head.querySelector('strong'));
      if (name || pos) els.push(A.el(head, { kind: 'static', text: name && pos ? name + ': ' + pos : (name || pos) }));
      var ds = el.querySelectorAll('.throttle-axis__detent'), out = [];
      for (var i = 0; i < ds.length; i++) {
        if (A.isHidden(ds[i])) continue;
        var dn = A.txt(ds[i]);
        var at = parseFloat(ds[i].style && ds[i].style.bottom);
        if (dn) out.push(dn + (isNaN(at) ? '' : ' ' + Math.round(at) + '%'));
      }
      if (out.length) els.push(A.el(el, { kind: 'static', text: (name ? name + ' ' : '') + 'detents: ' + out.join(', ') }));
    });

  A.VALUE_PARTS_MAX = 6;
  A.VALUE_CHARS_MAX = 60;
  A.valueParts = function (el) {
    if (el.querySelector('button, input, select, textarea, a, .header-title')) return null;
    // Nor a group holding something another block reads as a control (the weather card's airport
    // tabs are plain divs whose placeholder "_ _ _ _" would pass for a value).
    if (A.isTab(el) || el.querySelector('.wx-icao, .tab-item, .tab-btn, .cabin-scene, .multi-options__opt, .switch-button, .toggle-btn')) return null;
    var parts = [];
    var stop = false;
    (function collect(n) {
      for (var i = 0; i < n.childNodes.length && !stop; i++) {
        var c = n.childNodes[i];
        if (c.nodeType === 3) {
          var t = c.textContent.replace(/\s+/g, ' ').trim();
          if (t) parts.push({ text: t, inline: n !== el && !!A.INLINE[n.tagName] && n.parentNode !== el ? true : false, node: n });
        } else if (c.nodeType === 1 && !A.isHidden(c)) {
          collect(c);
        }
        if (parts.length > A.VALUE_PARTS_MAX) stop = true;
      }
    })(el);
    if (stop || parts.length < 2) return null;
    var all = '';
    var hasValue = false;
    for (var p = 0; p < parts.length; p++) {
      all += parts[p].text + ' ';
      if (/[0-9]/.test(parts[p].text) || /^[-_ ]+$/.test(parts[p].text)) hasValue = true;
    }
    // A pair the page itself marks as caption and value ("Since last inspection" / "Normal") is a
    // value line even with no number in it.
    if (!hasValue && el.querySelector('[class*="__label"]') && el.querySelector('[class*="__value"]')) hasValue = true;
    if (!hasValue || all.length > A.VALUE_CHARS_MAX) return null;
    return parts;
  };
  A.valueLine = function (parts) {
    var first = parts[0].text;
    var rest = [];
    for (var i = 1; i < parts.length; i++) rest.push(parts[i].text);
    // A name first ("Tire Wear", "ZFW") is followed by a colon; a line that starts with its value
    // ("5.75 qt MIN") is read as it stands.
    if (/[A-Za-z]/.test(first) && !/^[0-9\-]/.test(first)) return first + ': ' + rest.join(' ');
    return first + ' ' + rest.join(' ');
  };
  // Several pairs side by side ("Winds ----", "Ceilling ----", "Visibility ----") are several
  // lines; pairs under one shared caption ("Engine Hours" over "ENG 1 0.4", "ENG 2 0.9") are one.
  A.firstTextChild = function (el) {
    for (var i = 0; i < el.children.length; i++) {
      var c = el.children[i];
      if (!A.isHidden(c) && A.txt(c)) return c;
    }
    return null;
  };
  // A group opening with a caption (text that is not itself a pair): "Engine Hours" over its pairs.
  A.captionFirst = function (el) {
    var first = A.firstTextChild(el);
    return !!first && !(first.children.length > 0 && A.valueParts(first)) && !/[0-9]/.test(A.txt(first));
  };
  A.isPairList = function (el) {
    var pairs = 0;
    for (var i = 0; i < el.children.length; i++) {
      var c = el.children[i];
      if (A.isHidden(c) || !A.txt(c)) continue;
      if (c.children.length > 0 && A.valueParts(c)) pairs++;
    }
    return pairs >= 2 && !A.captionFirst(el);
  };
  // The pairs may sit under a wrapper (the dashboard's weather card), so look all the way down,
  // except below a caption, which names everything under it.
  A.holdsPairList = function (el) {
    if (A.captionFirst(el)) return false;
    if (A.isPairList(el)) return true;
    for (var i = 0; i < el.children.length; i++) if (A.holdsPairList(el.children[i])) return true;
    return false;
  };
  A.block('value group',
    function (el) {
      return el.children.length > 0 && !el.ownerSVGElement && String(el.tagName).toLowerCase() !== 'svg' &&
             !!A.valueParts(el) && !A.holdsPairList(el);
    },
    function (el, els) { els.push(A.el(el, { kind: 'static', text: A.valueLine(A.valueParts(el)) })); });

  // SysView: each system page is one SVG diagram. Its text is drawn as separate <text> pieces;
  // the general value-line rule would join neighbours that are not a pair ("P" + "CTR 1"), so the
  // diagram is read by its own structure: tank name: quantity, a pump by its label, an engine by
  // its name: flow, readouts in name/value pairs, enclosure labels as headings. The legend
  // (FLOWING, PRESSURISED...) names colours, which the reader cannot carry, so it is left out.
  A.svgText = function (el) { return A.textOf(el); };
  A.svgFirst = function (g, cls) { return A.svgText(g.querySelector('.' + cls)); };
  A.svgWalk = function (n, els) {
    for (var i = 0; i < n.children.length; i++) {
      var c = n.children[i];
      if (A.isHidden(c)) continue;
      var tag = String(c.tagName).toLowerCase();
      if (A.hasClass(c, 'sv-tank')) {
        var tn = A.svgFirst(c, 'sv-tank__name'), tq = A.svgFirst(c, 'sv-tank__qty');
        if (tn) els.push(A.el(c, { kind: 'static', text: tn + (tq ? ': ' + tq : '') }));
      } else if (A.hasClass(c, 'sv-pump')) {
        var pl = A.svgFirst(c, 'sv-fuel-label');
        if (pl) els.push(A.el(c, { kind: 'static', text: pl + ' pump' }));
      } else if (A.hasClass(c, 'sv-engine')) {
        var en = A.svgFirst(c, 'sv-engine__name'), ef = A.svgFirst(c, 'sv-engine__flow');
        if (en || ef) els.push(A.el(c, { kind: 'static', text: en && ef ? en + ': ' + ef : (en || ef) }));
      } else if (A.hasClass(c, 'sv-enclosure__label')) {
        if (A.svgText(c)) els.push(A.el(c, { kind: 'heading', level: 3, text: A.svgText(c) }));
      } else if (A.hasClass(c, 'sv-fuel-readout')) {
        // A readout name, then its value as the next readout ("TOTAL", "13517 LB").
        var nx = c.nextElementSibling;
        if (nx && A.hasClass(nx, 'sv-fuel-readout') && !A.isHidden(nx)) {
          els.push(A.el(c, { kind: 'static', text: A.svgText(c) + ': ' + A.svgText(nx) }));
          i++;
        } else if (A.svgText(c)) {
          els.push(A.el(c, { kind: 'static', text: A.svgText(c) }));
        }
      } else if (tag === 'text') {
        if (A.svgText(c)) els.push(A.el(c, { kind: 'static', text: A.svgText(c) }));
      } else {
        A.svgWalk(c, els);
      }
    }
  };
  A.block('system diagram',
    function (el) { return String(el.tagName).toLowerCase() === 'svg' && A.hasClass(el, 'sv-diagram'); },
    function (el, els) { A.svgWalk(el, els); });
  A.block('system legend', function (el) { return A.hasClass(el, 'sv-legend'); }, function () {});

  // ---------------------------------------------------------------------------------
  // generic rules
  // ---------------------------------------------------------------------------------

  // A card's title (.header-title), a page title (.page-settings__header) or a real heading.
  A.headingLevel = function (el) {
    if (A.hasClass(el, 'page-settings__header')) return 1;
    if (A.hasClass(el, 'header-title') || A.hasClass(el, 'wb-section__header')) return 2;
    var m = /^H([1-4])$/.exec(el.tagName);
    return m ? Number(m[1]) : 0;
  };

  A.isControl = function (el) {
    var t = el.tagName;
    return t === 'BUTTON' || t === 'INPUT' || t === 'SELECT' || t === 'TEXTAREA' ||
           (t === 'A' && A.hasClass(el, 'clickable-anchor'));
  };

  // A text field's own name: its <label for>, the label of its own .input-field wrapper, its
  // aria-label or placeholder. Nothing else: a name guessed from nearby text could be a
  // neighbour's, and a pilot would type into the wrong field.
  A.fieldName = function (el) {
    var id = el.getAttribute('id');
    if (id) {
      var lab = document.querySelector('label[for="' + id + '"]');
      if (lab && A.txt(lab)) return A.txt(lab);
    }
    var own = A.wrapperLabel(el);
    if (own && A.txt(own)) return A.txt(own);
    return (el.getAttribute('aria-label') || el.getAttribute('placeholder') || '').replace(/\s+/g, ' ').trim();
  };

  A.controlFor = function (el) {
    var t = el.tagName;
    if (t === 'INPUT') {
      var type = (el.getAttribute('type') || 'text').toLowerCase();
      if (type === 'checkbox') return A.el(el, { controlType: 'checkbox', value: el.checked ? 'true' : 'false', disabled: A.isDisabled(el) });
      if (type === 'range') {
        var rl = A.rangeLabelEl(el);
        return A.el(el, { controlType: 'range', value: String(el.value), text: rl ? A.stripValue(A.txt(rl)) : '',
          min: Number(el.getAttribute('min') || 0), max: Number(el.getAttribute('max') || 100),
          step: Number(el.getAttribute('step') || 1), disabled: A.isDisabled(el) });
      }
      return A.el(el, { controlType: 'text', text: A.fieldName(el), value: String(el.value == null ? '' : el.value), disabled: A.isDisabled(el) });
    }
    if (t === 'TEXTAREA') return A.el(el, { controlType: 'text', value: String(el.value || ''), disabled: A.isDisabled(el) });
    if (t === 'SELECT') {
      var opts = [];
      for (var i = 0; i < el.options.length; i++) opts.push(A.txt(el.options[i]) || el.options[i].text);
      var sel = el.selectedIndex >= 0 ? opts[el.selectedIndex] : '';
      return A.el(el, { controlType: 'select', value: sel, options: opts, disabled: A.isDisabled(el) });
    }
    if (t === 'A') return A.el(el, { kind: 'link', text: A.txt(el), clickable: true });
    return A.el(el, { kind: 'button', text: A.partsText(el) || A.classDerivedName(el), clickable: true, disabled: A.isDisabled(el) });
  };

  A.BOTTOM_BAR_HEADING = 'EFB controls';

  // The EFB's modal containers: confirmations (.popup), planner and settings overlays
  // (.popup-overlay), the mount adjuster and the pause-at-ToD overlay. Each is in the DOM all the
  // time, hidden until shown.
  A.isDialog = function (el) {
    return A.hasClass(el, 'popup') || A.hasClass(el, 'popup-overlay') ||
           A.hasClass(el, 'efb-position-adjusment-popup') || A.hasClass(el, 'paused-overlay');
  };
  A.openDialogs = function () {
    var all = A.root().querySelectorAll('.popup, .popup-overlay, .efb-position-adjusment-popup, .paused-overlay');
    var out = [];
    for (var i = 0; i < all.length; i++) {
      var el = all[i], shown = !A.isHidden(el);
      for (var p = el.parentElement; shown && p && p !== A.root(); p = p.parentElement) if (A.isHidden(p)) shown = false;
      if (shown) out.push(el);
    }
    return out;
  };
  A.dialogParts = function (dlg) {
    var t = dlg.querySelector('.popup-title, h2');
    var b = dlg.querySelector('.popup__body, .popup-body, [class*="__message"], p');
    if (t && A.isHidden(t)) t = null;
    if (b && A.isHidden(b)) b = null;
    // A body holding controls (Alternates Planning, departure time, the failure dialog) is a
    // form: it is walked like any page, never folded into the alert, or its fields would vanish.
    if (b && b.querySelector(A.CONTROL_SELECTOR)) b = null;
    return { titleEl: t, bodyEl: b, title: A.txt(t), body: A.txt(b) };
  };

  // The page shown: the visible .page element's class names it, in the dashboard buttons' words.
  A.PAGE_NAMES = [['page-dashboard', 'Dashboard'], ['page-flight-plan', 'Flight Ops'],
    ['page-ground-services', 'Ground Ops'], ['page-sys-view', 'SysView'], ['page-settings', 'Settings'],
    ['page-throttle-calibration', 'Throttle Calibration'], ['page-charts', 'Charts']];

  A.collect = function () {
    var els = [];
    A._idx = 0;

    // Every scrape restamps from 1 in DOM order; a node no longer walked would keep an old number
    // that collides with a live one, so drop every old stamp first.
    var stale = A.root().querySelectorAll('[' + A.ATTR + ']');
    for (var s = 0; s < stale.length; s++) stale[s].removeAttribute(A.ATTR);
    A.markClaims(A.root());

    // An open dialog is read first, as one alert (title: message), then its buttons. The main
    // walk skips it, so its title is read once.
    var dialogs = A.openDialogs();
    for (var d = 0; d < dialogs.length; d++) {
      var dlg = dialogs[d];
      var parts = A.dialogParts(dlg);
      var msg = parts.title + (parts.title && parts.body ? ': ' : '') + parts.body;
      if (msg) els.push(A.el(dlg, { kind: 'alert', live: 'assertive', text: msg }));
      if (parts.titleEl) parts.titleEl.setAttribute(A.CLAIM, '1');
      if (parts.bodyEl) parts.bodyEl.setAttribute(A.CLAIM, '1');
      for (var dc = 0; dc < dlg.children.length; dc++) walk(dlg.children[dc]);
    }

    var bottomBar = null;
    function walkBody(el) {
      if (A.isDialog(el)) return;                   // read above, when open
      // The bottom bar (brightness, power, time acceleration, panel states) is read after the
      // page's own content, under its own heading: it is the same on every page.
      if (A.hasClass(el, 'efb-settings-menu')) { bottomBar = el; return; }
      if (A.runBlocks(el, els)) return;
      if (A.isControl(el)) {
        var c = A.controlFor(el);
        // A slider or text field with no name is left out: an unnamed control is worse than none.
        if ((c.controlType === 'range' || c.controlType === 'text') && !c.text) return;
        if (c.text || c.value || c.controlType) els.push(c);
        return;                                     // never descend into a control
      }
      // A caption a control already speaks as its name is not read again on its own.
      if (el.hasAttribute(A.CLAIM)) return;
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
    if (bottomBar) {
      els.push(A.el(null, { kind: 'heading', level: 2, text: A.BOTTOM_BAR_HEADING }));
      for (var bc = 0; bc < bottomBar.children.length; bc++) walk(bottomBar.children[bc]);
    }

    // A powered-off or still-loading EFB renders nothing visible: say so rather than show an
    // empty list a pilot would take for a page with nothing on it.
    if (!els.length) els.push(A.el(null, { kind: 'static', text: A.OFF_TEXT }));
    return els;
  };

  A.currentPage = function () {
    var pages = A.root().querySelectorAll('.page');
    for (var i = 0; i < pages.length; i++) {
      if (A.isHidden(pages[i])) continue;
      for (var n = 0; n < A.PAGE_NAMES.length; n++) if (A.hasClass(pages[i], A.PAGE_NAMES[n][0])) return A.PAGE_NAMES[n][1];
    }
    return '';
  };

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

  A.fire = function (el, type, Ctor, extra) {
    var ev, init = { bubbles: true, cancelable: true, view: window };
    if (extra) for (var k in extra) if (extra.hasOwnProperty(k)) init[k] = extra[k];
    try { ev = new Ctor(type, init); }
    catch (e) { ev = document.createEvent('Event'); ev.initEvent(type, true, true); }
    el.dispatchEvent(ev);
  };

  // The full press: the pointer/mouse sequence React builds its events on, then el.click(), a
  // real click React's onClick handles exactly ONCE. Never a synthetic 'click' as well: that ran
  // the MD-11 EFB's handlers twice (MD11-13).
  A.click = function (el) {
    A.fire(el, 'pointerdown', window.PointerEvent || window.MouseEvent);
    A.fire(el, 'mousedown', window.MouseEvent);
    A.fire(el, 'pointerup', window.PointerEvent || window.MouseEvent);
    A.fire(el, 'mouseup', window.MouseEvent);
    if (typeof el.click === 'function') el.click();
    else A.fire(el, 'click', window.MouseEvent);
  };

  // A greyed-out control: the attribute, or the EFB's own "disabled" class. Never pressed: the
  // EFB's lock stands (spec, Non-goals), and the shell is told the press failed.
  A.isDisabled = function (el) {
    return !!el.disabled || A.hasClass(el, 'disabled') || el.getAttribute('aria-disabled') === 'true';
  };

  // What a press lands on: a one-of-several option through its label (the radio inside is
  // hidden), anything else itself.
  A.pressTarget = function (el) {
    if (A.hasClass(el, 'multi-options__opt')) return el.querySelector('.multi-options__opt-label') || el;
    return el;
  };

  A.clickElement = function (idx) {
    var el = A.find(idx);
    if (!el) return false;                          // stale: the page re-rendered since the read
    var t = A.pressTarget(el);
    if (A.isDisabled(el) || A.isDisabled(t)) return false;
    try { A.click(t); A._dirty = true; return true; } catch (e) { return false; }
  };

  A.setNative = function (el, text) {
    var proto = el.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement.prototype : window.HTMLInputElement.prototype;
    var desc = Object.getOwnPropertyDescriptor(proto, 'value');
    if (desc && desc.set) desc.set.call(el, text); else el.value = text;
  };

  A.setValue = function (idx, text, done) {
    var el = A.find(idx);
    if (!el) return false;
    text = String(text);
    try {
      // A switch: stamped on its wrapper; pressed through its track, only when it must change.
      if (A.hasClass(el, 'switch-button')) {
        var cb = el.querySelector('input[type=checkbox]');
        if (!cb || cb.disabled) return false;
        if (cb.checked === (text.toLowerCase() === 'true')) return true;
        var track = el.querySelector('.switch-button__track') || cb;
        A.click(track); A._dirty = true; return true;
      }

      // A drop-down: the option must be one the list holds; open the menu, then press it.
      if (A.hasClass(el, 'dropdown')) {
        var want = text.replace(/\s+/g, ' ').trim();
        var trig = el.querySelector('.dropdown__trigger');
        if (!trig || A.isDisabled(trig)) return false;
        var has = false, items = el.querySelectorAll('.dropdown-item');
        for (var i = 0; i < items.length; i++) if (A.textOf(items[i]) === want) has = true;
        if (!has) return false;
        A.click(trig);
        items = el.querySelectorAll('.dropdown-item');     // re-read: opening may re-render the list
        for (var j = 0; j < items.length; j++) {
          if (A.textOf(items[j]) !== want) continue;
          if (A.isDisabled(items[j])) return false;
          A.click(items[j]); A._dirty = true; return true;
        }
        return false;
      }

      if (el.tagName === 'INPUT' && (el.type === 'checkbox' || el.type === 'radio')) {
        if (el.checked === (text.toLowerCase() === 'true')) return true;
        return A.clickElement(idx);
      }

      if (el.tagName !== 'INPUT' && el.tagName !== 'TEXTAREA') return false;
      // A greyed-out or read-only field (W&B's Loaded column) takes no input.
      if (el.disabled || el.readOnly || el.hasAttribute('readonly')) return false;

      // React ignores a plain el.value = x; the prototype's native setter defeats its tracker, then
      // input + change tell it as typing would. The text goes exactly as the pilot typed it
      // ("1,200"): the EFB parses it, the reader never reformats.
      A.setNative(el, text);
      A.fire(el, 'input', window.Event);
      A.fire(el, 'change', window.Event);
      if (el.type !== 'range') {
        // Commit as the EFB's own keyboard does: Enter, then leave the field.
        var KE = window.KeyboardEvent || window.Event, key = { key: 'Enter', keyCode: 13, which: 13 };
        A.fire(el, 'keydown', KE, key);
        A.fire(el, 'keypress', KE, key);
        A.fire(el, 'keyup', KE, key);
        A.fire(el, 'blur', window.FocusEvent || window.Event);
        A.fire(el, 'focusout', window.FocusEvent || window.Event);   // React 17+ runs onBlur from focusout
      }
      A._dirty = true;
      return true;
    } catch (e) { return false; }
  };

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
