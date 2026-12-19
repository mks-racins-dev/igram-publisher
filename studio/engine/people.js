/* ── персонажи: person({skin,hair,shirt,kid,long,grey,bald,tie,glasses,size,mood}) → SVG
   mood(el,'smile|sad|wow|grin') меняет лицо. Постоянные герои: начальник (bald, tie), стажёр Стёпа (glasses),
   ты (shirt жёлтая), мама, Петя, бабушка, бухгалтер Ирина. ── */
const MOUTH={smile:'M15 25q7 6 14 0',sad:'M15 29q7-5 14 0',wow:'M19.5 26a2.5 3 0 1 0 5 0a2.5 3 0 1 0-5 0',grin:'M14 24q8 9 16 0z'};
function person(o={}){const k=(o.kid?.75:1)*(o.size||1), s=o.skin||'#e0b48a', h=o.hair||'#5a3b28', c=o.shirt||'#4a5a80';
  const m=o.mood||'smile';
  return `<svg class="ppl" viewBox="0 0 44 64" width="${Math.round(200*k)}" height="${Math.round(292*k)}">
  ${o.long?`<path d="M6 20q0-17 16-17t16 17v20h-32z" fill="${h}"/>`:''}
  <path d="M4 64c1-14 8-22 18-22s17 8 18 22z" fill="${c}"/>
  ${o.tie?`<path d="M19 42h6l-1 3 2 13-4 4-4-4 2-13z" fill="${o.tie}"/><path d="M15 42l7 5 7-5" stroke="#E8ECF4" stroke-width="2" fill="none"/>`:''}
  <circle cx="22" cy="20" r="13" fill="${s}"/>
  ${o.bald?`<path d="M9 22q0-6 3-8v8zM35 22q0-6-3-8v8z" fill="${h}"/>`:`<path d="M9 18q2-13 13-13t13 13q-6-6-13-6t-13 6z" fill="${h}"/>`}
  ${o.grey?`<circle cx="22" cy="5" r="5" fill="${h}"/>`:''}
  <circle cx="17" cy="20" r="1.8" fill="#141824"/><circle cx="27" cy="20" r="1.8" fill="#141824"/>
  ${o.glasses?'<g stroke="#141824" stroke-width="1.4" fill="rgba(255,255,255,.25)"><circle cx="17" cy="20" r="4"/><circle cx="27" cy="20" r="4"/><path d="M21 20h2"/></g>':''}
  <path class="mouth" d="${MOUTH[m]}" stroke="#141824" stroke-width="2" fill="${m==='grin'?'#fff':'none'}" stroke-linecap="round"/></svg>`}
function mood(el,m){const p=el&&el.querySelector('.mouth'); if(!p)return; p.setAttribute('d',MOUTH[m]); p.setAttribute('fill',m==='grin'?'#fff':'none')}
/* конфетти: burst(контейнер) — 40 бумажек разлетаются из центра */
function burst(box,n=40){const C=['#F5C451','#6CB6FF','#4FD1C5','#E8ECF4','#E5484D'];
  for(let i=0;i<n;i++){const e=document.createElement('i'); e.className='conf';
    const a=Math.random()*Math.PI*2, r=260+Math.random()*320;
    e.style.cssText=`background:${C[i%5]};--x:${Math.cos(a)*r}px;--y:${Math.sin(a)*r-200}px;--r:${Math.random()*720}deg;animation-delay:${Math.random()*.15}s`;
    box.appendChild(e); setTimeout(()=>e.remove(),2600)}}
