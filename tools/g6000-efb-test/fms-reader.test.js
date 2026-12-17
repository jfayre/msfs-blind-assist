'use strict';
// BA's FMS reader for the Global's pedestal display (display 4), sent to the display by BA's loader
// and run there. Fixtures: the display's own pane, captured live 2026-12-13 (capture-du.js).
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const READER = process.env.G6K_FMS_READER || path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-fms-reader.js');

function load(name, mutate) {
  const html = fs.readFileSync(path.join(__dirname, 'fixtures', 'fms-' + name + '.html'), 'utf8');
  const dom = new JSDOM(html, { runScripts: 'outside-only' });
  const w = dom.window;
  const d = w.document;
  if (mutate) mutate(d);

  const pubs = [];
  const handlers = {};
  d.body.eventBus = {
    getSubscriber() { return { on(topic) { return { handle(fn) { (handlers[topic] = handlers[topic] || []).push(fn); return { destroy() {} }; } }; } }; },
    getPublisher() { return { pub(topic, value) { pubs.push({ topic, value: JSON.parse(JSON.stringify(value)) }); } }; }
  };
  const clicks = [];
  d.addEventListener('click', e => clicks.push({ el: e.target, afterPubs: pubs.length }), true);

  const R = w.eval(fs.readFileSync(READER, 'utf8'));
  const scrape = () => JSON.parse(R.scrape());
  const deliver = (topic, value) => (handlers[topic] || []).forEach(fn => fn(value));
  const find = (els, text) => els.find(e => e.text === text);
  return { w, d, R, scrape, deliver, pubs, clicks, find };
}

const texts = els => els.map(e => e.text);

test('the reader reports its version and its functions', () => {
  const s = load('init');
  assert.strictEqual(s.R.version, 3);
  ['scrape', 'clickElement', 'setValue', 'deleteValue'].forEach(f => assert.strictEqual(typeof s.R[f], 'function'));
});

test('initPageReadsInOrder: the page menu, then the page from the top', () => {
  const s = load('init');
  const r = s.scrape();
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.page, 'INIT');
  const els = r.elements;
  assert.strictEqual(els[0].controlType, 'select');
  assert.strictEqual(els[0].text, 'Page');
  assert.strictEqual(els[0].value, 'INIT');
  assert.ok(els[0].options.indexOf('FPLN SETUP') >= 0);
  const t = texts(els);
  const st = t.indexOf('STATUS');
  assert.ok(st > 0, 'STATUS is read');
  assert.strictEqual(t[st + 1], 'UTC: 20:27');
  assert.strictEqual(t[st + 2], 'DATE: 13DEC26');
  const airport = s.find(els, 'AIRPORT');
  assert.ok(airport, 'the AIRPORT field is named by its row');
  assert.strictEqual(airport.controlType, 'text');
  assert.strictEqual(airport.value, '');
  assert.strictEqual(airport.disabled, false);
  // A label that names a field is not read again as a line of its own.
  assert.strictEqual(t.filter(x => x === 'AIRPORT').length, 1);
});

test('a position row reads as one line, and its LOAD key says which row', () => {
  const els = load('init').scrape().elements;
  const t = texts(els);
  assert.ok(t.indexOf('GNSS1: N45°28.04 W073°44.09') >= 0, t.join(' | '));
  assert.ok(t.indexOf('LOAD, GNSS1') >= 0);
  assert.strictEqual(t.indexOf('LOAD'), -1, 'a repeated key never reads alone');
  assert.ok(t.indexOf('MORE') >= 0, 'a key used once keeps its own name');
});

test('toggleReadsAsOneSelect: a YES/NO choice is one select, the selected item its value', () => {
  const els = load('init').scrape().elements;
  const inc = els.find(e => e.text === 'GNSS1 INCLUDE');
  assert.ok(inc, texts(els).join(' | '));
  assert.strictEqual(inc.controlType, 'select');
  assert.strictEqual(inc.value, 'YES');
  assert.deepStrictEqual(inc.options, ['YES', 'NO']);
  assert.strictEqual(texts(els).indexOf('YES'), -1, 'the items are never lines of their own');
});

