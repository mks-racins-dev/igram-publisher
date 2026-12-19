/* ═══ anyone_cancode · движок эпизода ═══
   Эпизод подключает engine.css, engine.js, audio/<ep>/subs.js, описывает сцены и вызывает:
     ENGINE.boot({ ep:'002', lang:'SQL', progress:.04, keywords:['охранник',...], scenes:[...], reset(){...} })
   Сцена: { id, min, run(t,d) }. t — начало сцены (с), d — её длительность = max(min, голос + 0.35 с).
   Привязывай события к голосу долями длины: at(t + d*.45, ...).
*/
const $=s=>document.querySelector(s), $$=(s,r=document)=>[...r.querySelectorAll(s)];
let timers=[], muted=false, T0=0;
const at=(t,f)=>timers.push(setTimeout(f,t*1000));
const RENDER=location.search.includes('render');
const stage=document.getElementById('stage');
function fit(){const s=Math.min(innerWidth/1080,innerHeight/1920);stage.style.transform=`scale(${s})`}
addEventListener('resize',fit);fit();

/* ── мир серии: постоянные данные магазина «У Дома» ── */
const ROWS=[[1,'молоко','89 ₽','34'],[2,'хлеб','45 ₽','20'],[3,'кофе','349 ₽','8'],[4,'сыр','210 ₽','15'],[5,'яйца','119 ₽','40']];
const HEAD=['id','название','цена','остаток'];
function table(el,name,head,rows,cols){
  el.innerHTML=`<div class="tname">${name}</div>`+
   [head,...rows].map((r,i)=>`<div class="row ${i?'':'head'}">${cols.map((c,j)=>`<div class="c${c}">${r[j]}</div>`).join('')}</div>`).join('');
}

/* ── помощники анимации ── */
function show(sc){ $$('.scene').forEach(s=>s.classList.remove('on')); $(sc).classList.add('on'); }
function cascade(sc,from,step=.35){ $$(sc+' .a').forEach((e,i)=>at(from+i*step,()=>e.classList.add('show'))) }
function typeCode(el,html,start,cps=26){        // печать по символам, теги вставляются целиком
  const tokens=html.match(/<[^>]+>|&[a-z]+;|[\s\S]/g); let i=0;
  at(start,()=>sfx.typing());
  at(start,()=>{const iv=setInterval(()=>{ i++; el.innerHTML=tokens.slice(0,i).join('')+'<span class="cursor"></span>';
      if(i>=tokens.length)clearInterval(iv)},1000/cps); timers.push(iv)});
}
function appendCode(el,html,start,cps=26){       // допечатать к уже показанному коду (урок продолжает прошлый)
  const base=el.dataset.base||''; const tokens=html.match(/<[^>]+>|&[a-z]+;|[\s\S]/g); let i=0;
  at(start,()=>sfx.typing());
  at(start,()=>{const iv=setInterval(()=>{ i++; el.innerHTML=base+tokens.slice(0,i).join('')+'<span class="cursor"></span>';
      if(i>=tokens.length)clearInterval(iv)},1000/cps); timers.push(iv)});
}
function count(el,to,start,dur){
  at(start,()=>{const t0=performance.now();(function f(n){const k=Math.min((n-t0)/(dur*1000),1);
    el.textContent=Math.round(to*(k*k)).toLocaleString('ru-RU'); if(k<1)requestAnimationFrame(f)})(t0)});
}
const later=(ms,f)=>timers.push(setTimeout(f,ms));

/* ── звуки: файлы sfx/*.mp3 (ElevenLabs). При записи — события в консоль для render.py ── */
const SFX_VOL={whoosh:.35,pop:.25,err:.4,ding:.35,fire:.7,typing:.35};
const SFXA={}; Object.keys(SFX_VOL).forEach(n=>{const a=new Audio(`sfx/${n}.mp3`);a.preload='auto';SFXA[n]=a});
function playSfx(n){
  if(RENDER){console.log('SFX '+JSON.stringify({n,t:(performance.now()-T0)/1000,v:SFX_VOL[n]}));return}
  if(muted)return; const a=SFXA[n].cloneNode(); a.volume=SFX_VOL[n]; a.play().catch(()=>{});
}
const sfx=Object.fromEntries(Object.keys(SFX_VOL).map(n=>[n,()=>playSfx(n)]));

/* ── музыка ── */
const MUSIC=new Audio('music/bg.mp3'); MUSIC.loop=true; MUSIC.volume=0; const MUSIC_VOL=.14;
function fadeMusic(to,ms){const from=MUSIC.volume,t0=performance.now();(function f(n){const k=Math.min((n-t0)/ms,1);
  MUSIC.volume=muted?0:from+(to-from)*k; if(k<1)requestAnimationFrame(f)})(t0)}

