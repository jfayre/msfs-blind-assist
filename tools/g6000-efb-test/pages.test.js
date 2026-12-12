'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { scrape, load, loadHtml, parse, fixture } = require('./run');

const BOTTOM_BAR = ['Brightness', 'EFB Power', 'Turnaround', 'Adjust EFB mount', 'OFF (selected)', '2x', '4x',
                    'Cold and Dark', 'Ready for Takeoff', 'On APU', 'On GPU'];

test('the bottom bar comes after the page\'s content, under "EFB controls"', () => {
  const els = scrape('ground-wb');
  const at = t => els.findIndex(e => e.text === t);
  const load = at('Load Aircraft');
  const head = els.findIndex(e => e.kind === 'heading' && e.text === 'EFB controls');
  assert.ok(load >= 0, 'Load Aircraft');
  assert.ok(head > load, 'EFB controls heading after the page');
  for (const t of BOTTOM_BAR) assert.ok(at(t) > head, t + ' after the heading');
  // The page's own header (Back, Menu) still opens the list.
  assert.strictEqual(els[0].text, 'Back');
});

test('the page name is reported', () => {
  const want = { dashboard: 'Dashboard', 'flight-ops': 'Flight Ops', 'ground-wb': 'Ground Ops',
                 'ground-services': 'Ground Ops', sysview: 'SysView', 'settings-efb': 'Settings',
                 throttle: 'Throttle Calibration', charts: 'Charts' };
  for (const [f, p] of Object.entries(want)) assert.strictEqual(parse(load(f).A).page, p, f);
});

// The panel-state confirmation as the EFB shows it: the bottom bar's hidden confirm-box-popup,
// made visible (the capture marks only what was on screen, so its subtree gains data-vis).
function withDialog(title) {
  const html = fixture('ground-wb');
  const i = html.indexOf('>' + title + '<');
  const start = html.lastIndexOf('<div class="confirm-box-popup popup hidden"', i);
  const end = html.indexOf('</div></div></div>', i) + '</div></div></div>'.length;
  const popup = html.slice(start, end)
    .replace('confirm-box-popup popup hidden', 'confirm-box-popup popup')
    .replace(/<(div|h3|button)([^>]*)>/g, '<$1$2 data-vis="1" data-rect="100,100,300,200">');
  return html.slice(0, start) + popup + html.slice(end);
}

test('a dialog is announced once and read first, then its buttons', () => {
  const els = parse(loadHtml(withDialog('Confirm Panel State')).A).elements;
  const alerts = els.filter(e => e.kind === 'alert');
  assert.strictEqual(alerts.length, 1, 'one alert');
  assert.strictEqual(els[0].kind, 'alert');
  assert.strictEqual(els[0].text, 'Confirm Panel State');
  assert.strictEqual(els[0].live, 'assertive');
  assert.strictEqual(els[1].text, 'Cancel');
  assert.strictEqual(els[2].text, 'Confirm');
  assert.ok(els[1].clickable && els[2].clickable);
  // Read once: the title is not read again further down.
  assert.strictEqual(els.filter(e => e.text === 'Confirm Panel State').length, 1);
});

test('a hidden dialog is never read', () => {
  const els = scrape('ground-wb');
  assert.ok(!els.some(e => e.kind === 'alert'));
  assert.ok(!els.some(e => e.text === 'Confirm Panel State' || e.text === 'Confirm'));
});

test('a re-render keeps each field\'s key', () => {
  const keys = () => scrape('ground-wb').filter(e => e.controlType === 'text').map(e => e.key);
  const a = keys();
  assert.ok(a.length >= 4 && a.every(k => /^field:/.test(k)), 'every field keyed');
  assert.deepStrictEqual(a, keys());
});

test('SysView reads its system page as text', () => {
  const els = scrape('sysview');
  const has = t => els.some(e => e.text === t);
  for (const t of ['LEFT WING: 6921 LB', 'RIGHT WING: 6596 LB', 'TOTAL: 13517 LB', 'USED: 0 LB',
                   'WING XFR: OFF', 'XFEED: CLOSE', 'CROSSFEED SOV', 'CTR 1 pump', 'ENGINE 1: FF 0 PPH'])
    assert.ok(has(t), t + ' missing');
  assert.ok(els.some(e => e.kind === 'heading' && e.text === 'QUANTITY'));
  for (const t of ['Fuel System (selected)', 'Elec System', 'Pneumatic System', 'Hydraulic System'])
    assert.ok(els.some(e => e.kind === 'tab' && e.text === t), t);
  // Never a pump letter on its own, or joined to a neighbour by the value-line rule.
  assert.ok(!els.some(e => e.text === 'P' || e.text === 'E' || /^P: |SOV: E /.test(e.text)));
});