test('a choice with a greyed item names it unavailable', () => {
  const els = load('fpln-setup').scrape().elements;
  const act = els.find(e => e.text === 'ACT');
  assert.ok(act && act.controlType === 'select', texts(els).join(' | '));
  assert.strictEqual(act.value, 'FPLN');
  assert.deepStrictEqual(act.options, ['FPLN', 'DEST2, unavailable', 'DEST3, unavailable', 'DEST4, unavailable']);
});

test('fields are named by their label, and a field with its own kind adds it', () => {
  const els = load('fpln-setup').scrape().elements;
  const t = texts(els);
  ['ORIG', 'DEST', 'CRZ ALT', 'ETD', 'ALTN', 'ALTN CRZ ALT', 'CLB WIND', 'CRZ WIND', 'CRZ ISA DEVIATION', 'DES WIND']
    .forEach(n => assert.ok(els.find(e => e.text === n && e.controlType === 'text'), n + ' in ' + t.join(' | ')));
});

test('a read-only field reads as a line with its value', () => {
  const t = texts(load('fpln-setup').scrape().elements);
  assert.ok(t.indexOf('SNSD FMS: 5675') >= 0, t.join(' | '));
});

test('a field showing its entry template reads as empty', () => {
  const etd = load('fpln-setup').scrape().elements.find(e => e.text === 'ETD');
  assert.strictEqual(etd.value, '');
});

test('the page menu and the plan choice lead, the page number only when there are pages', () => {
  const els = load('fpln-setup').scrape().elements;
  assert.strictEqual(els[0].text, 'Page');
  assert.strictEqual(els[0].value, 'FPLN SETUP');
  assert.strictEqual(els[1].text, 'Plan');
  assert.strictEqual(els[1].value, 'ACT');
  assert.deepStrictEqual(els[1].options, ['ACT', 'SEC']);
  assert.ok(!texts(els).some(x => /^Page \d+ of/.test(x)), 'one page: no page number');
});

function routeRows(d) {
  // The FPLN SETUP route as it reads with a plan: the empty row's fields enabled and filled, twice.
  const row = Array.prototype.find.call(d.querySelectorAll('.fpln-setup-page__row--viato'), r => r.querySelector('.fpln-setup-page__via-input'));
  const disc = row.querySelector('.fpln-setup-page__discontinuity-cell');
  disc.parentNode.removeChild(disc);
  const fill = (r, via, to) => {
    r.querySelectorAll('.mkp-input').forEach(i => i.classList.remove('mkp-input--disabled'));
    r.querySelector('.fpln-setup-page__via-input .mkp-input-value').textContent = via;
    r.querySelector('.fpln-setup-page__to-input .mkp-input-value').textContent = to;
  };
  fill(row, 'J500', 'YOW');
  const second = row.cloneNode(true);
  fill(second, 'DCT', 'YYZ');
  row.parentNode.insertBefore(second, row.nextSibling);
  const third = second.cloneNode(true);
  fill(third, '', '');
  third.querySelector('table').appendChild(disc);
  second.parentNode.insertBefore(third, second.nextSibling);
}

test('viaToFieldsAreNamedByLeg: each VIA and TO cell is a field named by its leg', () => {
  const els = load('fpln-setup', routeRows).scrape().elements;
  const f = n => els.find(e => e.text === n && e.controlType === 'text');
  assert.strictEqual(f('Leg 1 via').value, 'J500');
  assert.strictEqual(f('Leg 1 to').value, 'YOW');
  assert.strictEqual(f('Leg 2 via').value, 'DCT');
  assert.strictEqual(f('Leg 2 to').value, 'YYZ');
  assert.ok(f('Leg 3 via'));
});

test('a discontinuity reads as a line where it falls in the route', () => {
  const t = texts(load('fpln-setup', routeRows).scrape().elements);
  const i = t.indexOf('DISCONTINUITY');
  assert.ok(i > t.indexOf('Leg 3 to'), t.join(' | '));
});

