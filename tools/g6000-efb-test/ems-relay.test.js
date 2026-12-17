'use strict';
// The EMS relay: the same script as the FMS relay (coherent-g6000-fms-agent.js) builds a second relay,
// window.__MSFSBA_G6000_EMS, that reaches EMS unit 1's loader on its own topics (msfsba_ems_*) and sends
// it BA's EMS reader. The two never answer each other's hellos.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const RELAY = process.env.G6K_FMS_RELAY || path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-fms-agent.js');
const FMS_READER = '(function () { return { version: 3 }; })()';
const EMS_READER = '(function () { return { version: 1, ems: true }; })()';

function setup(opts) {
  opts = opts || {};
  const dom = new JSDOM('<!DOCTYPE html><html><body></body></html>', { runScripts: 'outside-only' });
  const w = dom.window;
  let now = 1000000;
  w.Date.now = () => now;
  const pubs = [];
  const handlers = {};
  w.document.body.eventBus = {
    getSubscriber() { return { on(topic) { return { handle(fn) { (handlers[topic] = handlers[topic] || []).push(fn); return { destroy() {} }; } }; } }; },
    getPublisher() { return { pub(topic, value) { pubs.push({ topic, value: JSON.parse(JSON.stringify(value)) }); } }; }
  };
  w.__MSFSBA_G6000_FMS_READER_SRC = FMS_READER;
  if (!opts.noEmsReader) w.__MSFSBA_G6000_EMS_READER_SRC = EMS_READER;
  w.__MSFSBA_G6000_FMS_PACKAGE = opts.pkg || 'Current';
  const installed = w.eval(fs.readFileSync(RELAY, 'utf8'));
  const deliver = (topic, value) => (handlers[topic] || []).forEach(fn => fn(value));
  const hello = (prefix, uid, idx, reader) => deliver(prefix + 'hello', { uid, idx, ver: 3, reader: reader === undefined ? null : reader, at: now });
  const reqs = prefix => pubs.filter(p => p.topic === prefix + 'req').map(p => p.value);
  const answer = (prefix, req, ok, result) => deliver(prefix + 'resp', { uid: req.to, reqId: req.reqId, ok, result });
  return { w, installed, hello, reqs, answer, E: () => w.__MSFSBA_G6000_EMS, F: () => w.__MSFSBA_G6000_FMS, advance: ms => { now += ms; } };
}

test('the script still answers with the FMS marker and builds both relays', () => {
  const s = setup();
  assert.strictEqual(s.installed, 'MSFSBA_G6000_FMS_INSTALLED');
  assert.ok(s.F() && typeof s.F().scrape === 'function');
  assert.ok(s.E() && typeof s.E().scrape === 'function');
  for (const m of ['scrape', 'clickElement', 'setValue', 'deleteValue', 'pressKey']) assert.strictEqual(typeof s.E()[m], 'function', m);
});

test('the EMS relay picks EMS 1 on its own topic', () => {
  const s = setup();
  s.hello('msfsba_du_', 'du-1', 1);                     // a display 1 is not an EMS
  s.E().scrape();
  assert.strictEqual(s.reqs('msfsba_ems_').length, 0);
  assert.strictEqual(s.reqs('msfsba_du_').length, 0);
  s.hello('msfsba_ems_', 'ems-2', 2);                    // the first officer's EMS is not unit 1
  s.E().scrape();
  assert.strictEqual(s.reqs('msfsba_ems_').length, 0);
  s.hello('msfsba_ems_', 'ems-1', 1);
  s.E().scrape();
  assert.ok(s.reqs('msfsba_ems_').every(r => r.to === 'ems-1'));
  assert.ok(s.reqs('msfsba_ems_').some(r => r.op === 'call' && r.arg.fn === 'scrape'));
});

test('the EMS relay installs the EMS reader', () => {
  const s = setup();
  s.hello('msfsba_ems_', 'ems-1', 1);
  s.E().scrape();
  const inst = s.reqs('msfsba_ems_').filter(r => r.op === 'install');
  assert.strictEqual(inst.length, 1);
  assert.deepStrictEqual(inst[0].arg, { version: 1, source: EMS_READER });
});

test('the FMS relay ignores EMS hellos', () => {
  const s = setup();
  s.hello('msfsba_ems_', 'ems-4', 4);                    // even one numbered 4
  s.F().scrape();
  assert.strictEqual(s.reqs('msfsba_du_').length, 0);
  assert.strictEqual(s.reqs('msfsba_ems_').length, 0);
});

test('with no EMS heard the EMS relay says so in its own words', () => {
  const s = setup();
  assert.strictEqual(JSON.parse(s.E().scrape()).elements[0].text, 'Reading the EMS.');
  s.advance(7000);
  const t = JSON.parse(s.E().scrape()).elements[0];
  assert.deepStrictEqual([t.kind, t.text], ['alert', 'The EMS is not answering.']);
  const m = setup({ pkg: 'Outdated' });
  m.advance(7000);
  assert.strictEqual(JSON.parse(m.E().scrape()).elements[0].text, 'Restart the simulator to finish installing BA\'s display reader.');
});

test('an EMS press refused as off says EMS off, an unknown key says so', () => {
  const s = setup();
  s.hello('msfsba_ems_', 'ems-1', 1, 1);
  s.E().scrape();
  const scrapeReq = s.reqs('msfsba_ems_').filter(r => r.arg && r.arg.fn === 'scrape').pop();
  s.answer('msfsba_ems_', scrapeReq, true, JSON.stringify({ ok: true, page: 'TEST CONTROL', elements: [{ idx: 1, text: 'TEST CONTROL', kind: 'heading' }] }));
  assert.strictEqual(s.E().pressKey('TEST'), 'sent');
  const press = s.reqs('msfsba_ems_').pop();
  assert.deepStrictEqual([press.to, press.arg.fn, press.arg.args], ['ems-1', 'pressKey', ['TEST']]);
  s.answer('msfsba_ems_', press, true, 'off');
  assert.strictEqual(JSON.parse(s.E().scrape()).elements[0].text, 'EMS off.');
  s.advance(4000);
  s.E().scrape();
  s.E().pressKey('FOO');
  s.answer('msfsba_ems_', s.reqs('msfsba_ems_').pop(), true, 'unavailable');
  assert.strictEqual(JSON.parse(s.E().scrape()).elements[0].text, 'That key is not on this EMS.');
});

test('with no EMS reader given the EMS relay sends no install', () => {
  const s = setup({ noEmsReader: true });
  s.hello('msfsba_ems_', 'ems-1', 1);
  s.E().scrape();
  assert.strictEqual(s.reqs('msfsba_ems_').filter(r => r.op === 'install').length, 0);
});
