'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, loadHtml, scrape, parse } = require('./run');

test('the dashboard reads its sections as headings in page order', () => {
  const headings = scrape('dashboard').filter(e => e.kind === 'heading').map(e => e.text);
  const want = ['Flight Info', 'Cabin', 'Weather', 'Ground Operations'];
  const at = want.map(w => headings.indexOf(w));
  assert.ok(at.every(i => i >= 0), 'missing heading: ' + JSON.stringify(headings));
  assert.deepStrictEqual(at, [...at].sort((a, b) => a - b), 'headings out of order: ' + JSON.stringify(headings));
});

// The await matters: the observer's callback is a microtask, so without yielding between the two
// scrapes no mutation record is delivered and the gate would pass whether or not it works.
test('a second scrape with no DOM change answers unchanged:true', async () => {
  const { A } = load('dashboard');
  A.scrape();
  await new Promise(r => setTimeout(r, 0));
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
});

test('a DOM change makes the next scrape a full one', async () => {
  const { A, document } = load('dashboard');
  A.scrape();
  await new Promise(r => setTimeout(r, 0));
  document.querySelector('.header-title').appendChild(document.createTextNode(' changed'));
  await new Promise(r => setTimeout(r, 0));
  assert.ok(Array.isArray(parse(A).elements));
});

test('every clickable element carries a unique idx', () => {
  for (const name of ['dashboard', 'ground-wb', 'ground-services', 'settings-efb']) {
    const idx = scrape(name).filter(e => e.clickable || e.controlType).map(e => e.idx);
    assert.ok(idx.length > 0, name + ' has no controls');
    assert.strictEqual(new Set(idx).size, idx.length, name + ' repeats an idx');
  }
});

test('an empty root reports the EFB is off', () => {
  const { A } = loadHtml('<ini-efb-global data-vis="1"><div class="screen-off"></div></ini-efb-global>');
  const els = parse(A).elements;
  assert.strictEqual(els.length, 1);
  assert.strictEqual(els[0].kind, 'static');
  assert.strictEqual(els[0].text, 'EFB is off or still starting');
});

test('nothing hidden is read: a hidden page\'s own tabs and buttons never appear', () => {
  // ground-services keeps the hidden Settings page in its DOM, with its "Simulation" tab active.
  const texts = scrape('ground-services').map(e => e.text);
  assert.ok(!texts.some(t => /^Simulation/.test(t)), 'hidden Settings tab read');
  assert.ok(!texts.some(t => /^Refill Engine Oil/.test(t)), 'hidden Maintenance tab content read');
});
