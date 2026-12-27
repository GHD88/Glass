'use strict';
const $=s=>document.querySelector(s), all=s=>[...document.querySelectorAll(s)];
const root=document.documentElement;
const symbol=k=>'<i aria-hidden="true">'+(icons[k]||icons.globe)+'</i>';
icons.house='<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linejoin="round"><path d="M3 10 12 3 21 10V21H3ZM9 21V13H15V21"/></svg>';
for(const el of all('[data-icon]'))el.outerHTML=symbol(el.dataset.icon);

const themes=[
  ['Violet','#ac72ff','#261940','#ece5ff',0],
  ['Ocean','#498aff','#112544','#deefff',-48],
  ['Emerald','#16b984','#082b24','#ddf8ef',-126],
  ['Rose','#fc5a9f','#371427','#ffdfed',54],
  ['Orange','#ff862b','#372116','#ffead6',115],
  ['Lagoon','#21bfce','#0c2e3b','#dbf8fc',-85],
  ['Ruby','#dd325e','#3d1025','#ffe2e7',76]
];
const demo=$('.browser'),mockMenu=$('.mock-menu'),swatches=$('.swatches');
let colorIndex=0;
swatches.innerHTML=themes.map(([name,color])=>'<button aria-label="Тема '+name+'"><b style="--color:'+color+'">'+symbol('check')+'</b>'+name+'</button>').join('');
const choices=all('.swatches button');
function theme(n){
  colorIndex=n;
  const [name,accent,surface,tone,hue]=themes[n];
  const src=name+(n<5?'.webp':'.svg');
  for(const [key,value] of Object.entries({accent,surface,tone,bg:'url('+src+')'}))root.style.setProperty('--'+key,value);
  choices.forEach((b,i)=>b.setAttribute('aria-pressed',i===n));
  for(const logo of all('.tabbar img,.mini-window img[src="glass.svg"]'))logo.style.filter='hue-rotate('+hue+'deg)';
  if(!paused)for(const box of all('.mini-bg,.home'))box.animate([{opacity:.7},{opacity:1}],{duration:420});
}
choices.forEach((b,i)=>b.onclick=()=>theme(i));
$('#palette').onclick=()=>{privateMode(false);theme((colorIndex+1)%themes.length)};
function privateMode(enabled){
  demo.classList.toggle('private',enabled);
  $('#incog').setAttribute('aria-pressed',enabled);
  $('.private-note').hidden=!enabled;
}
$('#incog').onclick=()=>privateMode(!demo.classList.contains('private'));
const quick=[['YouTube','https://www.youtube.com/'],['Google','https://www.google.com/'],['Notion','https://www.notion.com/'],['GitHub','https://github.com/']];
$('.shortcuts').innerHTML=quick.map(([name])=>'<button class="'+name.toLowerCase()+'"><span>'+symbol(name.toLowerCase())+'</span>'+name+'</button>').join('');
const groups=[['Игры','gamepad-2','steam','youtube','twitch'],['Работа','briefcase-business','notion','gmail','googlecalendar'],['Покупки','shopping-bag','amazon','nike','star']];
$('.group-list').innerHTML=groups.map(([name,icon,...sites])=>'<button data-tour="2"><strong>'+symbol(icon)+name+'</strong><span>'+sites.map(symbol).join('')+'</span></button>').join('');
function showTime(){
  const time=new Date();
  $('time').textContent=time.toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit'});
  $('#today').textContent=time.toLocaleDateString('ru-RU',{weekday:'short',day:'numeric',month:'long'});
}
showTime();setInterval(showTime,30000);
let tabs=[1], active=1, serial=1;
function renderTabs(){
  $('.tabset').innerHTML=tabs.map(id=>'<div class="tab '+(active===id?'on':'')+'"><button aria-pressed="'+(active===id)+'">'+symbol('house')+'<span>Новая вкладка'+(id===1?'':' '+id)+'</span></button><button aria-label="Закрыть вкладку '+id+'">'+symbol('x')+'</button></div>').join('');
  all('.tab').forEach((el,i)=>{
    el.firstChild.onclick=()=>{active=tabs[i];renderTabs()};
    el.lastChild.onclick=()=>{
      const [old]=tabs.splice(i,1);
      if(!tabs.length)tabs=[1];
      if(active===old)active=tabs[Math.min(i,tabs.length-1)];
      renderTabs();
    };
  });
  $('#addTab').disabled=tabs.length>=4;
}
$('#addTab').onclick=()=>{
  active=++serial;tabs.push(active);renderTabs();
  if(!paused)$('.tab.on').animate([{transform:'translateY(25px)',opacity:0},{transform:'none',opacity:1}],{duration:340,easing:'ease-out'});
};
renderTabs();
const search=$('.search input'),results=$('.results');
const entries=[['Разделить экран · Дуэт','features','разделить дуэт страницы окно две вкладки',0],
 ['Черновик ИИ · ChatGPT и Gemini','features','чат искусственный интеллект нейросеть',1],
 ['Группы вкладок','features','папки вкладки поездка',2],
 ['Сменить тему','themes','тема цвета обои оформление фон violet orange rose ruby emerald ocean lagoon'],
 ['Режим инкогнито','privacy','история защита приватность обсидиан'],
 ['Установка и обновления','faq','настройки скачать вопросы windows загрузка расширения']];
