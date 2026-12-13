'use strict';
// The CAS agent's radar mirror (G6K-8): BA's own L:vars MSFSBA_G6K_RADAR_<SETTING>_<SIDE> follow the
// aircraft's wx_radar_* bus topics, and a change BA writes to an L:var is published on the next poll.
// Measured live 2026-12-13 (HUD view): SimVar reads and writes L:vars in a Global view; the bus replays
// a cached topic on subscribe (wx_radar_tilt_pilot, a number). The tuning panel's own defaults before
// anything is published: power STBY, mode WX, gain 0, auto tilt true (ini-g6000-ctp.js).
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = process.env.G6K_CAS_AGENT ||
  path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-cas-agent.js');

function setup(opts) {
  opts = opts || {};
  const dom = new JSDOM('<!DOCTYPE html><html><body><div id="b"></div></body></html>', { runScripts: 'outside-only' });
  const w = dom.window;
  let now = 1000000;
  w.Date.now = () => now;

  const cache = Object.assign({}, opts.cached || {});
  const handlers = [];
  const pubs = [];
  const deliver = (topic, value) => handlers.filter(h => h[0] === topic).forEach(h => h[1](value));
  w.document.getElementById('b').eventBus = {
    getSubscriber() {
      return { on(topic) { return { handle(fn) { handlers.push([topic, fn]); if (topic in cache) fn(cache[topic]); return { destroy() {} }; } }; } };
    },
    getPublisher() {
      return { pub(topic, value, sync, cached) { pubs.push([topic, value, sync, cached]); cache[topic] = value; deliver(topic, value); } };
    }
  };

  // L:vars, with writes that land at once unless the test holds them (Coherent's are asynchronous).
  const lvars = Object.assign({}, opts.lvars || {});
  const held = [];
  let holding = false;
  w.SimVar = {
    GetSimVarValue(name) { return lvars[name.replace(/^L:/, '')] || 0; },
    SetSimVarValue(name, unit, value) {
      const k = name.replace(/^L:/, '');
      if (holding) held.push([k, value]); else lvars[k] = value;
      return { then() {} };
    }
  };

  if (opts.state) w.__MSFSBA_G6000_CAS_STATE = opts.state;
  const src = fs.readFileSync(AGENT, 'utf8');
  return {
    install: () => String(w.eval(src)),
    poll: () => w.eval('window.__MSFSBA_G6000_CAS.poll()'),
    deliver,
    pubs,
    lvars,
    handlers,
    advance: ms => { now += ms; },
    hold: () => { holding = true; },
    land: () => { holding = false; held.splice(0).forEach(([k, v]) => { lvars[k] = v; }); }
  };
}

test('the radar mirror seeds without publishing, from the panel defaults', () => {
  const s = setup({ lvars: { MSFSBA_G6K_RADAR_POWER_PILOT: 1, MSFSBA_G6K_RADAR_GAIN_COPILOT: 2 } });
  s.install();
  s.advance(5000);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  // Nothing was ever published: the panel is at its defaults, and the mirror says so.
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT, 0);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_MODE_PILOT, 0);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_GAIN_COPILOT, 0);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_PILOT, 1);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_COPILOT, 1);
});

test('a cached topic is mirrored on install, and a seeded tilt is never published', () => {
  const s = setup({ cached: { wx_radar_power_mode_pilot: 'ON', wx_radar_submode_pilot: 'MAP', wx_radar_tilt_pilot: 2 }, lvars: { MSFSBA_G6K_RADAR_TILT_COPILOT: -3 } });
  s.install();
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT, 1);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_MODE_PILOT, 3);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_TILT_PILOT, 2);
  s.advance(5000);
  s.poll();
  // The copilot's tilt has no panel default: it is seeded from the L:var as found, not published.
  assert.deepStrictEqual(s.pubs, []);
});

test('a bus delivery writes the mirror', () => {
  const s = setup();
  s.install();
  s.deliver('wx_radar_submode_copilot', 'WX_TURB');
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_MODE_COPILOT, 1);
  s.deliver('wx_radar_tilt_auto_copilot', false);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_COPILOT, 0);
});

test('an L:var change publishes the decoded value', () => {
  const s = setup();
  s.install();
  s.advance(5000);
  s.lvars.MSFSBA_G6K_RADAR_GAIN_COPILOT = -2;
  s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT = 1;
  s.lvars.MSFSBA_G6K_RADAR_MODE_PILOT = 2;
  s.lvars.MSFSBA_G6K_RADAR_TILT_PILOT = -1.5;
  s.poll();
  const sent = {};
  s.pubs.forEach(p => { sent[p[0]] = p.slice(1); });
  assert.deepStrictEqual(sent.wx_radar_gain_copilot, [-2, true, true]);
  assert.deepStrictEqual(sent.wx_radar_power_mode_pilot, ['ON', true, true]);
  assert.deepStrictEqual(sent.wx_radar_submode_pilot, ['TURB', true, true]);
  assert.deepStrictEqual(sent.wx_radar_tilt_pilot, [-1.5, true, true]);
  assert.strictEqual(s.pubs.length, 4);
  // Once: the next poll sends nothing more.
  s.poll();
  assert.strictEqual(s.pubs.length, 4);
});

test('auto tilt publishes a boolean', () => {
  const s = setup();
  s.install();
  s.advance(5000);
  s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_PILOT = 0;
  s.poll();
  assert.deepStrictEqual(s.pubs, [['wx_radar_tilt_auto_pilot', false, true, true]]);
});

test('a lagging L:var write never bounces back over the cockpit change', () => {
  const s = setup();
  s.install();
  s.advance(5000);
  s.hold();
  s.deliver('wx_radar_power_mode_pilot', 'ON');
  s.advance(500);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  s.land();
  s.advance(600);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT, 1);
});

test('a value the panel does not offer is never mirrored or published', () => {
  const s = setup();
  s.install();
  s.deliver('wx_radar_power_mode_pilot', 'SOMETHING');
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT, 0);
  s.advance(5000);
  s.lvars.MSFSBA_G6K_RADAR_MODE_PILOT = 9;
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
});

test('an older state gains the radar on reinstall, and CAS polling still works', () => {
  const old = { inst: 'old-1', seq: 4, active: [] };
  const s = setup({ state: old });
  s.install();
  const radarTopics = s.handlers.map(h => h[0]).filter(t => t.indexOf('wx_radar_') === 0);
  assert.strictEqual(radarTopics.length, 10);
  const p = s.poll();
  assert.strictEqual(p.ok, true);
  assert.strictEqual(p.inst, 'old-1');
  assert.strictEqual(p.seq, 4);
  // A second reinstall adds nothing.
  s.install();
  assert.strictEqual(s.handlers.filter(h => h[0].indexOf('wx_radar_') === 0).length, 10);
});

test('the radar subscriptions come once per window', () => {
  const s = setup();
  s.install();
  s.install();
  assert.strictEqual(s.handlers.filter(h => h[0].indexOf('wx_radar_') === 0).length, 10);
});