test('footerKeysComeLast: "Page keys", then the shown keys only', () => {
  const els = load('init').scrape().elements;
  const h = els.findIndex(e => e.kind === 'heading' && e.text === 'Page keys');
  assert.ok(h > 0);
  assert.deepStrictEqual(texts(els.slice(h + 1)), ['DEFAULTS', 'IDX', 'MSG', 'FPLN SETUP']);
  els.slice(h + 1).forEach(e => assert.strictEqual(e.kind, 'button'));
});

test('the footer\'s own field reads under the page keys', () => {
  const els = load('fpln-setup').scrape().elements;
  const h = els.findIndex(e => e.text === 'Page keys');
  const after = texts(els.slice(h + 1));
  assert.ok(after.indexOf('COPY TO SEC') >= 0);
  assert.strictEqual(after.indexOf('ACTIVATE SEC'), -1, 'a hidden key is left out');
  assert.ok(after.indexOf('OFFSET: empty') >= 0 || els.slice(h + 1).some(e => e.text === 'OFFSET'), after.join(' | '));
});

test('indexPopupReadsFirst: the open INDEX leads, its greyed items unavailable', () => {
  const els = load('index-popup').scrape().elements;
  assert.strictEqual(els[0].kind, 'heading');
  assert.strictEqual(els[0].text, 'INDEX');
  const arr = els.find(e => e.text === 'ARRIVALS..., unavailable');
  assert.ok(arr, texts(els).join(' | '));
  assert.strictEqual(arr.kind, 'button');
  assert.strictEqual(arr.disabled, true);
  const near = els.find(e => e.text === 'NEAREST ARPTS...');
  assert.strictEqual(near.disabled, false);
  assert.ok(els.indexOf(near) < els.findIndex(e => e.text === 'Page'), 'the pop-up comes before the page');
});

test('a pop-up\'s unlabelled close key reads as Close', () => {
  const els = load('uplink-popup').scrape().elements;
  assert.strictEqual(els[0].text, 'FPLN UPLINK');
  const t = texts(els);
  assert.ok(t.indexOf('Close') > 0);
  assert.ok(t.indexOf('Pull latest OFP from SimBrief.com') < t.indexOf('SIMBRIEF'));
});

// The window shows only an open pop-up: each of its lines is tagged, its Close key apart, the page's never.
test('a pop-up\'s lines are tagged as the pop-up, its Close key as its close', () => {
  const els = load('uplink-popup').scrape().elements;
  const t = e => e.tag || '';
  const close = els.find(e => e.text === 'Close');
  assert.strictEqual(t(close), 'popup-close');
  ['FPLN UPLINK', 'Pull current EFB-staged route', 'MSFS EFB', 'SIMBRIEF'].forEach(x =>
    assert.strictEqual(t(els.find(e => e.text === x)), 'popup', x));
  const page = els.find(e => e.text === 'Page');
  assert.strictEqual(t(page), '');
  assert.ok(els.slice(els.indexOf(page)).every(e => t(e) === ''), 'nothing of the page is tagged');
});

test('a pop-up with no Close key has no line tagged as its close', () => {
  const els = load('index-popup').scrape().elements;
  assert.strictEqual(els[0].tag, 'popup');
  assert.ok(!els.some(e => e.tag === 'popup-close'));
});

test('a page with no pop-up has no tagged line', () => {
  assert.ok(load('init').scrape().elements.every(e => !e.tag));
});

test('disabledButtonIsNotClicked', () => {
  const s = load('index-popup');
  const arr = s.scrape().elements.find(e => e.text === 'ARRIVALS..., unavailable');
  assert.strictEqual(s.R.clickElement(arr.idx), 'unavailable');
  assert.strictEqual(s.clicks.length, 0);
});

test('a press clicks the element once', () => {
  const s = load('index-popup');
  const fix = s.scrape().elements.find(e => e.text === 'FIX...');
  assert.strictEqual(s.R.clickElement(fix.idx), 'ok');
  assert.strictEqual(s.clicks.length, 1);
  assert.strictEqual(s.clicks[0].el.textContent.trim(), 'FIX...');
});