/* ── огонь из частиц (пламя, искры, дым) на заданном canvas ── */
function makeFire(cv){
  const g=cv.getContext('2d'), W=cv.width, H=cv.height;
  function sprite(stops){const s=document.createElement('canvas');s.width=s.height=128;const c=s.getContext('2d');
    const gr=c.createRadialGradient(64,64,0,64,64,64);stops.forEach(([o,col])=>gr.addColorStop(o,col));c.fillStyle=gr;c.fillRect(0,0,128,128);return s}
  const SP=[sprite([[0,'rgba(255,255,230,1)'],[.3,'rgba(255,220,120,.8)'],[1,'rgba(255,140,30,0)']]),
            sprite([[0,'rgba(255,200,80,.9)'],[.4,'rgba(255,120,20,.55)'],[1,'rgba(200,40,0,0)']]),
            sprite([[0,'rgba(230,80,10,.7)'],[.5,'rgba(150,20,0,.35)'],[1,'rgba(80,0,0,0)']])];
  const SMOKE=sprite([[0,'rgba(60,55,60,.35)'],[1,'rgba(40,36,44,0)']]);
  let parts=[],sparks=[],smoke=[],on=false,running=false,t0=0,intensity=0,last=0;
  function emit(dt){
    const spread=Math.min((performance.now()-t0)/1600,1), x0=W-140-spread*(W-200), x1=W-90, n=Math.floor(420*dt*intensity);
    for(let i=0;i<n;i++)parts.push({x:x0+Math.random()*(x1-x0),y:H-70-Math.random()*200,vx:(Math.random()-.5)*30,vy:-(170+Math.random()*220),life:0,max:.45+Math.random()*.6,s:28+Math.random()*44,w:Math.random()*6});
    if(Math.random()<dt*40*intensity)sparks.push({x:x0+Math.random()*(x1-x0),y:H-80-Math.random()*200,vx:(Math.random()-.5)*120,vy:-(200+Math.random()*250),life:0,max:1+Math.random()});
    if(Math.random()<dt*14*intensity)smoke.push({x:x0+Math.random()*(x1-x0),y:H-300,vx:(Math.random()-.5)*20,vy:-(40+Math.random()*40),life:0,max:3,s:120});
  }
  function frame(now){
    const dt=Math.min((now-last)/1000,.05); last=now;
    intensity+=((on?1:0)-intensity)*Math.min(dt*(on?3:1.2),1); if(intensity>.02)emit(dt);
    g.clearRect(0,0,W,H);
    const gl=g.createLinearGradient(0,H,0,0);gl.addColorStop(0,`rgba(255,110,20,${.45*intensity})`);gl.addColorStop(.6,`rgba(255,60,0,${.12*intensity})`);gl.addColorStop(1,'rgba(0,0,0,0)');
    g.globalCompositeOperation='source-over';g.fillStyle=gl;g.fillRect(0,0,W,H);
    smoke=smoke.filter(p=>(p.life+=dt)<p.max);smoke.forEach(p=>{p.x+=p.vx*dt;p.y+=p.vy*dt;const k=p.life/p.max,s=p.s*(1+k*1.5);g.globalAlpha=(1-k)*.8;g.drawImage(SMOKE,p.x-s/2,p.y-s/2,s,s)});
    g.globalCompositeOperation='lighter';
    parts=parts.filter(p=>(p.life+=dt)<p.max);
    parts.forEach(p=>{const k=p.life/p.max;p.vx+=Math.sin(now/120+p.w)*60*dt;p.x+=p.vx*dt;p.y+=p.vy*dt;const s=p.s*(1-k*.8);g.globalAlpha=(1-k)*.38;g.drawImage(SP[Math.min(2,Math.floor(k*3))],p.x-s*.35,p.y-s,s*.7,s*2)});
    sparks=sparks.filter(p=>(p.life+=dt)<p.max);
    sparks.forEach(p=>{p.vy+=60*dt;p.vx+=Math.sin(now/90+p.x)*40*dt;p.x+=p.vx*dt;p.y+=p.vy*dt;g.globalAlpha=1-p.life/p.max;g.drawImage(SP[0],p.x-5,p.y-5,10,10)});
    g.globalAlpha=1;
    if(on||parts.length||smoke.length)requestAnimationFrame(frame); else {running=false;g.clearRect(0,0,W,H)}
  }
  return{start(){on=true;t0=performance.now();if(!running){running=true;last=performance.now();requestAnimationFrame(frame)}},
         stop(){on=false},reset(){on=false;parts=[];sparks=[];smoke=[];intensity=0;g.clearRect(0,0,W,H)}};
}

