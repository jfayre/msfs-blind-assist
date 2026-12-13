'use strict';
// Saves the FMS pane of the Global's pedestal display (display 4) as a test fixture.
//   node capture-du.js <name>          -> fixtures/fms-<name>.html
// The display units are not reliably listed by the Coherent debugger, so this talks to them the way
// BA does: over the aircraft's synced EventBus, from any listed non-EFB Global view, to BA's display
// package (msfsba_du_req / msfsba_du_resp). It works with the prototype package (op 'eval') and with
// the loader package (op 'install' of a one-function reader, then op 'call').
// Close BA's FMS window first: Coherent allows one socket per view.
const fs = require('fs');
const path = require('path');

const name = process.argv[2];
if (!name) { console.error('usage: node capture-du.js <name>'); process.exit(1); }

// Runs inside display 4: the pane holding the FMS page, with the open pop-ups, as markup.
const CAPTURE = "(function(){var s=document.querySelector('.fms-page-section.active');" +
  "var pane=s?s.closest('.mfw-pane'):document.querySelector('.mfw-pane');" +
  "return pane?pane.outerHTML:'';})()";

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }

async function views() {
  const res = await fetch('http://127.0.0.1:19999/pagelist.json');
  const list = await res.json();
  return list.filter(v => /INI_G6000_/.test(v.title || '') && !/INI_G6000_EFB/.test(v.title || ''));
}

function evalIn(id, expression) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(`ws://127.0.0.1:19999/devtools/inspector/${id}`);
    const timer = setTimeout(() => { ws.close(); reject(new Error('timeout')); }, 10000);
    ws.onopen = () => ws.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { expression, returnByValue: true } }));
    ws.onmessage = m => {
      const d = JSON.parse(m.data);
      if (d.id !== 1) return;
      clearTimeout(timer); ws.close();
      const r = d.result && d.result.result;
      resolve(r ? r.value : undefined);
    };
    ws.onerror = e => { clearTimeout(timer); reject(new Error('socket error')); };
  });
}

const RELAY = `(function(){
  var bus=null,all=document.querySelectorAll('*');
  for(var i=0;i<all.length;i++){if(all[i].eventBus){bus=all[i].eventBus;break;}}
  if(!bus) return 'no bus';
  if(!window.__capDu){window.__capDu={hello:{},resp:{}};
    bus.getSubscriber().on('msfsba_du_hello').handle(function(h){window.__capDu.hello[h.idx]=h;});
    bus.getSubscriber().on('msfsba_du_resp').handle(function(r){window.__capDu.resp[r.reqId]=r;});}
  return 'ok';})()`;

function send(op, arg) {
  return `(function(){var bus=null,all=document.querySelectorAll('*');
    for(var i=0;i<all.length;i++){if(all[i].eventBus){bus=all[i].eventBus;break;}}
    var h=window.__capDu.hello[4]; if(!h) return '';
    var id='cap'+Date.now()+Math.floor(Math.random()*1e6);
    bus.getPublisher().pub('msfsba_du_req',{to:h.uid,reqId:id,op:${JSON.stringify(op)},arg:${JSON.stringify(arg)},max:2000000},true,false);
    return id;})()`;
}

const take = id => `(function(){var r=window.__capDu.resp[${JSON.stringify(id)}];return r?JSON.stringify(r):'';})()`;

async function ask(view, op, arg) {
  const id = await evalIn(view, send(op, arg));
  if (!id) throw new Error('display 4 has not said hello (is BA\'s display package installed and the sim restarted?)');
  for (let i = 0; i < 20; i++) {
    await sleep(250);
    const raw = await evalIn(view, take(id));
    if (raw) return JSON.parse(raw);
  }
  throw new Error('no reply from display 4');
}

(async () => {
  const vs = await views();
  if (!vs.length) throw new Error('no non-EFB Global view is listed');
  let pick = null;
  for (const v of vs) {
    try { if (await evalIn(v.id, RELAY) === 'ok') { pick = v; break; } } catch (e) { /* held by another program */ }
  }
  if (!pick) throw new Error('no listed Global view has the aircraft\'s bus');
  const view = pick.id;
  vs[0] = pick;
  await sleep(2500); // a hello every 2 s
  let r = await ask(view, 'eval', CAPTURE);
  if (!r.ok && /unknown op/.test(String(r.result))) {
    await ask(view, 'install', '({version:"capture",capture:function(){return ' + CAPTURE + ';}})');
    r = await ask(view, 'call', { fn: 'capture', args: [] });
  }
  if (!r.ok || !r.result) throw new Error('capture failed: ' + r.result);
  const out = path.join(__dirname, 'fixtures', 'fms-' + name + '.html');
  // Drawing paths are most of the bytes and the reader never reads them.
  const html = String(r.result).replace(/<svg[\s\S]*?<\/svg>/g, '<svg></svg>');
  fs.writeFileSync(out, '<!DOCTYPE html><html><body>' + html + '</body></html>\n');
  console.log('saved ' + out + ' (' + r.result.length + ' chars) via ' + vs[0].title);
})().catch(e => { console.error(e.message); process.exit(1); });
