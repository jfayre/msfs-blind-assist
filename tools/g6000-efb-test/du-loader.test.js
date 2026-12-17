'use strict';
// BA's display loader (package v2): one small script in each Global display unit, loaded by the
// package's HTML override. It says hello over the aircraft's synced EventBus, takes BA's FMS reader
// over the bus ('install'), and calls the reader's functions ('call'). Measured 2026-12-11/13: the
// display units answer over the bus even when the Coherent debugger does not list them.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const LOADER = process.env.G6K_DU_LOADER || path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources',
  'G6000DuBridge', 'html_ui', 'pages', 'vcockpit', 'instruments', 'msfsba-g6000', 'msfsba-g6000-du-agent.js');

function setup(opts) {
  opts = opts || {};
  const dom = new JSDOM('<!DOCTYPE html><html><body><div id="du"></div></body></html>', { runScripts: 'outside-only' });
  const w = dom.window;
  // Timers the test runs by hand.
  const timers = [];
  w.setTimeout = (fn, ms) => { timers.push({ fn, at: ms, every: 0 }); return timers.length; };
  w.setInterval = (fn, ms) => { timers.push({ fn, at: ms, every: ms }); return timers.length; };
  const run = () => { const due = timers.splice(0); due.forEach(t => { t.fn(); if (t.every) timers.push(t); }); };

  const handlers = [];
  const pubs = [];
  const el = w.document.getElementById('du');
  if (opts.ems) { el.templateID = 'INI_G6000_EMS'; el.instrumentIndex = 7; el.emsIndex = opts.ems; }
  else { el.templateID = 'INI_G6000_DU'; el.instrumentIndex = 4; }
  el.eventBus = {
    getSubscriber() { return { on(topic) { return { handle(fn) { handlers.push([topic, fn]); return { destroy() {} }; } }; } }; },
    getPublisher() { return { pub(topic, value) { pubs.push([topic, value]); } }; }
  };
  w.eval(fs.readFileSync(LOADER, 'utf8'));
  if (w.document.readyState !== 'complete') w.dispatchEvent(new w.Event('load'));
  run(); // the start delay
  const pre = opts.ems ? 'msfsba_ems_' : 'msfsba_du_';
  const req = r => handlers.filter(h => h[0] === pre + 'req').forEach(h => h[1](r));
  const hello = () => pubs.filter(p => p[0] === pre + 'hello').map(p => p[1]).pop();
  // Replies are built in the page's realm: compare them as plain data.
  const resp = id => {
    const r = pubs.filter(p => p[0] === pre + 'resp' && p[1].reqId === id).map(p => p[1]).pop();
    return r === undefined ? r : JSON.parse(JSON.stringify(r));
  };
  return { w, run, req, hello, resp, pubs, handlers };
}

const READER_V1 = '({version: 1, scrape: function () { return "page one"; }, deleteValue: function (i) { return "deleted " + i; }})';
const READER_V2 = '({version: 2, scrape: function () { return "page two"; }})';

test('hello carries the display, the loader version and no reader yet', () => {
  const s = setup();
  const h = s.hello();
  assert.ok(h, 'a hello was published');
  assert.strictEqual(h.idx, 4);
  assert.strictEqual(h.ver, 3);
  assert.strictEqual(h.reader, null);
  assert.match(h.uid, /^du-/);
});

test('install then call scrape answers with the reader\'s result', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'install', arg: { version: 1, source: READER_V1 } });
  assert.deepStrictEqual(s.resp('a'), { uid, reqId: 'a', ok: true, result: 1 });
  s.req({ to: uid, reqId: 'b', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.strictEqual(s.resp('b').result, 'page one');
  s.run();
  assert.strictEqual(s.hello().reader, 1);
});

test('any function the reader exports can be called, deleteValue included', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'install', arg: { version: 1, source: READER_V1 } });
  s.req({ to: uid, reqId: 'b', op: 'call', arg: { fn: 'deleteValue', args: [7] } });
  assert.strictEqual(s.resp('b').result, 'deleted 7');
  s.req({ to: uid, reqId: 'c', op: 'call', arg: { fn: 'version', args: [] } });
  assert.strictEqual(s.resp('c').ok, false);
});

test('the same version installs once, a new version replaces it', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'install', arg: { version: 1, source: READER_V1 } });
  s.w.__MSFSBA_G6000_FMS_READER.marker = 'kept';
  s.req({ to: uid, reqId: 'b', op: 'install', arg: { version: 1, source: READER_V1 } });
  assert.strictEqual(s.w.__MSFSBA_G6000_FMS_READER.marker, 'kept');
  s.req({ to: uid, reqId: 'c', op: 'install', arg: { version: 2, source: READER_V2 } });
  s.req({ to: uid, reqId: 'd', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.strictEqual(s.resp('d').result, 'page two');
});

test('a call before any install answers that there is no reader', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.deepStrictEqual(s.resp('a'), { uid, reqId: 'a', ok: false, result: 'no reader' });
});

test('a request for another display is ignored', () => {
  const s = setup();
  s.req({ to: 'du-someone-else', reqId: 'a', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.strictEqual(s.resp('a'), undefined);
});

test('the prototype\'s eval and text operations are gone', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'eval', arg: '1+1' });
  s.req({ to: uid, reqId: 'b', op: 'text' });
  assert.deepStrictEqual([s.resp('a').ok, s.resp('a').result], [false, 'unknown op']);
  assert.deepStrictEqual([s.resp('b').ok, s.resp('b').result], [false, 'unknown op']);
});

test('a reader that throws answers with the error, not silence', () => {
  const s = setup();
  const uid = s.hello().uid;
  s.req({ to: uid, reqId: 'a', op: 'install', arg: { version: 3, source: '({version: 3, scrape: function () { throw new Error("boom"); }})' } });
  s.req({ to: uid, reqId: 'b', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.strictEqual(s.resp('b').ok, false);
  assert.match(String(s.resp('b').result), /boom/);
});

// Package v3: the same loader also goes into each EMS unit (ini-g6000-ems.html). It tells which instrument it
// is in from the instrument's templateID and, in an EMS, uses topics of its own, so an EMS unit (index 1 or 2)
// can never answer the FMS relay, which looks for display 4 on msfsba_du_*.
test('an EMS unit says hello on its own topic with its EMS index', () => {
  const s = setup({ ems: 1 });
  const h = s.hello();
  assert.ok(h, 'an EMS hello was published');
  assert.strictEqual(h.idx, 1);
  assert.strictEqual(h.ver, 3);
  assert.strictEqual(s.pubs.filter(p => p[0] === 'msfsba_du_hello').length, 0);
});

test('an EMS unit answers only EMS requests, and keeps its reader apart', () => {
  const s = setup({ ems: 2 });
  const uid = s.hello().uid;
  assert.deepStrictEqual(s.handlers.map(h => h[0]), ['msfsba_ems_req']);
  s.req({ to: uid, reqId: 'a', op: 'install', arg: { version: 1, source: READER_V1 } });
  assert.strictEqual(s.resp('a').result, 1);
  s.req({ to: uid, reqId: 'b', op: 'call', arg: { fn: 'scrape', args: [] } });
  assert.strictEqual(s.resp('b').result, 'page one');
  assert.ok(s.w.__MSFSBA_G6000_EMS_READER);
  assert.strictEqual(s.w.__MSFSBA_G6000_FMS_READER, undefined);
});
