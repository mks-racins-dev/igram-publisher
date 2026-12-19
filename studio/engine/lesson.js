/* ═══ anyone_cancode · конструктор урока ═══
   Типовые сцены собираются из описания, вручную пишется только сцена-метафора (type:'custom').
   LESSON({ep, progress, keywords, scenes:[...]})

   Типы сцен (у всех: id, min):
   bridge: {prev, code, table, answers, right, answerText}             — ответ на задачу прошлого урока
   boss:   {title, text, chips:[[код, подпись],...]}                   — просьба начальника → проблема
   code:   {title, sub, code, add, addAt, table, steps:[...], result}  — механика
           шаги: {at, hot:[i]} {at, keep:[i]} (остальные краснеют и схлопываются) {at, sort:[i...]}
                 {at, title:'результат'} {at, result:true} {at, sound}
   trap:   {title?, rule, bad, why, good}                              — сначала правило, потом ошибка, потом как надо
   final:  {lines:[html], sub}                                         — итог
   task:   {code, table, answers, next:{num, html}}                    — задача дня + анонс
   custom: {title, sub, html, run(t,d)}                                — метафора, рисуется вручную
   cards:  {title, sub, items:[[слева, справа]], note, steps:[{at, i:[..], cls:'on|off|hot', text:[..], sound, gap}]}
           — ряд карточек; шаг меняет правый текст и состояние (on = жёлтое окно, off = красное и гаснет)

   code в описании — обычный SQL: \n перенос, [[новое]] жёлтым, {{старое}} приглушённо.
   table: {name, head:[...], rows:[[...]], grid:'2fr 1.3fr', mini:true}
*/

/* ── мир магазина «У Дома» ── */
const DB={
  товары:{head:['id','название','цена','остаток'],rows:ROWS},
  покупатели:{head:['id','имя','город','телефон'],rows:[[1,'Аня','Москва','+7 901'],[2,'Борис','Казань','NULL'],[3,'Вика','Москва','+7 905'],[4,'Глеб','Сочи','NULL'],[5,'Даша','Казань','+7 909']]},
  поставщики:{head:['id','имя','город'],rows:[[1,'Молкомбинат','Казань'],[2,'Хлебзавод','Москва']]},
  чеки:{head:['id','покупатель_id','дата','сумма'],rows:[[1,1,'01.12','420'],[2,3,'01.12','89'],[3,1,'02.12','1 210'],[4,5,'03.12','349'],[5,2,'03.12','164']]},
};

/* ── подсветка SQL ── */
const KW=new Set('OVER PARTITION CASE WHEN THEN ELSE END COALESCE ROW_NUMBER RANK LAG LEAD UPPER LOWER LENGTH EXTRACT DAY MONTH UNION ALL FULL EXISTS WITH INDEX EXPLAIN ANALYZE BEGIN COMMIT ROLLBACK UNIQUE CHECK VIEW GET EXPIRE SELECT FROM WHERE AND OR NOT ORDER BY ASC DESC LIMIT DISTINCT LIKE IN BETWEEN IS NULL COUNT SUM AVG MIN MAX GROUP HAVING AS INSERT INTO VALUES UPDATE SET DELETE JOIN LEFT RIGHT INNER OUTER ON PRIMARY FOREIGN KEY REFERENCES CREATE TABLE INT INTEGER TEXT VARCHAR DATE DECIMAL'.split(' '));
const TABLES=new Set(Object.keys(DB).concat(['продажи','результат']));
const esc=s=>s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
function sql(src){
  let out='';
  src.split(/(\[\[|\]\]|\{\{|\}\})/).forEach(part=>{
    if(part==='[[')return out+='<span class="new">'; if(part==='{{')return out+='<span class="old">';
    if(part===']]'||part==='}}')return out+='</span>';
    part.replace(/('[^']*')|([A-Za-z_][A-Za-z_0-9]*)|([А-Яа-яЁё_]+)|(\n)|([\s\S])/g,(m,str,lat,cyr,nl,other)=>{
      if(str)out+=`<span class="str">${esc(str)}</span>`;
      else if(lat)out+=KW.has(lat.toUpperCase())?`<span class="kw">${lat}</span>`:`<span class="id">${lat}</span>`;
      else if(cyr)out+=TABLES.has(cyr)?`<span class="tb">${cyr}</span>`:`<span class="id">${cyr}</span>`;
      else if(nl)out+='<br>'; else out+=esc(other);
    });
  });
  return out;
}

