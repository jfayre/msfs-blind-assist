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
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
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
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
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
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_PILOT = 0;
  s.poll();
  assert.deepStrictEqual(s.pubs, [['wx_radar_tilt_auto_pilot', false, true, true]]);
});

test('a lagging L:var write never bounces back over the cockpit change', () => {
  const s = setup();
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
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

// The hold is a confirmation, not a time (final review, 2026-12-13): during an aircraft load the
// sim can take seconds to land a write, and the stale L:var must never be published meanwhile.
test('a seed write that lands late is never published as a change', () => {
  const s = setup({ lvars: { MSFSBA_G6K_RADAR_POWER_PILOT: 1 } });
  s.hold();
  s.install();
  s.advance(2500);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  s.land();
  s.advance(500);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_POWER_PILOT, 0);
});

test('a write unconfirmed after 5 s is sent again, never published, and BA can change the setting after', () => {
  const s = setup();
  s.hold();
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.poll();
  assert.deepStrictEqual(s.pubs, []);
  s.land();
  assert.strictEqual(s.lvars.MSFSBA_G6K_RADAR_AUTOTILT_PILOT, 1);
  s.poll();
  s.lvars.MSFSBA_G6K_RADAR_GAIN_PILOT = 2;
  s.poll();
  assert.deepStrictEqual(s.pubs, [['wx_radar_gain_pilot', 2, true, true]]);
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

// ---- The transponder mode mirror (G6K-8): L:MSFSBA_G6K_XPDR_MODE is the tuning panel's mode word,
// 0 STBY, 1 ON, 2 TA ONLY, 3 TA/RA, 4 AUTO, from TRANSPONDER STATE:1 (3, 4 or 5 is on) and the traffic
// setting synced across views on usersetting_sync_cross_trafficOperatingMode (measured 2026-12-13: it
// replays {value: 'Auto', syncTime}, and a {value, syncTime: now} publish carries). BA writes the
// transponder state itself; the agent publishes only the traffic setting.
const SYNC = 'usersetting_sync_cross_trafficOperatingMode';
const ALT_SYNC = 'usersetting_sync_cross_trafficAltitudeMode';
const syncs = s => s.pubs.filter(p => p[0] === SYNC || p[0] === ALT_SYNC).map(p => [p[0], p[1].value]);

test('the transponder mode seeds from the state and the cached traffic setting, without publishing', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Operating', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 3);
  s.advance(5000);
  s.poll();
  assert.deepStrictEqual(syncs(s), []);
});

test('a transponder in standby is STBY whatever the traffic setting', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Auto', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 1, MSFSBA_G6K_XPDR_MODE: 4 } });
  s.install();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 0);
});

test('with no traffic setting heard, an on transponder is ON', () => {
  const s = setup({ lvars: { 'TRANSPONDER STATE:1': 5 } });
  s.install();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 1);
});

test('a cockpit change is mirrored after the hold, and never published', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Auto', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.deliver(SYNC, { value: 'TAOnly', syncTime: 9 });
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 2);
  s.lvars['TRANSPONDER STATE:1'] = 1;
  s.advance(1500);
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 0);
  assert.deepStrictEqual(syncs(s), []);
});

test('BA choosing TA/RA publishes the traffic setting with the time', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Standby', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 3;
  s.poll();
  const sent = s.pubs.filter(p => p[0] === SYNC);
  assert.strictEqual(sent.length, 1);
  assert.strictEqual(sent[0][1].value, 'Operating');
  assert.strictEqual(sent[0][1].syncTime, 1005000);
  assert.deepStrictEqual(sent[0].slice(2), [true, true]);
  // Once, and the derived mode agrees afterwards.
  s.advance(1500);
  s.poll();
  assert.strictEqual(s.pubs.filter(p => p[0] === SYNC).length, 1);
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 3);
});

test("BA's choice is not undone while its transponder write is still landing", () => {
  const s = setup({ cached: { [SYNC]: { value: 'Standby', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 1 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 4;
  s.poll();
  // TRANSPONDER STATE still reads 1 (standby) for a moment.
  s.advance(500);
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 4);
  s.lvars['TRANSPONDER STATE:1'] = 4;
  s.advance(1000);
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 4);
  assert.deepStrictEqual(syncs(s), [[SYNC, 'Auto']]);
});

test("BA's choice holds until its transponder write lands, however long that takes", () => {
  const s = setup({ cached: { [SYNC]: { value: 'Standby', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 1 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 3;
  s.poll();
  s.advance(3000);
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 3);
  s.lvars['TRANSPONDER STATE:1'] = 4;
  s.advance(500);
  s.poll();
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 3);
});

test('a mirrored cockpit change that lands late is not taken for BA choosing', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Auto', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.hold();
  s.deliver(SYNC, { value: 'TAOnly', syncTime: 9 });
  s.poll();
  s.advance(2500);
  s.poll();
  assert.deepStrictEqual(syncs(s), []);
  s.land();
  s.advance(500);
  s.poll();
  assert.deepStrictEqual(syncs(s), []);
  assert.strictEqual(s.lvars.MSFSBA_G6K_XPDR_MODE, 2);
});

test('leaving AUTO resets the traffic altitude band, as the tuning panel does', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Auto', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 2;
  s.poll();
  assert.deepStrictEqual(syncs(s), [[ALT_SYNC, 'Unrestricted'], [SYNC, 'TAOnly']]);
});

test('Standby and On from BA set the traffic setting to Standby, and a bad code is ignored', () => {
  const s = setup({ cached: { [SYNC]: { value: 'Operating', syncTime: 5 } }, lvars: { 'TRANSPONDER STATE:1': 4 } });
  s.install();
  s.poll(); // the client polls every 500 ms: this confirms the seed writes before BA changes anything
  s.advance(5000);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 1;
  s.poll();
  assert.deepStrictEqual(syncs(s), [[SYNC, 'Standby']]);
  s.advance(1500);
  s.lvars.MSFSBA_G6K_XPDR_MODE = 7;
  s.poll();
  assert.strictEqual(syncs(s).length, 1);
});

test('the radar subscriptions come once per window', () => {
  const s = setup();
  s.install();
  s.install();
  assert.strictEqual(s.handlers.filter(h => h[0].indexOf('wx_radar_') === 0).length, 10);
});
