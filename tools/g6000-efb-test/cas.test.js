'use strict';
// The Global's CAS agent (MSFSBlindAssist/Resources/coherent-g6000-cas-agent.js) against a fake
// WT EventBus: it finds the bus on the first element carrying `eventBus` (as measured live on the
// FUEL_PANEL view, 2026-12-12), subscribes to proline_cas_active_set once, and poll() returns the
// latest list with a counter that steps once per publish.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

// G6K_CAS_AGENT points the tests at another copy (used to show a test failing against an older agent).
const AGENT = process.env.G6K_CAS_AGENT ||
  path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-cas-agent.js');
const TOPIC = 'proline_cas_active_set';

function setup(withBus) {
  const dom = new JSDOM('<!DOCTYPE html><html><body><div id="a"></div><div id="b"></div></body></html>', { runScripts: 'outside-only' });
  const handlers = [];
  if (withBus) {
    dom.window.document.getElementById('b').eventBus = {
      getSubscriber() {
        return { on(topic) { return { handle(fn) { handlers.push([topic, fn]); return { destroy() {} }; } }; } };
      }
    };
  }
  const src = fs.readFileSync(AGENT, 'utf8');
  return {
    install: () => String(dom.window.eval(src)),
    poll: () => dom.window.eval('window.__MSFSBA_G6000_CAS.poll()'),
    publish: list => handlers.filter(h => h[0] === TOPIC).forEach(h => h[1](list)),
    handlers
  };
}

test('no bus reports it', () => {
  const s = setup(false);
  assert.match(s.install(), /MSFSBA_G6000_CAS_NO_BUS/);
  assert.strictEqual(s.poll().ok, false);
});

test('poll before any publish', () => {
  const s = setup(true);
  assert.match(s.install(), /MSFSBA_G6000_CAS_INSTALLED/);
  const p = s.poll();
  assert.strictEqual(p.ok, true);
  assert.strictEqual(p.seq, 0);
  assert.strictEqual(p.active, null);
});

test('a publish is read', () => {
  const s = setup(true);
  s.install();
  s.publish([{ uuid: 'cas-hyd-caution-r-hyd-sov-fail', priority: 1 }]);
  const p = s.poll();
  assert.strictEqual(p.seq, 1);
  assert.deepStrictEqual(JSON.parse(JSON.stringify(p.active)), [{ uuid: 'cas-hyd-caution-r-hyd-sov-fail', priority: 1 }]);
});

// The client parses priority as a whole number; one missing or odd value must not lose the whole list.
test('a priority that is not a whole number reads as status', () => {
  const s = setup(true);
  s.install();
  s.publish([{ uuid: 'cas-a-caution-x', priority: undefined }, { uuid: 'cas-a-caution-y', priority: 1.5 }, { uuid: 'cas-a-caution-z', priority: 1 }]);
  assert.deepStrictEqual(JSON.parse(JSON.stringify(s.poll().active.map(a => a.priority))), [3, 3, 1]);
  assert.strictEqual(JSON.stringify(s.poll()).indexOf('null'), -1);
});

test('install twice keeps one subscription', () => {
  const s = setup(true);
  s.install();
  s.install();
  s.publish([]);
  assert.strictEqual(s.handlers.filter(h => h[0] === TOPIC).length, 1);
  assert.strictEqual(s.poll().seq, 1);
});

// The client starts its list over only when this id changes (G6K-7): a reinstall into the same
// window keeps it, a fresh window (a reloaded view or flight) gets a new one.
test('the subscription id survives a reinstall and differs in a new window', () => {
  const s = setup(true);
  s.install();
  const first = s.poll().inst;
  assert.strictEqual(typeof first, 'string');
  assert.ok(first.length > 0);
  s.install();
  assert.strictEqual(s.poll().inst, first);
  const other = setup(true);
  other.install();
  assert.notStrictEqual(other.poll().inst, first);
});

// The FMS's own events (the FMS window plan, Task 6), heard on the same synced bus. Shapes measured
// live 2026-12-13: EXEC pending is a bool per FMS; the message set is {new:[{descriptor:{text}}], old:[...]}.
function pub(s, topic, v) { s.handlers.filter(h => h[0] === topic).forEach(h => h[1](v)); }
const msg = text => ({ descriptor: { ident: text.replace(/ /g, '_'), text, severity: 'advisory' }, section: 'new' });

test('pollCarriesFmsState', () => {
  const s = setup(true);
  s.install();
  let f = JSON.parse(JSON.stringify(s.poll().fms));
  assert.deepStrictEqual(f, { execPending: false, scratchpad: { pilot: '', copilot: '' }, messages: [] });
  pub(s, 'fms_modified_pending_exec_2', true);
  pub(s, 'mkp_scratchpad_display_pilot', { text: 'KJFK', armed: false, message: 'INVALID ENTRY', line: 0 });
  pub(s, 'fms_message_active_set_1', { new: [msg('NO FLIGHT PLAN'), msg('CHECK SPEEDS')], old: [msg('OLD ONE')] });
  pub(s, 'fms_message_active_set_2', { new: [msg('NO FLIGHT PLAN')], old: [] });
  f = JSON.parse(JSON.stringify(s.poll().fms));
  assert.deepStrictEqual(f, { execPending: true, scratchpad: { pilot: 'INVALID ENTRY', copilot: '' }, messages: ['NO FLIGHT PLAN', 'CHECK SPEEDS'] });
  pub(s, 'fms_modified_pending_exec_2', false);
  pub(s, 'fms_message_active_set_1', null);
  f = JSON.parse(JSON.stringify(s.poll().fms));
  assert.strictEqual(f.execPending, false);
  assert.deepStrictEqual(f.messages, ['NO FLIGHT PLAN']);
});

test('the agent is ES5', () => {
  const src = fs.readFileSync(AGENT, 'utf8');
  assert.doesNotMatch(src, /=>/);
  assert.doesNotMatch(src, /`/);
  assert.doesNotMatch(src, /\blet\b/);
  assert.doesNotMatch(src, /\bconst\b/);
});