/* ── блоки разметки ── */
const BOSS='<svg width="44" height="44" viewBox="0 0 44 44"><circle cx="22" cy="15" r="9" fill="#e0b48a"/><path d="M6 42c2-10 9-15 16-15s14 5 16 15z" fill="#4a5a80"/><path d="M22 27l-3 5 3 10 3-10z" fill="#F5C451"/></svg>';
const head=(title,sub)=>`<div class="a"><h1>${title}</h1><div class="uline"></div>${sub?`<div class="sub">${sub}</div>`:''}</div>`;
const codeBox=(html,id='',style='')=>`<div class="code a" ${id?`id="${id}"`:''} style="${style}"><div class="dots"><i></i><i></i><i></i></div><div class="src">${html}</div></div>`;
function tableHTML(tb,id){
  const g=tb.grid||'1fr '.repeat(tb.head.length);
  return `<div class="tcard ${tb.mini!==false?'mini':''} a" id="${id}" style="--g:${g}"><div class="tname">${tb.name}</div>`+
    [tb.head,...tb.rows].map((r,i)=>`<div class="row ${i?'':'head'}" style="grid-template-columns:var(--g)">${r.map(v=>`<div${v==='NULL'?' class="null"':''}>${v}</div>`).join('')}</div>`).join('')+'</div>';
}
const answers=(a,id)=>`<div class="answer a" id="${id}">${a.map(x=>`<div>${x}</div>`).join('')}</div>`;

/* ── анимации таблиц ── */
const rowsOf=el=>$$('.row:not(.head)',el);
function keepRows(el,keep){
  rowsOf(el).forEach((r,i)=>r.classList.add(keep.includes(i)?'keep':'cut'));
  later(700,()=>$$('.row.cut',el).forEach(r=>r.classList.add('collapse')));
}
function sortRows(el,order){            // FLIP: строки плавно меняются местами
  const rows=rowsOf(el), before=rows.map(r=>r.getBoundingClientRect().top), S=stage.getBoundingClientRect().width/1080;
  order.forEach(i=>el.appendChild(rows[i]));
  rows.forEach((r,i)=>{const dy=(before[i]-r.getBoundingClientRect().top)/S;
    r.style.transition='none'; r.style.transform=`translateY(${dy}px)`;
    requestAnimationFrame(()=>requestAnimationFrame(()=>{r.style.transition='transform .9s cubic-bezier(.65,0,.35,1)'; r.style.transform=''}))});
}

function flipOrder(box,order){         // FLIP по горизонтали: коробки на полке меняются местами
  const kids=[...box.children], before=kids.map(k=>k.getBoundingClientRect().left), S=stage.getBoundingClientRect().width/1080;
  order.forEach(i=>box.appendChild(kids[i]));
  kids.forEach((k,i)=>{const dx=(before[i]-k.getBoundingClientRect().left)/S; k.style.transition='none'; k.style.transform=`translateX(${dx}px)`;
    requestAnimationFrame(()=>requestAnimationFrame(()=>{k.style.transition='transform 1.1s cubic-bezier(.65,0,.35,1)'; k.style.transform=''}))});
}
const boxes=(items,cls='')=>items.map(([n,v])=>`<div class="bx2 ${cls}"><b>${n}</b><span>${v}</span></div>`).join('');
const plainTable=(name,head,rows,grid)=>`<div class="tcard mini a" style="margin-top:50px;--g:${grid}"><div class="tname">${name}</div>`+
  [head,...rows].map((r,i)=>`<div class="row ${i?'':'head'}" style="grid-template-columns:var(--g)">${r.map(v=>`<div${v==='NULL'?' class="null"':''}>${v}</div>`).join('')}</div>`).join('')+'</div>';