test('staleIndexIsRefused: an index the latest read did not give is never pressed', () => {
  const s = load('index-popup');
  const fix = s.scrape().elements.find(e => e.text === 'FIX...');
  const modal = s.d.querySelector('.fms-index-modal');
  modal.parentNode.replaceChild(modal.cloneNode(true), modal);   // the display re-rendered
  assert.strictEqual(s.R.clickElement(fix.idx), 'stale');
  assert.strictEqual(s.clicks.length, 0);
});

test('an index from before a re-read of a page where the element went away is stale', () => {
  const s = load('index-popup');
  const fix = s.scrape().elements.find(e => e.text === 'FIX...');
  const modal = s.d.querySelector('.fms-index-modal');
  modal.parentNode.removeChild(modal);
  s.scrape();
  assert.strictEqual(s.R.clickElement(fix.idx), 'stale');
});

test('an unchanged page reads as unchanged, its indexes kept', () => {
  const s = load('init');
  const a = s.scrape();
  const b = s.scrape();
  assert.strictEqual(b.unchanged, true);
  const airport = a.elements.find(e => e.text === 'AIRPORT');
  assert.strictEqual(s.R.clickElement(airport.idx), 'ok');
});

test('entryClearsALeftoverScratchpad: clear the line, type, then click the field', () => {
  const s = load('init');
  s.deliver('mkp_scratchpad_display_pilot', { text: 'ABC', armed: false, message: null, line: 'ABC' });
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'sent');
  assert.deepStrictEqual(s.pubs.map(p => p.value), [
    { side: 'pilot', kind: 'clrLine' },
    { side: 'pilot', kind: 'append', char: 'C' },
    { side: 'pilot', kind: 'append', char: 'Y' },
    { side: 'pilot', kind: 'append', char: 'U' },
    { side: 'pilot', kind: 'append', char: 'L' }
  ]);
  s.pubs.forEach(p => assert.strictEqual(p.topic, 'mkp_scratchpad_line_edit'));
  assert.strictEqual(s.clicks.length, 1);
  assert.strictEqual(s.clicks[0].afterPubs, 5, 'the click comes after the typing');
  assert.ok(s.clicks[0].el.closest('.mkp-input'));
});

test('typing goes to the side the display\'s clicks count for', () => {
  const s = load('init', d => d.querySelector('.mfw-pane').setAttribute('data-mkp-mouse-side', 'copilot'));
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  s.R.setValue(airport.idx, 'KJFK');
  s.pubs.forEach(p => assert.strictEqual(p.value.side, 'copilot'));
});

test('a read-only or greyed field takes no entry', () => {
  const s = load('fpln-setup', routeRows);
  const els = s.scrape().elements;
  const snsd = els.find(e => e.text === 'SNSD FMS: 5675');
  assert.strictEqual(s.R.setValue(snsd.idx, '1'), 'unavailable');
  assert.strictEqual(s.pubs.length, 0);
});

test('refusedEntrySpeaksTheMessage: the FMS\'s refusal leads the next read, the field unchanged', () => {
  const s = load('init');
  s.scrape();
  s.deliver('mkp_scratchpad_display_pilot', { text: 'CYUX', armed: false, message: 'NOT IN DATA BASE', line: 'NOT IN DATA BASE' });
  const els = s.scrape().elements;
  assert.strictEqual(els[0].kind, 'alert');
  assert.strictEqual(els[0].live, 'assertive');
  assert.strictEqual(els[0].text, 'NOT IN DATA BASE');
  assert.strictEqual(els.find(e => e.text === 'AIRPORT').value, '');
  s.deliver('mkp_scratchpad_display_pilot', { text: '', armed: false, message: null, line: '' });
  assert.notStrictEqual(s.scrape().elements[0].kind, 'alert');
});

