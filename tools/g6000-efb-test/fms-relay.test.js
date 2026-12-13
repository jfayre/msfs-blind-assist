'use strict';
// The FMS relay: BA's script in a Global view the CAS reader does not hold. It speaks the EFB
// readers' contract to BA's client and reaches the pedestal display's loader over the aircraft's
// synced bus (msfsba_du_hello / _req / _resp). One poll behind by design: each scrape returns the
// display's latest answer and asks for the next.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const RELAY = process.env.G6K_FMS_RELAY || path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-fms-agent.js');
const READER_V1 = '(function () { return { version: 1, scrape: function () { return "{}"; } }; })()';
const READER_V2 = '(function () { var R = { version: 2 }; return R; })()';

function setup(opts) {
  opts = opts || {};
  const dom = new JSDOM('<!DOCTYPE html><html><body></body></html>', { runScripts: 'outside-only' });
  const w = dom.window;
  let now = 1000000;
  w.Date.now = () => now;
  const pubs = [];
  const handlers = {};
  if (!opts.noBus) {
    w.document.body.eventBus = {
      getSubscriber() { return { on(topic) { return { handle(fn) { (handlers[topic] = handlers[topic] || []).push(fn); return { destroy() {} }; } }; } }; },
      getPublisher() { return { pub(topic, value) { pubs.push({ topic, value: JSON.parse(JSON.stringify(value)) }); } }; }
    };
  }
  w.__MSFSBA_G6000_FMS_READER_SRC = opts.reader || READER_V1;
  w.__MSFSBA_G6000_FMS_PACKAGE = opts.pkg || 'Current';
  const installed = w.eval(fs.readFileSync(RELAY, 'utf8'));
  const deliver = (topic, value) => (handlers[topic] || []).forEach(fn => fn(value));
  const hello = (uid, idx, reader) => deliver('msfsba_du_hello', { uid, idx, ver: 2, reader: reader === undefined ? 1 : reader, at: now });
  const reqs = () => pubs.filter(p => p.topic === 'msfsba_du_req').map(p => p.value);
  const lastReq = () => reqs().pop();
  const answer = (req, ok, result) => deliver('msfsba_du_resp', { uid: req.to, reqId: req.reqId, ok, result });
  const A = () => w.__MSFSBA_G6000_FMS;
  return { w, installed, deliver, hello, reqs, lastReq, answer, A, scrape: () => JSON.parse(A().scrape()), advance: ms => { now += ms; } };
}

const PAGE = JSON.stringify({ ok: true, page: 'INIT', elements: [{ idx: 3, text: 'AIRPORT', controlType: 'text', value: '', kind: '' }] });

test('the relay installs only in a view with a bus', () => {
  assert.strictEqual(setup().installed, 'MSFSBA_G6000_FMS_INSTALLED');
  assert.notStrictEqual(setup({ noBus: true }).installed, 'MSFSBA_G6000_FMS_INSTALLED');
});

test('scrapeReturnsTheLatestDisplayReply: one poll behind, the reply passed through whole', () => {
  const s = setup();
  s.hello('du-4', 4);
  const first = s.scrape();
  assert.strictEqual(first.ok, true);
  assert.strictEqual(first.elements[0].text, 'Reading the pedestal display.');
  const req = s.lastReq();
  assert.deepStrictEqual([req.to, req.op, req.arg.fn], ['du-4', 'call', 'scrape']);
  s.answer(req, true, PAGE);
  assert.strictEqual(s.A().scrape(), PAGE);
  assert.strictEqual(s.lastReq().arg.fn, 'scrape');
  assert.notStrictEqual(s.lastReq().reqId, req.reqId, 'the next read is asked for');
});

test('while a read is outstanding no second one is sent', () => {
  const s = setup();
  s.hello('du-4', 4);
  s.scrape();
  s.scrape();
  assert.strictEqual(s.reqs().filter(r => r.arg && r.arg.fn === 'scrape').length, 1);
  s.advance(3000);                                     // a read lost on the bus is asked again
  s.hello('du-4', 4);
  s.scrape();
  assert.strictEqual(s.reqs().filter(r => r.arg && r.arg.fn === 'scrape').length, 2);
});

test('installsTheReaderOnceAndAgainOnANewVersion', () => {
  const s = setup();
  s.hello('du-4', 4, null);
  s.scrape();
  s.scrape();
  const inst = s.reqs().filter(r => r.op === 'install');
  assert.strictEqual(inst.length, 1);
  assert.strictEqual(inst[0].to, 'du-4');
  assert.strictEqual(inst[0].arg.version, 1);
  assert.strictEqual(inst[0].arg.source, READER_V1);
  s.answer(inst[0], true, 1);
  s.hello('du-4', 4, 1);
  s.scrape();
  assert.strictEqual(s.reqs().filter(r => r.op === 'install').length, 1);

  const v2 = setup({ reader: READER_V2 });
  v2.hello('du-4', 4, 1);
  v2.scrape();
  const again = v2.reqs().filter(r => r.op === 'install');
  assert.strictEqual(again.length, 1);
  assert.strictEqual(again[0].arg.version, 2);
});

test('a display that lost its reader is sent it again', () => {
  const s = setup();
  s.hello('du-4', 4, 1);
  s.scrape();
  s.answer(s.lastReq(), false, 'no reader');
  s.scrape();
  assert.strictEqual(s.reqs().filter(r => r.op === 'install').length, 1);
});

