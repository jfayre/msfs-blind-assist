'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

const byText = (els, t) => els.find(e => e.text === t);

test('a switch reads as a named checkbox carrying its live state', () => {
  const { A, document } = load('dashboard');
  const els = JSON.parse(A.scrape()).elements;
  for (const name of ['GPU', 'Covers', 'Chocks', 'Common lighting', 'Star ceiling']) {
    const e = byText(els, name);
    assert.ok(e, name + ' missing');
    assert.strictEqual(e.controlType, 'checkbox', name);
    const label = [...document.querySelectorAll('.switch-button__label')].find(l => l.textContent.trim() === name);
    const input = label.parentElement.querySelector('input[type=checkbox]');
    assert.strictEqual(e.value, input.hasAttribute('checked') ? 'true' : 'false', name + ' state');
  }
  // The label is the checkbox's name, never read again as loose text beside it.
  assert.strictEqual(els.filter(e => e.text === 'GPU').length, 1);
});

test('a toggle button carries its state and a stable key', () => {
  const els = scrape('ground-services');
  for (const [name, state] of [['AV BAT', 'on'], ['APU BAT', 'on'], ['Passenger Door', 'off'], ['AC GPU', 'off']]) {
    const e = byText(els, name + ': ' + state);
    assert.ok(e, name + ': ' + state + ' missing');
    assert.strictEqual(e.kind, 'button');
    assert.strictEqual(e.key, 'toggle:' + name);
    assert.strictEqual(e.announceChange, true);
  }
});

test('the current tab is marked selected, the others not', () => {
  const gs = scrape('ground-services');
  const tab = t => gs.find(e => e.kind === 'tab' && e.text === t);
  assert.ok(tab('Ground Services (selected)'));
  assert.ok(tab('Weight & Balance'));
  assert.ok(tab('Maintenance'));

  const dash = scrape('dashboard');
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'All off (selected)'), 'cabin scene');
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'Boarding'), 'cabin scene, not selected');
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'OFF (selected)'), 'time acceleration');

  const thr = scrape('throttle');
  assert.ok(thr.find(e => e.kind === 'tab' && e.text === '2 AXIS (selected)'));
  assert.ok(thr.find(e => e.kind === 'tab' && e.text === '1 AXIS'));

  const ch = scrape('charts');
  assert.ok(ch.find(e => e.kind === 'tab' && e.text === 'Enroute Charts (selected)'));
});

test('a cabin scene reads its name and keeps its description apart', () => {
  const dash = scrape('dashboard');
  assert.ok(!dash.some(e => /BoardingHot/.test(e.text)), 'name and description run together');
  assert.ok(!dash.some(e => e.kind === 'tab' && /Hot towels/.test(e.text)), 'description in the tab name');
});

test('icon buttons are named', () => {
  const gs = scrape('ground-services');
  for (const n of ['Pushback left', 'Pushback stop', 'Pushback right', 'Pushback straight back', 'Back', 'Menu'])
    assert.ok(gs.find(e => e.kind === 'button' && e.text === n), n + ' missing');
  const ch = scrape('charts');
  for (const n of ['Zoom in', 'Zoom out', 'Follow aircraft'])
    assert.ok(ch.find(e => e.kind === 'button' && e.text === n), n + ' missing');
  assert.ok(!gs.some(e => e.kind === 'button' && !e.text), 'a button with no name');
});

test('a slider is a named range carrying its bounds', () => {
  const b = scrape('dashboard').find(e => e.controlType === 'range' && e.text === 'Brightness');
  assert.ok(b, 'Brightness');
  assert.strictEqual(b.value, '100');
  assert.strictEqual(b.min, 0);
  assert.strictEqual(b.max, 100);
  const d = scrape('throttle').find(e => e.controlType === 'range' && e.text === 'Global Deadzone');
  assert.ok(d, 'Global Deadzone (its label without the value)');
  assert.strictEqual(d.max, 15);
  assert.strictEqual(d.step, 0.5);
});