// The final review's I1: the window speaks an alert once per key, so a second refusal with the same words
// (two bad waypoints in a row, no clear in between) must come with a new key, or it is never heard.
// A full read every time (a repeat read of an unchanged page answers `unchanged`).
const fullRead = s => { s.R._lastSig = null; return s.scrape().elements; };

// DEP PERF's choices are segment toggles (.fms-seg-toggle, the selected one --active), not
// .toggle-options; their names sit in header rows the reader cannot place, so each group is named
// from its own class (captured live 2026-12-13 with a SimBrief plan loaded).
test('DEP PERF segment toggles read as named choices', () => {
  const s = load('dep-perf-popup');
  const els = s.scrape().elements;
  const sel = name => els.find(e => e.controlType === 'select' && e.text === name);
  const want = {
    'RWY CONDITION': ['DRY', ['DRY', 'WET']],
    'SLATS/FLAPS': ['OUT/6', ['OUT/0', 'OUT/6', 'OUT/16']],
    'THRUST REV': ['2', ['0', '1', '2']],
    'ENG BLEED': ['OPEN+PACKS', ['CLOSED', 'OPEN+PACKS', 'CAI', 'WCAI']],
    'OVERSPEED': ['OFF', ['OFF', 'ON']],
    'APU': ['OFF', ['OFF', 'ON']],
    'THRUST MODE': ['NORM', ['NORM', 'FLEX']]
  };
  for (const name of Object.keys(want)) {
    const e = sel(name);
    assert.ok(e, name + ' is a choice');
    assert.strictEqual(e.value, want[name][0], name);
    assert.deepStrictEqual(JSON.parse(JSON.stringify(e.options)), want[name][1], name);
  }
  assert.ok(!els.some(e => e.kind === 'static' && /^DRY WET$|CLOSED OPEN\+PACKS/.test(e.text)), 'no bare segment text');
});

// A newer reader installed over an older one (a BA update) finds the older reader's stamps on the
// display's nodes: it must number its own, never take two nodes for one index.
test('stamps an earlier reader left are not this reader\'s', () => {
  const s = load('init', d => {
    const nodes = d.querySelectorAll('.mkp-input, .fms-soft-key, .fms-page-footer__sk');
    nodes.forEach(n => n.setAttribute('data-g6k-fms-idx', '3'));
  });
  const els = s.scrape().elements;
  const airport = els.find(e => e.text === 'AIRPORT');
  const ids = els.map(e => e.idx);
  assert.strictEqual(new Set(ids).size, ids.length, 'every index is unique');
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'sent');
});

// The DEP/ARR pop-up (CYWG, plan active, captured 2026-12-13): runways and procedures are buttons, and
// the chosen one is marked by its row's --selected class (list-item--active is only the highlight).
// The label says so; the key stays the bare name, so choosing one never rebuilds the button (FPD-5).
test('the departures pop-up says which runway is chosen', () => {
  const s = load('departures-popup');
  const els = s.scrape().elements;
  assert.strictEqual(els[0].text, 'DEPARTURES - CYWG ACT FPLN');
  const rw13 = els.find(e => e.kind === 'button' && /^RW13/.test(e.text));
  const rw18 = els.find(e => e.kind === 'button' && /^RW18/.test(e.text));
  assert.strictEqual(rw13.text, 'RW13, selected');
  assert.strictEqual(rw18.text, 'RW18');
  assert.strictEqual(rw13.key, 'button:RW13');
  assert.ok(els.some(e => e.kind === 'button' && e.text === 'GRZLY5'), 'the highlight alone is not a choice');
});

// The window reconciles controls by key: the repeated LOAD keys of INIT's sensor rows need one each.
test('repeated buttons have keys of their own', () => {
  const s = load('init');
  const keys = s.scrape().elements.filter(e => e.kind === 'button').map(e => e.key);
  assert.strictEqual(new Set(keys).size, keys.length);
  assert.ok(keys.includes('button:LOAD, GNSS1'));
});

