'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, parse } = require('./run');

// A loaded fixture, its elements, and a recorder of the events that reach a node.
function page(name) {
  const p = load(name);
  p.els = parse(p.A).elements;
  p.byText = t => {
    const e = p.els.find(x => x.text === t);
    assert.ok(e, t + ' not read');
    return e;
  };
  p.node = idx => p.document.querySelector('[data-g6k-efb-idx="' + idx + '"]');
  p.spy = (node, types) => {
    const seen = [];
    for (const t of types) node.addEventListener(t, ev => seen.push(t + (ev.key ? ':' + ev.key : '')));
    return seen;
  };
  return p;
}

test('pressing a button fires the pointer sequence and ONE click', () => {
  const p = page('ground-wb');
  const e = p.byText('Load Aircraft');
  const seen = p.spy(p.node(e.idx), ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click']);
  assert.strictEqual(p.A.clickElement(e.idx), true);
  assert.deepStrictEqual(seen, ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click']);
});

test('a disabled button refuses the press, and nothing reaches it', () => {
  const p = page('ground-maintenance');
  const e = p.byText('Replace Selected');
  assert.strictEqual(e.disabled, true);
  const seen = p.spy(p.node(e.idx), ['pointerdown', 'mousedown', 'click']);
  assert.strictEqual(p.A.clickElement(e.idx), false);
  assert.deepStrictEqual(seen, []);
});

test('a stale index is refused', () => {
  const p = page('ground-wb');
  assert.strictEqual(p.A.clickElement(99999), false);
  assert.strictEqual(p.A.setValue(99999, '1'), false);
});

test('a switch toggles through its track; one already there is not pressed', () => {
  const p = page('dashboard');
  const gpu = p.byText('GPU');
  assert.strictEqual(gpu.value, 'false');
  const track = p.node(gpu.idx).querySelector('.switch-button__track');
  const seen = p.spy(track, ['click']);
  assert.strictEqual(p.A.setValue(gpu.idx, 'true'), true);
  assert.deepStrictEqual(seen, ['click']);

  const q = page('settings-efb');
  const osk = q.byText('On-Screen Keyboard');
  assert.strictEqual(osk.value, 'true');
  const seen2 = q.spy(q.node(osk.idx).querySelector('.switch-button__track'), ['click']);
  assert.strictEqual(q.A.setValue(osk.idx, 'true'), true);
  assert.deepStrictEqual(seen2, []);
});

test('setValue sends the text unchanged, then commits as the keyboard would', () => {
  const p = page('ground-wb');
  const e = p.byText('Fuel planned (max 20456 kg)');
  const inp = p.node(e.idx);
  const seen = p.spy(inp, ['input', 'change', 'keydown', 'keypress', 'keyup', 'blur', 'focusout']);
  assert.strictEqual(p.A.setValue(e.idx, '1,200'), true);
  assert.strictEqual(inp.value, '1,200');
  // focusout too: React 17+ runs onBlur from focusout, not blur.
  assert.deepStrictEqual(seen, ['input', 'change', 'keydown:Enter', 'keypress:Enter', 'keyup:Enter', 'blur', 'focusout']);
});

test('a read-only value takes no input', () => {
  const p = page('ground-wb');
  const e = p.byText('Fuel loaded: 6133 kg');
  assert.strictEqual(p.A.setValue(e.idx, '7000'), false);
  assert.strictEqual(p.node(e.idx).value, '6133');
});

test('choosing a drop-down option opens the menu and clicks that option', () => {
  const p = page('settings-efb');
  const e = p.byText('Weight Units');
  const dd = p.node(e.idx);
  const order = [];
  dd.querySelector('.dropdown__trigger').addEventListener('click', () => order.push('open'));
  for (const it of dd.querySelectorAll('.dropdown-item')) it.addEventListener('click', () => order.push(it.textContent));
  assert.strictEqual(p.A.setValue(e.idx, 'Imperial - LBs'), true);
  assert.deepStrictEqual(order, ['open', 'Imperial - LBs']);
  // An option the list does not hold is refused before anything is pressed.
  order.length = 0;
  assert.strictEqual(p.A.setValue(e.idx, 'Stones'), false);
  assert.deepStrictEqual(order, []);
});

test('a one-of-several option is pressed through its label', () => {
  const p = page('throttle');
  const e = p.byText('1 AXIS');
  const label = p.node(e.idx).querySelector('.multi-options__opt-label');
  const seen = p.spy(label, ['click']);
  assert.strictEqual(p.A.clickElement(e.idx), true);
  assert.ok(seen.length >= 1);
});

test('a slider takes a number through the native setter', () => {
  const p = page('ground-wb');
  const e = p.els.find(x => x.controlType === 'range' && x.text === 'Brightness');
  const inp = p.node(e.idx);
  const seen = p.spy(inp, ['input', 'change']);
  assert.strictEqual(p.A.setValue(e.idx, '55'), true);
  assert.strictEqual(inp.value, '55');
  assert.deepStrictEqual(seen, ['input', 'change']);
});