function suggest(){
  const q=search.value.toLowerCase().trim();
  const matches=entries.filter(a=>a.join(' ').toLowerCase().includes(q));
  results.innerHTML=matches.map(([title,to,,step])=>'<a href="#'+to+'" '+(step!=null?'data-select="'+step+'"':'')+'>'+title+'</a>').join('')||'<p>Попробуйте «темы» или «ИИ»</p>';
  results.hidden=false;
}
search.onfocus=search.oninput=suggest;
$('.search').onsubmit=e=>{e.preventDefault();if(results.hidden)suggest();results.querySelector('a')?.click()};
$('.search').onfocusout=e=>{if(!e.currentTarget.contains(e.relatedTarget))results.hidden=true};
results.onclick=e=>{const a=e.target.closest('a');if(!a)return;if(a.dataset.select)tour(+a.dataset.select);results.hidden=true;search.value=''};
function more(show){mockMenu.hidden=!show;$('#more').setAttribute('aria-expanded',show)}
$('#more').onclick=()=>more(mockMenu.hidden);
function menu(show){$('#nav').classList.toggle('open',show);$('#menu').setAttribute('aria-expanded',show)}
$('#menu').onclick=()=>menu(!$('#nav').classList.contains('open'));
document.addEventListener('click',e=>{
  if(!e.target.closest('#menu'))menu(false);
  if(!e.target.closest('#more'))more(false);
  if(!e.target.closest('.search'))results.hidden=true;
});
document.addEventListener('keydown',e=>{if(e.key==='Escape'){more(false);menu(false);results.hidden=true}});
function tour(n){
  $('.stage').dataset.step=n;
  all('.choices button').forEach((b,i)=>{
    b.setAttribute('aria-expanded',n===i);
    b.lastElementChild.outerHTML=symbol(n===i?'minus':'plus');
  });
}
all('[data-tour]').forEach(b=>b.onclick=()=>{
  tour(+b.dataset.tour);
  if(!b.closest('.choices'))$('#features').scrollIntoView();
});
$('.duet input').oninput=e=>$('.duet').style.setProperty('--divider',e.target.value+'%');
all('.draft div button').forEach(b=>b.onclick=()=>all('.draft div button').forEach(x=>x.setAttribute('aria-pressed',x===b)));
$('.copy').onclick=async()=>{
  const text=$('.draft textarea');
  try{await navigator.clipboard.writeText(text.value);$('.copy').textContent='Скопировано'}
  catch{text.select();$('.copy').textContent='Выделено · Ctrl+C'}
  setTimeout(()=>$('.copy').innerHTML=symbol('copy')+'Копировать',1800);
};
$('.reopen').setAttribute('aria-expanded','true');
$('.reopen').onclick=()=>{
  $('.pages').hidden=!$('.pages').hidden;
  $('.reopen').setAttribute('aria-expanded',!$('.pages').hidden);
};
all('.pages button').forEach((b,i)=>b.onclick=()=>{tour(i===2?1:0);if(i!==2){const bar=$('.duet input');bar.value=i?34:66;bar.dispatchEvent(new Event('input'))}});
const modal=$('#modal');
const feedbackTypes=new Set(['image/png','image/jpeg','image/webp']);
const feedbackErrors={
  400:'Сервер не принял отзыв. Проверьте текст и формат файла: PNG, JPEG или WebP.',
  413:'Скриншот слишком большой. Прикрепите файл до 4 МБ.',
  429:'Слишком много попыток. Подождите несколько минут или напишите по почте.',
  503:'Отправка отзывов сейчас недоступна. Попробуйте позже или напишите по почте.'
};
let feedbackPanel;
async function submitFeedback(e){
  e.preventDefault();
  const form=e.currentTarget, status=form.querySelector('[role=status]'),button=form.querySelector('[type=submit]');
  if(button.disabled)return;
  const input=form.querySelector('textarea'),attachment=form.querySelector('input[type=file]');
  const text=input.value.trim(),file=attachment.files[0];
  if(!text||text.length>2500){status.textContent='Введите текст отзыва, от 1 до 2500 символов.';input.focus();return}
  if(file?.size>4*1024*1024){status.textContent=feedbackErrors[413];attachment.focus();return}
  if(file&&(!file.size||!feedbackTypes.has(file.type))){status.textContent='Выберите непустой файл PNG, JPEG или WebP.';attachment.focus();return}
  button.disabled=attachment.disabled=input.readOnly=true;
  status.textContent='Отправляем… Сервер может просыпаться, подождите подтверждения.';
  let image=null;
  try{
    if(file) image=await new Promise((ok,no)=>{
      const reader=new FileReader();reader.onload=()=>ok(reader.result);reader.onerror=reader.onabort=no;reader.readAsDataURL(file);
    });
  }catch{
    status.textContent='Не удалось прочитать файл. Выберите его заново или отправьте отзыв без скриншота.';
    button.disabled=attachment.disabled=input.readOnly=false;
    return;
  }
  const controller=new AbortController();
  const deadline=setTimeout(()=>controller.abort(),75000);
  try{
    const res=await fetch('/api/feedback',{method:'POST',headers:{'Content-Type':'application/json','Accept':'application/json'},body:JSON.stringify({text,image}),signal:controller.signal});
    if(!res.ok){
      status.textContent=feedbackErrors[res.status]||'Сервер не подтвердил отправку. Попробуйте позже или напишите по почте.';
      return;
    }
    const result=await res.json();
    if(result?.ok!==true)throw Error('Missing receipt');
    form.reset();status.textContent='Спасибо! Отзыв отправлен.';
  }catch{
    status.textContent='Не удалось подтвердить отправку. Текст сохранён в форме; проверьте соединение или напишите по почте.';
  }finally{clearTimeout(deadline);button.disabled=attachment.disabled=input.readOnly=false}
}
function openDialog(id){
  const content=$('#content');
  if(id==='feedback'){
    if(!feedbackPanel){
      feedbackPanel=document.createElement('div');
      feedbackPanel.append($('#feedback').content.cloneNode(true));
      feedbackPanel.querySelector('[data-feedback]').addEventListener('submit',submitFeedback);
    }
    if(!content.contains(feedbackPanel))content.replaceChildren(feedbackPanel);
  }else content.replaceChildren($('#'+id).content.cloneNode(true));
  if(!modal.open)modal.showModal();
  modal.scrollTop=0;
}
all('[data-dialog]').forEach(b=>b.onclick=()=>openDialog(b.dataset.dialog));
all('a.cta[download]').forEach(a=>a.addEventListener('click',()=>setTimeout(()=>openDialog('download'),120)));
$('#dismiss').onclick=()=>modal.close();
modal.onclick=e=>{if(e.target===modal){const r=modal.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)modal.close()}};

