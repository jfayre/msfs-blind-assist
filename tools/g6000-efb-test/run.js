'use strict';
// jsdom harness for the iniBuilds Global 6000 EFB reader (MSFSBlindAssist/Resources/coherent-g6000-efb-agent.js).
// Fixtures are live captures (capture.js): the EFB root <ini-efb-global> with visible elements
// stamped data-vis="1" and data-rect="top,left,right,bottom". Anything without data-vis is hidden.
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-g6000-efb-agent.js');

function fixture(name) {
  return fs.readFileSync(path.join(__dirname, 'fixtures', name + '.html'), 'utf8');
}

// Load HTML (the EFB root's outerHTML) and the real agent into jsdom.
function loadHtml(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const doc = window.document;
  global.window = window; global.document = doc;
  // window.eval resolves bare identifiers against the Node global (a jsdom quirk Coherent GT does
  // not have): expose MutationObserver there, or the agent's observer throws and the dirty gate dies.
  global.MutationObserver = window.MutationObserver;

  const vis = el => el.getAttribute && el.getAttribute('data-vis') === '1';
  window.getComputedStyle = function (el) {
    return { display: vis(el) ? 'block' : 'none', visibility: 'visible', opacity: '1' };
  };
  window.Element.prototype.getBoundingClientRect = function () {
    const r = this.getAttribute('data-rect') || (vis(this) ? '0,0,100,20' : '0,0,0,0');
    const p = r.split(',').map(Number);
    return { top: p[0], left: p[1], right: p[2], bottom: p[3], width: p[2] - p[1], height: p[3] - p[0], x: p[1], y: p[0] };
  };

  // jsdom has no innerText. Chromium's skips hidden subtrees, breaks lines around blocks, and
  // applies CSS text-transform: the EFB's stylesheet uppercases many captions ("TIRE WEAR"), which a
  // screen reader would spell letter by letter. The emulation returns it UPPERCASED throughout, so
  // a reader that leans on innerText fails here as it would read wrongly live.
  const BLOCK = new Set(['P', 'DIV', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'LI', 'UL', 'OL', 'PRE', 'HR', 'TR', 'TABLE', 'SECTION', 'LABEL']);
  Object.defineProperty(window.HTMLElement.prototype, 'innerText', {
    configurable: true,
    get() {
      let s = '';
      (function walk(n) {
        for (const c of n.childNodes) {
          if (c.nodeType === 3) s += c.data;
          else if (c.nodeType === 1 && c.tagName === 'BR') s += '\n';
          else if (c.nodeType === 1 && vis(c)) {
            const block = BLOCK.has(c.tagName);
            if (block) s += '\n';
            walk(c);
            if (block) s += '\n';
          }
        }
      })(this);
      return s.toUpperCase();
    }
  });

  window.eval(fs.readFileSync(AGENT, 'utf8'));
  return { window, document: doc, A: window.__MSFSBA_G6000_EFB };
}

function load(name) { return loadHtml(fixture(name)); }

function parse(A) {
  const r = JSON.parse(A.scrape());
  if (!r.ok) throw new Error('scrape failed: ' + r.error);
  return r;
}

function scrape(name) { return parse(load(name).A).elements; }

// One readable line per element, for whole-page assertions and debugging.
function lines(els) {
  return els.map(e => (e.kind || ('/' + e.controlType)) + '|' + e.text + (e.value ? '=' + e.value : ''));
}

module.exports = { load, loadHtml, scrape, parse, lines, fixture };
