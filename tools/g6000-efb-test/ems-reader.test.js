'use strict';
// BA's EMS reader (coherent-g6000-ems-reader.js): sent over the bus into EMS unit 1 by the display relay,
// it reads the EMS screen and presses its keys. The pages are fixtures/ems-pages.json, captured from the
// live EMS on aircraft 1.0.3 (2026-12-16). The EMS's power, startup and standby come from the instrument's
// own emsSystem, which the harness stubs.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const READER = process.env.G6K_EMS_READER || path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-ems-reader.js');
const PAGES = JSON.parse(fs.readFileSync(path.join(__dirname, 'fixtures', 'ems-pages.json'), 'utf8'));

function load(page, opts) {
  opts = opts || {};
  const dom = new JSDOM('<!DOCTYPE html><html><body><ini-g6000-ems><div id="Mainframe"><div id="Electricity">'
    + '<div class="ems-main-view">' + (PAGES[page] || '') + '</div></div></div></ini-g6000-ems></body></html>', { runScripts: 'outside-only' });
  const w = dom.window;
  const inst = w.document.querySelector('ini-g6000-ems');
  const events = [];
  let standby = !!opts.standby;
  inst.emsSystem = {
    index: opts.unit || 1,
    power: { on: opts.off ? false : true },
    startingUp: { get: () => !!opts.starting },
    standby: { get: () => standby }
  };
  // The EMS's own rule: a key in standby only wakes it.
  inst.onInteractionEvent = args => { if (standby) { standby = false; events.push('wake:' + args[0]); } else events.push(args[0]); };
  const R = w.eval(fs.readFileSync(READER, 'utf8'));
  return { w, R, events, scrape: () => JSON.parse(R.scrape()) };
}

const els = s => s.elements.map(e => ({ key: e.key, text: e.text, value: e.value, tag: e.tag || '' }));

test('the reader evaluates to an object with a version', () => {
  const s = load('test-p1');
  assert.strictEqual(typeof s.R, 'object');
  assert.strictEqual(s.R.version, 1);
});

test('TEST CONTROL page 1 reads its title, its six rows in order and the page', () => {
  const r = load('test-p1').scrape();
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.page, 'TEST CONTROL');
  assert.deepStrictEqual(els(r), [
    { key: 'title', text: 'TEST CONTROL', value: '', tag: '' },
    { key: 'row:1', text: 'FIRE TEST', value: 'OFF', tag: 'selected' },
    { key: 'row:2', text: 'STALL TEST', value: 'OFF', tag: '' },
    { key: 'row:3', text: 'AURAL WARNING TEST 1', value: 'OFF', tag: '' },
    { key: 'row:4', text: 'AURAL WARNING TEST 2', value: 'OFF', tag: '' },
    { key: 'row:5', text: 'LAMP TEST 1', value: 'OFF', tag: '' },
    { key: 'row:6', text: 'LAMP TEST 2', value: 'OFF', tag: '' },
    { key: 'pages', text: 'Page 1 of 2', value: '', tag: '' }
  ]);
});

test('a breaker row reads its name, bus and panel, its state as the value', () => {
  const r = load('sys-fire').scrape();
  const firex = r.elements.find(e => e.key === 'row:4');
  assert.strictEqual(firex.text, 'FIREX CH A, DC EMER, DCPC');
  assert.strictEqual(firex.value, 'IN');
  assert.strictEqual(r.elements.find(e => e.key === 'row:1').text, 'APU FIRE HANDLE, BATT');
  // A bus page has no bus column: name and panel only.
  const bus = load('bus-first').scrape();
  assert.strictEqual(bus.elements.find(e => e.key === 'row:1').text, 'A/T CTLR, CCBP');
  assert.strictEqual(bus.elements.find(e => e.key === 'row:3').text, 'AC BUS 1 FEED');
});

test('a selected breaker row is tagged selected', () => {
  const r = load('sys-fire-p2-sel1').scrape();
  assert.deepStrictEqual(els(r).find(e => e.key === 'row:1'), { key: 'row:1', text: 'R FIRE HANDLE, BATT', value: 'IN', tag: 'selected' });
});