test('pressIsRelayedToDisplayFourOnly', () => {
  const s = setup();
  [1, 2, 3, 4].forEach(i => s.hello('du-' + i, i));
  assert.strictEqual(s.A().clickElement(7), 'sent');
  let r = s.lastReq();
  assert.deepStrictEqual([r.to, r.op, r.arg.fn, r.arg.args], ['du-4', 'call', 'clickElement', [7]]);
  s.A().setValue(9, 'CYUL');
  r = s.lastReq();
  assert.deepStrictEqual([r.to, r.arg.fn, r.arg.args], ['du-4', 'setValue', [9, 'CYUL']]);
  s.A().deleteValue(9);
  assert.deepStrictEqual(s.lastReq().arg.args, [9]);
  assert.strictEqual(s.lastReq().arg.fn, 'deleteValue');
});

test('a keypad key is relayed to the display\'s reader', () => {
  const s = setup();
  s.hello('du-4', 4);
  assert.strictEqual(s.A().pressKey('EXEC'), 'sent');
  const r = s.lastReq();
  assert.deepStrictEqual([r.to, r.arg.fn, r.arg.args], ['du-4', 'pressKey', ['EXEC']]);
});

test('a press with no display answering is not sent', () => {
  const s = setup();
  assert.strictEqual(s.A().clickElement(7), 'no display');
  assert.strictEqual(s.reqs().length, 0);
});

test('a refused press is spoken on the next read, then dropped', () => {
  const s = setup();
  s.hello('du-4', 4);
  s.scrape();
  s.answer(s.lastReq(), true, PAGE);
  s.A().clickElement(3);
  s.answer(s.lastReq(), true, 'stale');
  const r = s.scrape();
  assert.strictEqual(r.elements[0].kind, 'alert');
  assert.strictEqual(r.elements[0].live, 'assertive');
  assert.strictEqual(r.elements[0].text, 'The display changed before the press. Nothing was pressed.');
  assert.strictEqual(r.elements[1].text, 'AIRPORT');
  s.advance(3500);
  s.hello('du-4', 4);
  s.answer(s.reqs().filter(q => q.arg && q.arg.fn === 'scrape').pop(), true, JSON.stringify({ ok: true, unchanged: true }));
  const later = s.scrape();
  assert.ok(later.unchanged || later.elements[0].kind !== 'alert');
});

test('a refusal over an unchanged page still reads the page under it', () => {
  const s = setup();
  s.hello('du-4', 4);
  s.scrape();
  s.answer(s.lastReq(), true, PAGE);
  s.scrape();
  s.A().setValue(3, 'X');
  s.answer(s.lastReq(), true, 'unavailable');
  s.answer(s.reqs().filter(q => q.arg && q.arg.fn === 'scrape').pop(), true, JSON.stringify({ ok: true, unchanged: true }));
  const r = s.scrape();
  assert.strictEqual(r.elements[0].text, 'That is unavailable.');
  assert.strictEqual(r.elements[1].text, 'AIRPORT');
});

test('an accepted press says nothing', () => {
  const s = setup();
  s.hello('du-4', 4);
  s.scrape();
  s.answer(s.lastReq(), true, PAGE);
  s.A().setValue(3, 'CYUL');
  s.answer(s.lastReq(), true, 'sent');
  assert.strictEqual(s.A().scrape(), PAGE);
});

test('noDisplayAnswerSaysWhy: missing, waiting for a restart, or silent', () => {
  const cases = [
    ['Missing', 'BA\'s display reader is not installed.'],
    ['Outdated', 'Restart the simulator to finish installing BA\'s display reader.'],
    ['Current', 'The pedestal display is not answering.']
  ];
  cases.forEach(([pkg, text]) => {
    const s = setup({ pkg });
    s.advance(6500);
    const r = s.scrape();
    assert.strictEqual(r.ok, true);
    assert.strictEqual(r.elements.length, 1);
    assert.strictEqual(r.elements[0].kind, 'alert');
    assert.strictEqual(r.elements[0].text, text, pkg);
  });
});

test('a display that answered and then went quiet is not answering, whatever the package', () => {
  const s = setup({ pkg: 'Outdated' });
  s.hello('du-4', 4);
  s.scrape();
  s.advance(6500);
  assert.strictEqual(s.scrape().elements[0].text, 'The pedestal display is not answering.');
});

test('other displays answering do not count as the pedestal display', () => {
  const s = setup({ pkg: 'Current' });
  s.advance(6500);
  [1, 2, 3].forEach(i => s.hello('du-' + i, i));
  assert.strictEqual(s.scrape().elements[0].text, 'The pedestal display is not answering.');
});

test('aNewDisplayUidReinstalls: a reloaded display gets the reader again', () => {
  const s = setup();
  s.hello('du-a', 4, null);
  s.scrape();
  s.answer(s.reqs().filter(r => r.op === 'install')[0], true, 1);
  s.hello('du-a', 4, 1);
  s.scrape();
  s.hello('du-b', 4, null);
  s.scrape();
  const inst = s.reqs().filter(r => r.op === 'install');
  assert.strictEqual(inst.length, 2);
  assert.strictEqual(inst[1].to, 'du-b');
});

test('a reply for an old display is not taken for the new one\'s', () => {
  const s = setup();
  s.hello('du-a', 4);
  s.scrape();
  const old = s.lastReq();
  s.hello('du-b', 4);
  s.answer(old, true, PAGE);
  const r = s.scrape();
  assert.strictEqual(r.elements[0].text, 'Reading the pedestal display.');
});