test('choosing a segment presses it', () => {
  const s = load('dep-perf-popup');
  const rc = s.scrape().elements.find(e => e.text === 'RWY CONDITION' && e.controlType === 'select');
  assert.strictEqual(s.R.setValue(rc.idx, 'WET'), 'ok');
  assert.strictEqual(s.clicks.length, 1);
  assert.strictEqual(s.clicks[0].el.closest('.fms-seg-toggle').textContent.trim(), 'WET');
  assert.strictEqual(s.R.setValue(rc.idx, 'SLUSH'), 'no such option');
});

// The loaded plan's second page (SimBrief, CYWG-CYYZ in SEC): legs number on from page 1, one via and
// one to per leg, and the next empty leg is the pair to type an airway and fix in.
test('the plan\'s second page continues the leg numbers', () => {
  const s = load('fpln-sec-page2');
  const els = s.scrape().elements;
  const f = t => els.find(e => e.text === t);
  assert.strictEqual(f('Leg 5 to').value, 'AGLIN');
  assert.strictEqual(f('Leg 7 via').value, 'OTNIK.BOXUM7');
  assert.strictEqual(f('Leg 8 via').controlType, 'text');
  assert.strictEqual(f('Leg 8 via').value, '');
  assert.ok(els.some(e => e.text === 'Page 2 of 2'));
});

test('a second identical refusal after another entry is a new alert', () => {
  const s = load('init');
  const refuse = () => s.deliver('mkp_scratchpad_display_pilot', { text: 'CYUX', armed: false, message: 'NOT IN DATA BASE', line: '' });
  let airport = fullRead(s).find(e => e.text === 'AIRPORT');
  s.R.setValue(airport.idx, 'cyux');
  refuse();
  const first = fullRead(s)[0];
  assert.strictEqual(first.text, 'NOT IN DATA BASE');
  assert.strictEqual(fullRead(s)[0].key, first.key, 'the same message, re-read, keeps its key');
  airport = fullRead(s).find(e => e.text === 'AIRPORT');
  s.R.setValue(airport.idx, 'cyuz');
  refuse();
  const second = fullRead(s)[0];
  assert.strictEqual(second.text, 'NOT IN DATA BASE');
  assert.notStrictEqual(second.key, first.key);
});

test('a message still showing from before an entry the FMS accepts is not a new alert', () => {
  const s = load('init');
  s.deliver('mkp_scratchpad_display_pilot', { text: '', armed: false, message: 'NOT IN DATA BASE', line: '' });
  const first = fullRead(s)[0];
  const airport = fullRead(s).find(e => e.text === 'AIRPORT');
  s.R.setValue(airport.idx, 'cyul');
  assert.strictEqual(fullRead(s)[0].key, first.key);
});

// The final review's I2: a row the display reuses for other content (a page turn of the route lines)
// keeps its node and its stamp; a press on it must still be refused, never land on the other leg.
const pageNumber = s => s.d.querySelector('.submenu-fms-host .paginator-field .mkp-input-value') ||
  s.d.querySelector('.paginator-field .mkp-input-value');
const fieldEl = (s, idx) => s.R.stamped(idx);

test('a field after a page turn that reused its node is stale', () => {
  const s = load('init');
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  pageNumber(s).textContent = '2';
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'stale');
  assert.strictEqual(s.clicks.length, 0);
});

test('a field whose value changed between the last two reads is stale, and fine after the next', () => {
  const s = load('init');
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  const v = fieldEl(s, airport.idx).querySelector('.mkp-input-value');
  v.textContent = 'KJFK';
  s.scrape();   // the relay is one read behind: the window still shows the read before this one
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'stale');
  s.scrape();
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'sent');
});

test('a live figure changing beside a field never refuses its press', () => {
  const s = load('init');
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  const el = fieldEl(s, airport.idx);
  const row = el.closest('tr') || el.parentNode;
  row.appendChild(s.d.createTextNode(' 5674 KG'));
  s.scrape();
  row.appendChild(s.d.createTextNode(' 5673 KG'));
  assert.strictEqual(s.R.setValue(airport.idx, 'cyul'), 'sent');
});