const media=matchMedia('(prefers-reduced-motion: reduce)');
let paused=media.matches, word=0;
function motion(){
  const pause=$('.pause');
  pause.textContent=paused?'▶':'Ⅱ';
  pause.title=paused?'Включить анимацию':'Остановить анимацию';
  pause.setAttribute('aria-label',pause.title);
  root.classList.toggle('paused',paused);
  frame();
}
$('.pause').onclick=()=>{paused=!paused;motion()};
media.onchange=()=>{paused=media.matches;motion()};

const nav=all('nav a'),sections=nav.map(a=>$(a.hash));
let scheduled=false;
function frame(){
  scheduled=false;
  $('header').classList.toggle('scrolled',scrollY>8);
  const current=sections.filter(s=>s.offsetTop<=scrollY+innerHeight*.38).length-1;
  if(frame.current!==current){
    frame.current=current;
    nav.forEach((a,i)=>i===Math.max(0,current)?a.setAttribute('aria-current','location'):a.removeAttribute('aria-current'));
  }
  $('#up').hidden=scrollY<innerHeight*.8;
}
window.addEventListener('scroll',()=>{if(!scheduled){scheduled=true;requestAnimationFrame(frame)}},{passive:true});
const observer=new IntersectionObserver(entries=>entries.forEach(e=>{if(e.isIntersecting){e.target.classList.add('in');observer.unobserve(e.target)}}),{rootMargin:'0px 0px 4%'});
all('.reveal').forEach(e=>observer.observe(e));root.classList.add('js');
motion();theme(0);