/* ── сборка ── */
function LESSON(cfg){
  const box=document.getElementById('stage'); const resets=[], scenes=[];
  cfg.scenes.forEach(s=>{
    let html='', run=null, min=s.min;
    const sec=(inner,style='')=>`<section class="scene" id="${s.id}" style="${style}">${inner}</section>`;
    if(s.type==='bridge'){
      html=sec(head('В прошлый <em>раз</em>',`Задача дня · урок #${s.prev}`)+codeBox(sql(s.code),'','margin-top:24px;padding:24px 36px;min-height:0;font-size:40px')+
        (s.table?tableHTML(s.table,s.id+'_t'):'')+answers(s.answers,s.id+'_a')+`<div class="cap fade" id="${s.id}_c" style="margin-top:20px">Ответ: <em>${s.answerText}</em> ✓</div>`);
      run=(t,d)=>{cascade('#'+s.id,t+.2,.3);
        if(s.table&&s.hot) at(t+d*.25,()=>{rowsOf($('#'+s.id+'_t')).forEach((r,i)=>s.hot.includes(i)&&r.classList.add('hot')); sfx.pop()});
        at(t+d*.38,()=>{$$('#'+s.id+'_a div').forEach((e,i)=>e.classList.add(i==s.right?'right':'wrong')); sfx.ding(); $('#'+s.id+'_c').classList.add('show')})};
      resets.push(()=>{$$('#'+s.id+'_a div').forEach(e=>e.classList.remove('right','wrong')); $$('#'+s.id+' .row').forEach(r=>r.classList.remove('hot'))});
    }
    else if(s.type==='boss'){
      html=sec(head(s.title)+`<div class="msg a"><div class="ava">${BOSS}</div><div><b>Начальник</b><span>${s.text}</span></div></div>`+
        (s.chips?`<div class="conds">${s.chips.map((c,i)=>(i?'<div class="plus a">+</div>':'')+`<div class="chip a"><b>${esc(c[0])}</b><span>${c[1]}</span></div>`).join('')}</div>`:'')+
        (s.html||''));
      run=(t,d)=>{const els=$$('#'+s.id+' .a'); els.forEach((e,i)=>at(t+.2+(i<2?i*.35:d*(.35+(i-2)*.12)),()=>{e.classList.add('show'); i>1&&sfx.pop()}))};
    }
    else if(s.type==='code'){
      const base=sql(s.code||''), tid=s.id+'_t';
      html=sec(head(s.title,s.sub)+codeBox('',s.id+'_code','margin-top:30px')+(s.table?tableHTML(s.table,tid):'')+
        (s.result?`<div class="resbox fade" id="${s.id}_r">${s.result}</div>`:''));
      resets.push(()=>{const src=$('#'+s.id+'_code .src'); src.innerHTML=s.add?base:''; src.dataset.base=base;
        if(s.table){$('#'+tid).outerHTML=tableHTML(s.table,tid); }});
      run=(t,d)=>{cascade('#'+s.id,t+.2,.4);
        const src=()=>$('#'+s.id+'_code .src');
        if(s.add) appendCode(src(),sql(s.add),t+d*(s.addAt??.15)); else typeCode(src(),base,t+d*(s.addAt??.1));
        (s.steps||[]).forEach(st=>at(t+d*st.at,()=>{const tb=$('#'+tid);
          if(st.hot){rowsOf(tb).forEach((r,i)=>st.hot.includes(i)&&r.classList.add('hot')); sfx.pop()}
          if(st.keep){keepRows(tb,st.keep); sfx.whoosh()}
          if(st.sort){sortRows(tb,st.sort); sfx.whoosh()}
          if(st.title){tb.querySelector('.tname').textContent=st.title; tb.classList.add('pulse'); sfx.ding()}
          if(st.result){$('#'+s.id+'_r').classList.add('show'); sfx.ding()}
          if(st.fn)st.fn(tb);
        }))};
    }
    else if(s.type==='trap'){
      html=sec(head(s.title||'Ошибка <em>новичка</em>')+`<div class="cap a" style="margin-top:6px">${s.rule}</div>`+
        codeBox(sql(s.bad)+'<div class="mark r">✕</div>',s.id+'_bad','margin-top:36px')+`<div class="why" id="${s.id}_why">${s.why}</div>`+
        codeBox(sql(s.good)+'<div class="mark" style="color:var(--acc)">✓</div>',s.id+'_good','margin-top:24px'));
      run=(t,d)=>{const els=$$('#'+s.id+' .a'); [0,.04,.28,.7].forEach((k,i)=>els[i]&&at(t+.2+d*k,()=>els[i].classList.add('show')));
        at(t+d*.48,()=>{$('#'+s.id+'_bad').classList.add('err'); $('#'+s.id+'_why').classList.add('show'); sfx.err()});
        at(t+d*.78,()=>{$('#'+s.id+'_good').classList.add('good','pulse'); sfx.ding()})};
      resets.push(()=>$('#'+s.id+'_why').classList.remove('show'));
    }
    else if(s.type==='final'){
      html=sec(s.lines.map((l,i)=>`<div class="big a" style="${i?'margin-top:30px':''}">${l}</div>`).join('')+'<div class="uline a"></div>'+(s.sub?`<div class="sub a">${s.sub}</div>`:''),'justify-content:center');
      run=t=>cascade('#'+s.id,t+.2,.5);
    }
    else if(s.type==='task'){
      html=sec(head('Задача <em>дня</em>',s.question||'Сколько строк вернёт запрос?')+codeBox(sql(s.code),'','margin-top:20px;padding:22px 36px;min-height:0;font-size:40px')+
        (s.table?tableHTML(s.table,s.id+'_t'):'')+answers(s.answers,s.id+'_a').replace('class="answer a"','class="answer a" style="margin-top:16px"')+
        `<div class="next a" style="margin-top:18px;padding:14px"><div class="t">ЗАВТРА · #${s.next.num}</div><div class="v">${s.next.html}</div></div>`);
      run=t=>cascade('#'+s.id,t+.2,.4);
    }
    else if(s.type==='cards'){
      const it=s.items, R=i=>$$('#'+s.id+' .cd')[i];
      html=sec(head(s.title,s.sub)+'<div class="cds">'+it.map(([l,r])=>`<div class="cd a"><span>${l}</span><div class="w">${r??''}</div></div>`).join('')+
        (s.note?`<p class="a">${s.note}</p>`:'')+'</div>');
      resets.push(()=>it.forEach(([l,r],i)=>{const e=R(i); e.classList.remove('on','off','hot'); e.querySelector('.w').innerHTML=r??''}));
      run=(t,d)=>{cascade('#'+s.id,t+.2,.25);
        (s.steps||[]).forEach(st=>(st.i||[]).forEach((i,k)=>at(t+d*(st.at+k*(st.gap??.06)),()=>{const e=R(i);
          if(st.cls)e.classList.add(st.cls); if(st.text)e.querySelector('.w').innerHTML=st.text[k];
          ({err:sfx.err,ding:sfx.ding,whoosh:sfx.whoosh}[st.sound]||sfx.pop)()})))};
    }
    else if(s.type==='custom'){
      html=sec((s.title?head(s.title,s.sub):'')+s.html, s.style||'');
      run=s.run; s.reset&&resets.push(s.reset);
    }
    box.insertAdjacentHTML('beforeend',html);
    scenes.push({id:s.id,min,run});
  });
  ENGINE.boot({ep:cfg.ep,lang:cfg.lang||'SQL',progress:cfg.progress,keywords:cfg.keywords,scenes,
    reset(){resets.forEach(f=>f()); cfg.reset&&cfg.reset()}});
}