test('the other side\'s message is not this display\'s', () => {
  const s = load('init');
  s.deliver('mkp_scratchpad_display_copilot', { text: '', armed: false, message: 'INVALID ENTRY', line: '' });
  assert.notStrictEqual(s.scrape().elements[0].kind, 'alert');
});

test('delete arms the side\'s delete, then clicks the field', () => {
  const s = load('init');
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  assert.strictEqual(s.R.deleteValue(airport.idx), 'sent');
  assert.deepStrictEqual(s.pubs.map(p => [p.topic, p.value]), [['mkp_scratchpad_delete_armed_pilot', true]]);
  assert.strictEqual(s.clicks.length, 1);
});

test('a field the FMS cannot delete is refused', () => {
  // Every field shown on this capture deletes; the INIT AIRPORT field stands in for one that does not.
  const s = load('init', d => {
    const td = Array.prototype.find.call(d.querySelectorAll('td'), x => x.textContent.trim() === 'AIRPORT');
    td.parentNode.querySelector('.mkp-input').classList.remove('mkp-input--deletes');
  });
  const airport = s.scrape().elements.find(e => e.text === 'AIRPORT');
  assert.strictEqual(s.R.deleteValue(airport.idx), 'cannot delete');
  assert.strictEqual(s.pubs.length, 0);
});

test('a page picked from the page menu clicks its item', () => {
  const s = load('init');
  const page = s.scrape().elements[0];
  assert.strictEqual(s.R.setValue(page.idx, 'FPLN SETUP'), 'ok');
  assert.strictEqual(s.clicks.length, 1);
  assert.strictEqual(s.clicks[0].el.textContent.trim(), 'FPLN SETUP');
  assert.strictEqual(s.R.setValue(page.idx, 'NOWHERE'), 'no such option');
});

test('a choice is set by clicking its item, never a greyed one', () => {
  const s = load('fpln-setup');
  const els = s.scrape().elements;
  const act = els.find(e => e.text === 'ACT');
  assert.strictEqual(s.R.setValue(act.idx, 'DEST2'), 'unavailable');
  assert.strictEqual(s.R.setValue(act.idx, 'DEST2, unavailable'), 'unavailable');
  const inc = load('init');
  const g = inc.scrape().elements.find(e => e.text === 'GNSS1 INCLUDE');
  assert.strictEqual(inc.R.setValue(g.idx, 'NO'), 'ok');
  assert.strictEqual(inc.clicks[0].el.textContent.trim(), 'NO');
});

test('notFmsOffersShowFms: the pane on another window says so and offers the FMS', () => {
  const s = load('init', d => {
    d.querySelector('.m-button .list-item--active').classList.remove('list-item--active');
    d.querySelectorAll('.m-button .dropdown-menu__item')[0].classList.add('list-item--active');
  });
  const r = s.scrape();
  assert.strictEqual(r.page, 'MAP');
  assert.strictEqual(r.elements.length, 2);
  assert.strictEqual(r.elements[0].kind, 'alert');
  assert.strictEqual(r.elements[0].text, 'The pedestal display is showing MAP, not the FMS.');
  assert.strictEqual(r.elements[1].text, 'Show FMS');
  assert.strictEqual(s.R.clickElement(r.elements[1].idx), 'ok');
  assert.strictEqual(s.clicks[0].el.textContent.trim(), 'FMS');
});

test('of two panes, the one showing the FMS is read', () => {
  const s = load('init', d => {
    const pane = d.querySelector('.mfw-pane');
    const other = pane.cloneNode(true);
    other.setAttribute('data-area', 'display-area-2');
    other.querySelector('.m-button .list-item--active').classList.remove('list-item--active');
    other.querySelectorAll('.m-button .dropdown-menu__item')[0].classList.add('list-item--active');
    other.querySelector('.fms-page-section.active .fms-init-page__utc .fms-init-page__value').textContent = '99:99';
    pane.parentNode.insertBefore(other, pane);
  });
  const t = texts(s.scrape().elements);
  assert.ok(t.indexOf('UTC: 20:27') >= 0, t.join(' | '));
  assert.strictEqual(t.indexOf('UTC: 99:99'), -1);
});

