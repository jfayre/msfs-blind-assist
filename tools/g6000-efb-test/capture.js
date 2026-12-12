// Capture a live page of the iniBuilds Global 6000 EFB as a jsdom fixture.
//
// usage: node capture.js <EFB_1|EFB_2> <name> [tap label ...]
//
// Finds the Coherent view titled "... INI_G6000_<side>" on the MSFS debugger (127.0.0.1:19999),
// taps each label in order (the first visible element whose OWN text equals the label: pointer
// events + click(), 1.5 s apart), stamps every element of the EFB root with data-vis="1" when
// visible and data-rect="top,left,right,bottom" (the convention run.js replays), writes
// fixtures/<name>.html, then presses Back until the dashboard is showing again. It also starts by
// pressing Back, so a page left open by an earlier run is not captured by mistake.
//
// It only opens pages and tabs; tap nothing that acts on the aircraft.
'use strict';
const fs = require('fs');
const path = require('path');

const [, , side, name, ...taps] = process.argv;
if (!/^EFB_[12]$/.test(side || '') || !name) {
  console.error('usage: node capture.js <EFB_1|EFB_2> <name> [tap label ...]');
  process.exit(2);
}

async function pageId() {
  const list = await (await fetch('http://127.0.0.1:19999/pagelist.json')).json();
  const p = list.find(x => (x.title || '').indexOf('INI_G6000_' + side) >= 0);
  if (!p) throw new Error('INI_G6000_' + side + ' is not listed. Is the Global loaded?');
  return p.id;
}

// One socket for the whole run: the debugger refuses sockets opened in quick succession.
function connect(id) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket('ws://127.0.0.1:19999/devtools/inspector/' + id);
    let next = 1;
    const waiting = new Map();
    ws.onopen = () => resolve({
      evaluate(expression) {
        return new Promise((res, rej) => {
          const n = next++;
          const timer = setTimeout(() => { waiting.delete(n); rej(new Error('timeout')); }, 15000);
          waiting.set(n, { res, rej, timer });
          ws.send(JSON.stringify({ id: n, method: 'Runtime.evaluate', params: { expression, returnByValue: true } }));
        });
      },
      close() { ws.close(); }
    });
    ws.onmessage = m => {
      const d = JSON.parse(m.data);
      const w = waiting.get(d.id);
      if (!w) return;
      waiting.delete(d.id);
      clearTimeout(w.timer);
      const r = d.result && d.result.result;
      if (d.result && d.result.exceptionDetails) w.rej(new Error(JSON.stringify(d.result.exceptionDetails).slice(0, 500)));
      else w.res(r && r.value);
    };
    ws.onerror = e => reject(new Error('socket: ' + (e.message || e)));
  });
}

// ES5: this runs inside Coherent GT (Chromium 49).
const VISIBLE = 'function vis(e){var r=e.getBoundingClientRect();var cs=getComputedStyle(e);' +
  'return r.width>0&&r.height>0&&cs.visibility!=="hidden"&&cs.display!=="none"&&cs.opacity!=="0";}';

function tapScript(label) {
  return '(function(){' + VISIBLE +
    'var want=' + JSON.stringify(label) + ';' +
    'var all=document.querySelectorAll("*");var hits=[];' +
    'for(var i=0;i<all.length;i++){var e=all[i];var own="";' +
    'for(var j=0;j<e.childNodes.length;j++){if(e.childNodes[j].nodeType===3)own+=e.childNodes[j].textContent;}' +
    'if(own.replace(/\\s+/g," ").trim()===want&&vis(e))hits.push(e);}' +
    'if(!hits.length)return "no element "+want;var el=hits[0];' +
    'var r=el.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;' +
    '["pointerdown","mousedown","pointerup","mouseup"].forEach(function(t){' +
    'var E=t.indexOf("pointer")===0&&typeof PointerEvent==="function"?PointerEvent:MouseEvent;' +
    'el.dispatchEvent(new E(t,{bubbles:true,cancelable:true,clientX:x,clientY:y,button:0}));});' +
    'el.click();return "tapped "+want+" ("+hits.length+" matches)";})()';
}

const STAMP = '(function(){' + VISIBLE +
  'var root=document.querySelector("ini-efb-global")||document.body;' +
  'var all=[root].concat(Array.prototype.slice.call(root.getElementsByTagName("*")));' +
  'for(var i=0;i<all.length;i++){var e=all[i];var r=e.getBoundingClientRect();' +
  'if(vis(e)){e.setAttribute("data-vis","1");' +
  'e.setAttribute("data-rect",Math.round(r.top)+","+Math.round(r.left)+","+Math.round(r.right)+","+Math.round(r.bottom));}}' +
  // The drawings (aircraft outline, icons, synoptic lines) are most of a page's bytes and nothing
  // the reader reads: a COPY drops every SVG shape and keeps the SVG's text, which SysView's
  // system pages are drawn in.
  'var copy=root.cloneNode(true);' +
  // React sets a field's value and a switch's checked state as PROPERTIES, which outerHTML never
  // shows: write them into the COPY's attributes (never the live page's), where jsdom reads them.
  'var liveIn=root.querySelectorAll("input,textarea,select"),copyIn=copy.querySelectorAll("input,textarea,select");' +
  'for(var q=0;q<liveIn.length&&q<copyIn.length;q++){var li=liveIn[q],ci=copyIn[q];' +
  'if(li.type==="checkbox"||li.type==="radio"){if(li.checked)ci.setAttribute("checked","");else ci.removeAttribute("checked");}' +
  'else if(li.tagName==="TEXTAREA"){ci.textContent=li.value;}' +
  'else if(li.tagName==="SELECT"){for(var o=0;o<ci.options.length;o++){if(o===li.selectedIndex)ci.options[o].setAttribute("selected","");else ci.options[o].removeAttribute("selected");}}' +
  'else ci.setAttribute("value",li.value);}' +
  'var shapes=copy.querySelectorAll("svg path,svg polygon,svg polyline,svg circle,svg ellipse,svg line,svg rect,svg use,svg image,svg defs,svg clipPath,svg mask,svg linearGradient,svg radialGradient,svg filter,svg pattern");' +
  'for(var s=0;s<shapes.length;s++){if(shapes[s].parentNode)shapes[s].parentNode.removeChild(shapes[s]);}' +
  'var html=copy.outerHTML;' +
  'for(var k=0;k<all.length;k++){all[k].removeAttribute("data-vis");all[k].removeAttribute("data-rect");}' +
  'return html;})()';

const BACK = '(function(){' + VISIBLE +
  'var b=document.querySelector("button.btn--back");if(!b||!vis(b))return false;b.click();return true;})()';

const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const efb = await connect(await pageId());
  try {
    for (let i = 0; i < 4 && await efb.evaluate(BACK); i++) await sleep(1000);   // start on the dashboard
    for (const t of taps) { console.log(await efb.evaluate(tapScript(t))); await sleep(1500); }
    const html = await efb.evaluate(STAMP);
    const out = path.join(__dirname, 'fixtures', name + '.html');
    fs.mkdirSync(path.dirname(out), { recursive: true });
    fs.writeFileSync(out, html);
    console.log('wrote ' + out + ' (' + html.length + ' bytes)');
    for (let i = 0; i < 4 && await efb.evaluate(BACK); i++) await sleep(1000);
  } finally { efb.close(); }
})().catch(e => { console.error(e.message); process.exit(1); });