test('an index page lists each side as a link on its own key; an empty right side has none', () => {
  const r = load('sys-index-p2').scrape();
  assert.deepStrictEqual(r.elements.filter(e => e.role === 'link').map(e => e.key + '=' + e.text), [
    'lsk:1=ICE', 'rsk:1=OMS', 'lsk:2=IND/RECORD', 'rsk:2=OXYGEN', 'lsk:3=LDG GEAR', 'rsk:3=THRUST REV',
    'lsk:4=LIGHTS', 'lsk:5=NAV', 'lsk:6=OIL'
  ]);
});

test('an empty status page reads its one line, and a one-page page has no page line', () => {
  const r = load('stat').scrape();
  assert.deepStrictEqual(els(r), [
    { key: 'title', text: 'CIRCUIT BREAKER – STATUS', value: '', tag: '' },
    { key: 'empty', text: 'NO CIRCUIT BREAKERS OUT', value: '', tag: '' }
  ]);
});

test('a message on the screen is read last', () => {
  const s = load('test-p1');
  s.w.document.querySelector('.ems-msg').textContent = 'TEST IN PROGRESS';
  const r = s.scrape();
  const last = r.elements[r.elements.length - 1];
  assert.deepStrictEqual([last.key, last.text], ['message', 'TEST IN PROGRESS']);
});

test('an unpowered EMS reads EMS off and refuses keys', () => {
  const s = load('test-p1', { off: true });
  assert.deepStrictEqual(els(s.scrape()), [{ key: 'state', text: 'EMS off', value: '', tag: '' }]);
  assert.strictEqual(s.R.pressKey('TEST'), 'off');
  assert.deepStrictEqual(s.events, []);
});

test('a starting EMS reads EMS starting and refuses keys', () => {
  const s = load('test-p1', { starting: true });
  assert.deepStrictEqual(els(s.scrape()), [{ key: 'state', text: 'EMS starting', value: '', tag: '' }]);
  assert.strictEqual(s.R.pressKey('TEST'), 'off');
});

test('pressKey sends Global_EMS_<unit>_<KEY> to the instrument', () => {
  const s = load('test-p1');
  assert.strictEqual(s.R.pressKey('RSK1'), 'ok');
  assert.strictEqual(s.R.pressKey('NEXT_PG'), 'ok');
  assert.deepStrictEqual(s.events, ['Global_EMS_1_RSK1', 'Global_EMS_1_NEXT_PG']);
  const fo = load('test-p1', { unit: 2 });
  fo.R.pressKey('STAT');
  assert.deepStrictEqual(fo.events, ['Global_EMS_2_STAT']);
});

// The EMS ignores the first key in standby (it only wakes): the reader sends it again so the press lands.
test('in standby pressKey sends the key twice', () => {
  const s = load('test-p1', { standby: true });
  assert.strictEqual(s.R.pressKey('TEST'), 'ok');
  assert.deepStrictEqual(s.events, ['wake:Global_EMS_1_TEST', 'Global_EMS_1_TEST']);
});

test('a key the EMS window does not offer is unavailable', () => {
  const s = load('test-p1');
  assert.strictEqual(s.R.pressKey('BRT_UP'), 'unavailable');
  assert.strictEqual(s.R.pressKey('FOO'), 'unavailable');
  assert.strictEqual(s.R.pressKey('LSK7'), 'unavailable');
  assert.deepStrictEqual(s.events, []);
});

test('an unchanged screen reads unchanged, and a press forces the next full read', () => {
  const s = load('test-p1');
  assert.ok(s.scrape().elements);
  assert.strictEqual(s.scrape().unchanged, true);
  s.R.pressKey('TEST');
  assert.ok(s.scrape().elements);
});

test('an element keeps its idx across reads', () => {
  const s = load('test-p1');
  const a = s.scrape().elements.map(e => e.key + '#' + e.idx);
  s.R.pressKey('TEST');
  const b = s.scrape().elements.map(e => e.key + '#' + e.idx);
  assert.deepStrictEqual(a, b);
});