function withSimVar(s) {
  const events = [];
  s.w.SimVar = { SetSimVarValue(name, unit, value) { events.push(name); return { then() {} }; } };
  return events;
}

test('a page key shown on the display is pressed there', () => {
  const s = load('init');
  const events = withSimVar(s);
  s.scrape();
  assert.strictEqual(s.R.pressKey('IDX'), 'ok');
  assert.strictEqual(s.clicks.length, 1);
  assert.ok(s.clicks[0].el.closest('.fms-page-footer__sk--idx'));
  assert.deepStrictEqual(events, []);
});

test('a keypad key goes to the keypad of the seat the display follows', () => {
  const s = load('init');
  const events = withSimVar(s);
  assert.strictEqual(s.R.pressKey('DEP_ARR'), 'ok');
  assert.strictEqual(s.R.pressKey('NEXT'), 'ok');
  assert.deepStrictEqual(events, ['H:Global_MKP_1_DEP_ARR', 'H:Global_MKP_1_NEXT']);
  const fo = load('init', d => d.querySelector('.mfw-pane').setAttribute('data-mkp-mouse-side', 'copilot'));
  const foEvents = withSimVar(fo);
  fo.R.pressKey('ROUTE');
  assert.deepStrictEqual(foEvents, ['H:Global_MKP_2_ROUTE']);
});

// Measured 2026-12-16 on aircraft 1.0.3: the keypad's NEXT (H:Global_MKP_1_NEXT or _2_) no longer turns
// FPLN SETUP's pages. Every page with sheets registers its turning on the button beside the page number.
function pagerClicks(s) {
  const btn = s.d.querySelectorAll('.submenu-fms__pagination')[0].querySelector('.paginator-field__dsk-btn');
  return s.clicks.filter(c => c.el === btn || btn.contains(c.el)).length;
}

test('NEXT on a page with sheets presses the page-turn button, never the keypad', () => {
  const s = load('dep-perf-popup');
  const events = withSimVar(s);
  assert.strictEqual(s.R.pressKey('NEXT'), 'ok');
  assert.strictEqual(pagerClicks(s), 1);
  assert.deepStrictEqual(events, []);
});

// The button cycles forward and wraps: PREV is the rest of the way round.
test('PREV turns back by cycling the rest of the way round', () => {
  const three = load('dep-perf-popup', d => {
    d.querySelectorAll('.submenu-fms__pagination')[0].querySelector('.submenu-fms__pagination-total-value').textContent = '3';
  });
  withSimVar(three);
  assert.strictEqual(three.R.pressKey('PREV'), 'ok');
  assert.strictEqual(pagerClicks(three), 2);
  const two = load('dep-perf-popup');
  withSimVar(two);
  two.R.pressKey('PREV');
  assert.strictEqual(pagerClicks(two), 1);
});

test('EXEC with its page key hidden uses the keypad', () => {
  const s = load('init');
  const events = withSimVar(s);
  assert.strictEqual(s.R.pressKey('EXEC'), 'ok');
  assert.deepStrictEqual(events, ['H:Global_MKP_1_EXEC']);
  assert.strictEqual(s.clicks.length, 0);
});

test('IDX with no page key shown is unavailable, and an unknown key is refused', () => {
  const s = load('init', d => d.querySelector('.fms-page-footer__sk--idx').classList.add('fms-page-footer__sk--hidden'));
  const events = withSimVar(s);
  assert.strictEqual(s.R.pressKey('IDX'), 'unavailable');
  assert.strictEqual(s.R.pressKey('ENGINE_START'), 'no such key');
  assert.deepStrictEqual(events, []);
});

test('no display pane at all answers not ok', () => {
  const s = load('init', d => { const p = d.querySelector('.mfw-pane'); p.parentNode.removeChild(p); });
  const r = s.scrape();
  assert.strictEqual(r.ok, false);
});