/* ── субтитры: тайминги слов из audio/<ep>/subs.js ── */
function subChunks(words){
  const out=[];let cur=[];
  words.filter(w=>/[\p{L}\p{N}*]/u.test(w.w)).forEach(w=>{cur.push(w);
    if(/[.,!?…:;]["»]?$/.test(w.w)||cur.length>=3){out.push(cur);cur=[]}});
  if(cur.length)out.push(cur); return out;
}
function subWord(w,kw){
  const clean=w.replace(/^…/,'').replace(/[.,;:]+$/,'').replace(/…$/,'');
  const low=clean.toLowerCase().replace(/[«»"]/g,'');
  const hot=/[A-Za-z*]/.test(clean)||kw.some(k=>low.startsWith(k));
  return hot?`<em>${clean}</em>`:clean;
}
function scheduleSubs(id,st,kw){
  const words=(window.SUBS||{})[id]; if(!words)return;
  const box=$('#subs'), ch=subChunks(words);
  ch.forEach((c,i)=>{
    at(st+c[0].s,()=>{box.innerHTML=`<div class="chunk">${c.map(w=>subWord(w.w,kw)).join(' ')}</div>`});
    const end=c[c.length-1].e+.3, next=ch[i+1]?ch[i+1][0].s:Infinity;
    if(end<next) at(st+end,()=>{box.innerHTML=''});
  });
}

/* ── запуск эпизода ── */
const ENGINE={boot(cfg){
  const lvl=cfg.progress??.02;
  stage.insertAdjacentHTML('afterbegin',`<div id="timer"></div>
    <div class="top"><div class="logo"><i>a!</i><span>anyone_<b>cancode</b></span></div><div class="ep"><span>${cfg.lang||'SQL'}</span> · #${cfg.ep}</div></div>
    <div class="path"><div class="labels"><span class="cur">● JUNIOR</span><span>MIDDLE</span><span>SENIOR</span></div>
      <div class="bar"><div class="fill" style="width:${lvl*100}%"></div><div class="dot" style="left:${lvl*100}%"></div></div></div>
    <div id="subs"></div>`);
  document.body.insertAdjacentHTML('beforeend',`<div id="ctrl"><button id="replay">↻ заново</button><button id="mute">🔊 звук</button></div>
    <div id="start"><div>… ЗАГРУЗКА</div></div>`);
  const AUDIO={}; cfg.scenes.forEach(s=>{const a=new Audio(`audio/${cfg.ep}/${s.id}.mp3`);a.preload='auto';AUDIO[s.id]=a});
  const len=id=>{const d=AUDIO[id].duration;return isFinite(d)?d:0};
  const dur=s=>Math.max(s.min,len(s.id)+.35);
  const kw=(cfg.keywords||[]).map(k=>k.toLowerCase());

  function play(){
    timers.forEach(t=>{clearTimeout(t);clearInterval(t)}); timers=[];
    Object.values(AUDIO).forEach(a=>{a.pause();a.currentTime=0});
    MUSIC.currentTime=0; MUSIC.volume=0; MUSIC.play().then(()=>fadeMusic(MUSIC_VOL,1500)).catch(()=>{});
    $$('.show').forEach(e=>e.classList.remove('show'));
    $$('.pulse,.err,.good,.gone').forEach(e=>e.classList.remove('pulse','err','good','gone'));
    $('#subs').innerHTML=''; cfg.reset&&cfg.reset(); T0=performance.now();
    let t=0;
    cfg.scenes.forEach(s=>{const st=t,d=dur(s);
      at(st,()=>{show('#'+s.id); sfx.whoosh(); AUDIO[s.id].currentTime=0; AUDIO[s.id].play().catch(()=>{})});
      scheduleSubs(s.id,st,kw); s.run(st,d); t+=d});
    const tm=$('#timer'); tm.style.transition='none'; tm.style.width='0';
    requestAnimationFrame(()=>{tm.style.transition=`width ${t}s linear`;tm.style.width='100%'});
    at(t-1.5,()=>fadeMusic(0,2500)); if(!RENDER) at(t+1.5,play);
  }
  $('#replay').onclick=play;
  $('#mute').onclick=()=>{muted=!muted;Object.values(AUDIO).forEach(a=>a.muted=muted);MUSIC.muted=muted;$('#mute').textContent=muted?'🔇 без звука':'🔊 звук'};
  Promise.all([document.fonts.ready,...Object.values(AUDIO).map(a=>new Promise(r=>{
    if(a.readyState>=1)r(); a.addEventListener('loadedmetadata',r,{once:true}); a.addEventListener('error',r,{once:true}); setTimeout(r,3000)}))])
  .then(()=>{
    if(RENDER){ $('#start').remove(); $('#ctrl').remove(); muted=true; Object.values(AUDIO).forEach(a=>a.muted=true); MUSIC.muted=true;
      const offs=[];let t=0;cfg.scenes.forEach(s=>{offs.push([s.id,t]);t+=dur(s)});
      console.log('RENDER_START '+JSON.stringify({offs,total:t})); play(); return; }
    $('#start div').textContent='▶ СМОТРЕТЬ СО ЗВУКОМ'; $('#start').onclick=()=>{$('#start').remove();play()};
  });
}};
