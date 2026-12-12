'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { scrape } = require('./run');

test('Weight & Balance fields are named by row and column, with their maximum', () => {
  const els = scrape('ground-wb');
  const field = t => els.find(e => e.controlType === 'text' && e.text === t);
  for (const [t, v] of [['Passenger planned (max 10)', '0'], ['Baggage planned (max 454 kg)', '0'],
                        ['Crew Rest planned (max 136 kg)', '0'], ['Fuel planned (max 20456 kg)', '10228']]) {
    const f = field(t);
    assert.ok(f, t + ' missing');
    assert.strictEqual(f.value, v, t);
  }
  // A loaded value is read-only in the EFB: it reads as a value, never as a field to type in.
  for (const t of ['Passenger loaded: 0', 'Baggage loaded: 0 kg', 'Crew Rest loaded: 0 kg', 'Fuel loaded: 6133 kg'])
    assert.ok(els.find(e => e.kind === 'static' && e.text === t), t + ' missing');
  assert.ok(!els.some(e => e.controlType === 'text' && !e.text), 'a text field with no name');
  // The column headers are in every name, so they are not read on their own.
  assert.ok(!els.some(e => e.kind === 'static' && (e.text === 'Planned' || e.text === 'Loaded')));
});

test('a field keeps the same key across loads', () => {
  const keys = () => scrape('ground-wb').filter(e => e.key && e.key.indexOf('field:') === 0).map(e => e.key);
  const a = keys();
  assert.ok(a.indexOf('field:Fuel planned') >= 0 && a.indexOf('field:Passenger planned') >= 0);
  assert.deepStrictEqual(a, keys());
});

test('a slider with no caption of its own is left out, never named after a neighbour', () => {
  const els = scrape('ground-wb');
  assert.ok(!els.some(e => e.controlType === 'range' && e.text === 'Reset'));
  assert.ok(!els.some(e => e.controlType === 'range' && !e.text));
});

test('value rows read as one line, name first', () => {
  const wb = scrape('ground-wb');
  assert.ok(wb.find(e => e.kind === 'static' && e.text === 'ZFW: 33.40 %MAC 23,691 kg'), 'W&B ZFW');
  const dash = scrape('dashboard');
  assert.ok(dash.find(e => e.kind === 'static' && e.text === 'ZFW: 23.7 T'), 'dashboard ZFW');
  const mx = scrape('ground-maintenance');
  for (const t of ['Tire Wear: 0 %', 'Gear Cycles: 4', 'Engine Hours: ENG 1 0.4 ENG 2 0.9', 'APU Cycles: 3'])
    assert.ok(mx.find(e => e.kind === 'static' && e.text === t), t + ' missing');
  // No value left on its own: the old reading was "Tire Wear", "0", "%" on three lines.
  assert.ok(!mx.some(e => e.kind === 'static' && /^[0-9.\-/]+$/.test(e.text)), 'a bare number');
});

test('pairs side by side read as separate lines; pairs under one caption as one', () => {
  const dash = scrape('dashboard');
  for (const t of ['Winds: ----', 'Ceilling: ----', 'Visibility: ----'])
    assert.ok(dash.find(e => e.kind === 'static' && e.text === t), t + ' missing');
  assert.ok(!dash.some(e => /Winds: .*Ceilling/.test(e.text)), 'three pairs run together');
  const mx = scrape('ground-maintenance');
  assert.ok(mx.find(e => e.text === 'Since last inspection: Normal'), 'a caption/value pair with no number');
});

test('the weather card\'s airport selectors are tabs, an unset one named by its role', () => {
  const dash = scrape('dashboard');
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'Origin (not set) (selected)'));
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'Destination (not set)'));
  assert.ok(dash.find(e => e.kind === 'tab' && e.text === 'Alternate (not set)'));
  assert.ok(!dash.some(e => /_ _ _ _|^ORIG/.test(e.text)));
});

test('six Normal statuses read with their card, never a bare "Normal"', () => {
  const mx = scrape('ground-maintenance');
  for (const t of ['Engine Oil: Normal', 'Landing Gear: Normal', 'General, Hours & Cycles: Normal',
                   'Oil Replenishment: Normal', 'Lavatories: Normal', 'Landings & Crew Oxygen: Normal'])
    assert.ok(mx.find(e => e.kind === 'heading' && e.text === t), t + ' missing');
  assert.ok(!mx.some(e => e.text === 'Normal'));
});

test('a drop-down is a select carrying its value and options', () => {
  const els = scrape('settings-efb');
  const sel = t => els.find(e => e.controlType === 'select' && e.text === t);
  const w = sel('Weight Units');
  assert.ok(w, 'Weight Units');
  assert.strictEqual(w.value, 'Metric - KGs');
  assert.deepStrictEqual(w.options, ['Metric - KGs', 'Imperial - LBs']);
  for (const t of ['Preferred Seat', 'Link Instruments', 'EFB Mount Movement']) {
    const s = sel(t);
    assert.ok(s, t + ' missing');
    assert.ok(s.options.length >= 2 && s.options.indexOf(s.value) >= 0, t + ' options');
  }
});

test('text is read in the page\'s own case, never the on-screen capitals', () => {
  // innerText applies CSS text-transform live ("TIRE WEAR"); a screen reader would spell it.
  const mx = scrape('ground-maintenance');
  assert.ok(!mx.some(e => /TIRE WEAR|ENGINE HOURS/.test(e.text)));
});
