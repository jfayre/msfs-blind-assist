'use strict';
// Findings of the final review (2026-12-12), pinned.
const { test } = require('node:test');
const assert = require('node:assert');
const { scrape, loadHtml, parse, fixture, lines } = require('./run');

// The fixture with one hidden popup made visible, as the EFB shows it: drop its "hidden" class and
// mark its whole subtree visible (the capture marks only what was on screen).
// Its containers too: an empty popup holder measured zero at capture, and shows with its popup.
function openPopup(name, cls) {
  const p = loadHtml(fixture(name));
  const popup = p.document.querySelector('.popup-overlay.' + cls);
  assert.ok(popup, cls + ' not in ' + name);
  popup.classList.remove('hidden');
  const show = el => { el.setAttribute('data-vis', '1'); el.setAttribute('data-rect', '100,100,300,200'); };
  show(popup);
  for (const el of popup.querySelectorAll('*')) show(el);
  for (let a = popup.parentElement; a && a !== p.document.body; a = a.parentElement)
    if (a.getAttribute('data-vis') !== '1') show(a);
  return parse(p.A).elements;
}

test('a dialog with fields reads its title as the alert, then every field by its own label', () => {
  const els = openPopup('flight-ops', 'popup-alternate-planning');
  assert.strictEqual(els[0].kind, 'alert');
  assert.strictEqual(els[0].text, 'ALTERNATES PLANNING');
  const fields = els.filter(e => e.controlType === 'text').map(e => e.text);
  for (const t of ['NUM ALTERNATES [AUTO or 0-4]', 'ALTERNATE 1 ICAO', 'ALTERNATE 2 ICAO', 'ALTERNATE 3 ICAO', 'ALTERNATE 4 ICAO'])
    assert.ok(fields.indexOf(t) >= 0, t + ' field missing; got ' + JSON.stringify(fields));
  // Never named by its placeholder, and the labels are not read again as lines.
  assert.ok(fields.indexOf('AUTO') < 0);
  assert.ok(!els.some(e => e.kind === 'static' && e.text === 'ALTERNATE 1 ICAO'));
  const btn = t => els.findIndex(e => e.text === t);
  assert.ok(btn('Confirm Changes') > btn('ALTERNATE 4 ICAO'), 'the buttons after the fields');
});

test('a gauge reads its own value; its scale marks never become its state', () => {
  const mx = scrape('ground-maintenance');
  const has = t => mx.some(e => e.text === t);
  for (const t of ['Water Tank: 28.6/28.6 gal', 'Waste Tank: 0.0/16.5 gal', 'Reservoir: 6.0/6.0 qt', 'APU Oil: 5.3/5.3 qt'])
    assert.ok(has(t), t + ' missing');
  assert.ok(has('Scale marks: MIN 5.75 qt, MAX 11.5 qt'), 'engine oil marks');
  // No reading line carries a mark word.
  assert.ok(!mx.some(e => /^(Water Tank|Waste Tank|Reservoir|APU Oil): .*(EMPTY|FULL|LO)/.test(e.text)),
            lines(mx).filter(l => /Tank|Reservoir|APU Oil/.test(l)).join('; '));
});

test('a throttle axis reads its position, and its detents with where each is set', () => {
  const th = scrape('throttle');
  assert.ok(th.some(e => e.text === 'ENG 1: 0%'), 'ENG 1 position');
  assert.ok(th.some(e => e.text === 'ENG 1 detents: MAX-R 0%, IDLE-R 22%, IDLE 31%, MAX THRST 100%'),
            lines(th).filter(l => /ENG 1|detent/i.test(l)).join('; '));
  assert.ok(!th.some(e => /: 0% MAX-R/.test(e.text)));
});

test('a control greyed by class alone is emitted disabled, so the window says Unavailable', () => {
  const html = '<ini-efb-global data-vis="1" data-rect="0,0,800,600"><div data-vis="1" data-rect="0,0,800,600">' +
    '<button type="button" class="btn-square-1 disabled" data-vis="1" data-rect="10,10,100,40">Replace Selected</button>' +
    '<button type="button" class="btn-square-1" aria-disabled="true" data-vis="1" data-rect="10,50,100,80">Gear Inspection</button>' +
    '</div></ini-efb-global>';
  const p = loadHtml(html);
  const els = parse(p.A).elements;
  for (const t of ['Replace Selected', 'Gear Inspection']) {
    const e = els.find(x => x.text === t);
    assert.ok(e, t);
    assert.strictEqual(e.disabled, true, t);
    assert.strictEqual(p.A.clickElement(e.idx), false, t);
  }
});
