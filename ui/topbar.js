(()=>{
 if(!isDesktop)return;
 const node=id=>document.getElementById(id);
 const bar=node('glassTop'),panel=document.createElement('div');
 panel.id='gtpanel';
 const $=id=>id==='panel'?panel:node('gt'+id);
 // Верхняя строка скрыта: плеер и полка живут в боковой панели

 const player=node('gtplayer'),shelfButton=node('gtshelfBtn');
 player.className=shelfButton.className='gtSide';
 player.setAttribute('aria-label','Плеер');shelfButton.setAttribute('aria-label','Полка');
 player.title='Ничего не играет';shelfButton.title='Полка';
 shelfButton.firstChild.remove();
 shelfButton.insertAdjacentHTML('afterbegin',ico('layers'));
 // Если боковая панель скрыта (узкое окно, режим фокуса), кнопки переезжают к кнопкам окна
 function place(){
   const rail=node('arcRail'),shown=rail&&rail.getClientRects().length>0&&getComputedStyle(rail).visibility!=='hidden';
   const parent=shown?rail:node('strip'),before=shown?rail.querySelector(':scope > .arcRailBottom'):node('win');
   if(player.parentNode!==parent||shelfButton.nextSibling!==before){parent.insertBefore(player,before);parent.insertBefore(shelfButton,before)}
 }
 new MutationObserver(place).observe(document.body,{attributes:true,attributeFilter:['class','data-arc-layout']});
 new MutationObserver(place).observe(node('main'),{childList:true});
 addEventListener('resize',place);
 place();
 function closeShelf(){if(modal==='topShelf')dismiss()}
 function openShelf(){
   dialog('topShelf','Полка','layers','<div id="gtDock"></div>');
   if(modal!=='topShelf')return;
   node('gtDock').append(panel);
   render();
   anchorFlyout();

 }
 let current;
 function send(cmd,data){
   switch(cmd){
    case 'open-search':tabPicker();break;
    case 'open-url':if(web(data)){closeShelf();createNewTab(true,data)}break;
    case 'toggle-media':
      if(current&&tabs.get(current.id)?.uri===current.uri&&mediaCan('toggle')){
        host('mediaCenterControl',{tabId:current.id,command:current.playing?'pause':'play',uri:current.uri});
        setTimeout(scan,300);
      }else glassMedia.open();
      break;
    case 'minimize':case 'maximize':host(cmd);break;
    case 'close':host(14);break;
   }
 }
 function scan(){if(!document.hidden&&modal!=='glassMedia')host('mediaCenterScan',{request:1999999})}
window.topbar = {
  setPage(title) { $('page').textContent = title; },
  setLoading(p) { $('load').style.width = p >= 1 ? '0' : p * 260 + 'px'; },
  setPlayer(title, playing) { player.title = title; $('title').textContent = title; $('play').textContent = playing ? '❚❚' : '▶'; }
};

function positionPlayer(){
    if(modal==='miniMusic')anchorFlyout();
}
function mediaCan(cmd){
    const m=current;
    if(!m||tabs.get(m.id)?.uri!==m.uri)return false;
    if(cmd==='visit'||cmd==='mute')return true;
    if(cmd==='toggle')return m.playing?(m.canPause??m.available):(m.canPlay??m.available);
    return m.canSeek??m.available;
}
function miniLabel(b,label){b.title=label;b.setAttribute('aria-label',label)}
function paintMini(){
    if(modal!=='miniMusic'||!node('miniTrack'))return;
    const m=current;
    const name=m?.track||tabs.get(m?.id)?.title||'Ничего не играет';
    const artist=m?.artist||(m?.uri?domain(m.uri):'Запустите музыку или видео');
    node('miniTrack').textContent=name;node('miniTrack').title=name;
    node('miniArtist').textContent=artist;node('miniArtist').title=artist;
    node('miniState').textContent=m?(m.playing?(m.muted?'Без звука':'Воспроизводится'):'На паузе'):'Нет активного медиа';
    const img=node('miniCover');
    const src=/^data:image\/jpeg;base64,/i.test(m?.cover||'')?m.cover:'';
    img.hidden=!src;
    if(src&&img.getAttribute('src')!==src)img.src=src;
    if(!src)img.removeAttribute('src');
    const toggle=node('miniToggle'),mute=node('miniSound');
    toggle.textContent=m?.playing?'❚❚':'▶';
    miniLabel(toggle,m?.playing?'Пауза':'Играть');
    mute.innerHTML=ico(m?.muted?'volume-x':'volume-2');
    miniLabel(mute,m?.muted?'Включить звук':'Выключить звук');
    mute.setAttribute('aria-pressed',String(!!m?.muted));
    for(const b of node('miniMusicBody').querySelectorAll('[data-mini]'))b.disabled=!mediaCan(b.dataset.mini);
    positionPlayer();
}
player.onclick=()=>{
    if(modal==='miniMusic'){dismiss();return}
    dialog('miniMusic','Плеер','music','<div id="miniMusicBody"><div class="miniSummary"><div class="miniArt" aria-hidden="true">♫<img id="miniCover" hidden alt=""></div><div class="miniInfo"><strong id="miniTrack"></strong><small id="miniArtist"></small><small id="miniState"></small></div></div><div class="miniActions"><button type="button" data-mini="rewind" title="Назад на 10 секунд" aria-label="Назад на 10 секунд">−10</button><button type="button" id="miniToggle" data-mini="toggle" aria-label="Играть"></button><button type="button" data-mini="forward" title="Вперёд на 10 секунд" aria-label="Вперёд на 10 секунд">+10</button><button type="button" id="miniSound" data-mini="mute" aria-label="Выключить звук"></button><button type="button" data-mini="visit" title="Перейти к вкладке" aria-label="Перейти к вкладке">'+ico('external-link')+'</button></div></div>');
    if(modal!=='miniMusic')return;
    node('miniMusicBody').onclick=e=>{
        const cmd=e.target.closest('[data-mini]')?.dataset.mini;
        if(!cmd||!mediaCan(cmd))return;
        if(cmd==='visit'){dismiss();switchToTab(current.id);return}
        if(cmd==='toggle')send('toggle-media');
        else host('mediaCenterControl',{tabId:current.id,command:cmd,uri:current.uri});
        setTimeout(scan,350);
    };
    paintMini();scan();
};
window.addEventListener('resize',()=>{if(modal==='miniMusic')positionPlayer()});
$('island').onclick = () => send('open-search');
addEventListener('keydown', e => {
  if (e.ctrlKey && !e.shiftKey && !e.altKey && e.code === 'KeyK') { e.preventDefault(); e.stopImmediatePropagation(); send('open-search'); }
  if (e.key === 'Escape') closeShelf();
},true);

// A single persisted shelf backs both the side popup and the legacy link list.
const shelfKey='glass.topShelf.v1';
let items=[];
const imageURI=/^data:image\/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/]+={0,2}$/i;
function cleanLink(value){return typeof value==='string'&&value.length<=32768&&web(value.trim())?new URL(value.trim()).href:''}
function normalizeItem(v){
  if(!v||typeof v.value!=='string')return null;
  let value=v.value;
  if(v.type==='link'){value=cleanLink(value);if(!value)return null}
  else if(v.type==='text'){if(!value.trim()||value.length>4300000)return null}
  else if(v.type==='image'){if(value.length>4300000||!imageURI.test(value))return null}
  else return null;
  const name=typeof v.name==='string'?v.name.trim().slice(0,240):'';
  return {type:v.type,value,name};
}
const sameItem=(a,b)=>a.type===b.type&&a.value===b.value;
function readShelf(){
  if(incognito)return items;
  try{
    const raw=JSON.parse(localStorage.getItem(shelfKey)||'[]');
    if(!Array.isArray(raw))return items;
    const valid=[];
    for(const row of raw){const item=normalizeItem(row);if(item&&!valid.some(v=>sameItem(v,item)))valid.push(item)}
    return valid;
  }catch{return items}
}
items=readShelf();
function syncLegacy(){
  if(typeof shelf==='undefined')return;
  const existing=new Map(shelf.map(v=>[v.uri,v]));
  shelf=items.filter(v=>v.type==='link').map(v=>({uri:v.value,title:v.name||existing.get(v.value)?.title||domain(v.value),favicon:existing.get(v.value)?.favicon||''}));
}
syncLegacy();
function commit(next){
  try{if(!incognito)localStorage.setItem(shelfKey,JSON.stringify(next))}
  catch{toast('Полка заполнена. Освободите место — сохранённые элементы не изменены.');return false}
  items=next;syncLegacy();render();return true;
}
addEventListener('storage',e=>{if(!incognito&&(e.key===shelfKey||e.key===null)){items=readShelf();syncLegacy();render()}});
function actionButton(icon,label,fn){
  const b=document.createElement('button');b.type='button';b.innerHTML=ico(icon);b.title=label;b.setAttribute('aria-label',label);b.onclick=fn;return b;
}
function copyItem(it){navigator.clipboard.writeText(it.value).then(()=>toast('Скопировано'),()=>toast('Не удалось скопировать'))}
function removeItem(it){const next=readShelf().filter(v=>!sameItem(v,it));return commit(next)}
function render(){
  $('count').textContent=items.length;
  panel.replaceChildren();
  const hint=document.createElement('small');hint.className='shelfHint';
  hint.textContent=incognito?'Полка инкогнито: только до закрытия окна':'Перетащите сюда вкладку, ссылку, выделенный текст или изображение';
  panel.append(hint);
  items.forEach(it=>{
    const row=document.createElement('div');row.className='item';row.draggable=true;
    row.ondragstart=e=>{
      e.dataTransfer.effectAllowed='copy';e.dataTransfer.setData('text/plain',it.value);
      if(it.type==='link')e.dataTransfer.setData('text/uri-list',it.value);
    };
    if(it.type==='image'){
      const img=document.createElement('img');img.src=it.value;img.alt='';row.append(img);
    }else{
      const emblem=document.createElement('span');emblem.className='shelfEmblem';emblem.innerHTML=ico(it.type==='link'?'globe':'pencil');row.append(emblem);
    }
    const name=document.createElement(it.type==='link'?'button':'span');name.className='shelfName';
    name.textContent=it.name||it.value;
    name.title=it.type==='link'?it.value:it.name||it.value.slice(0,240);
    if(it.type==='link'){name.type='button';name.onclick=()=>send('open-url',it.value)}
    row.append(name,actionButton('copy','Копировать',()=>copyItem(it)),actionButton('x','Убрать с полки',()=>removeItem(it)));
    panel.append(row);
  });
  const addCurrent=document.createElement('button');addCurrent.type='button';addCurrent.className='shelfAdd';
  addCurrent.textContent='＋ Текущая вкладка';addCurrent.disabled=!eligible(activeTabId);
  addCurrent.onclick=()=>addTab(activeTabId,false);panel.append(addCurrent);
}
function add(type,value,name,reveal=true){
  const item=normalizeItem({type,value,name});
  if(!item){toast('Этот элемент не поддерживается полкой');return false}
  const old=readShelf(),existing=old.find(v=>sameItem(v,item));
  if(existing){items=old;syncLegacy();render();if(reveal&&modal!=='topShelf')openShelf();return true}
  if(!commit([item,...old]))return false;
  if(reveal&&modal!=='topShelf')openShelf();
  if(modal==='topShelf')anchorFlyout();
  return true;
}
function addTab(id,reveal=true){
  if(!eligible(id))return false;
  const t=tabs.get(id);
  return add('link',t.uri,t.title,reveal);
}
function targetAt(x,y){
  const r=shelfButton.getBoundingClientRect();
  if(r.width&&r.height&&x>=r.left&&x<r.right&&y>=r.top&&y<r.bottom)return true;
  if(modal==='topShelf'&&panel.isConnected){
    const a=panel.getBoundingClientRect();return a.width>0&&x>=a.left&&x<a.right&&y>=a.top&&y<a.bottom;
  }
  return false;
}
$('shelfBtn').onclick=()=>modal==='topShelf'?closeShelf():openShelf();
function over(on){shelfButton.classList.toggle('over',on);panel.classList.toggle('over',on)}
function shelfTarget(t){return !!t?.closest?.('#gtshelfBtn,#gtDock')}
function dragOver(e){
  e.preventDefault();e.stopPropagation();
  if(e.dataTransfer)e.dataTransfer.dropEffect='copy';
  over(true);
}
function dragLeave(e){if(!shelfTarget(e.relatedTarget))over(false)}
function dropHere(e){
  e.preventDefault();e.stopPropagation();over(false);
  const data=e.dataTransfer;if(!data)return;
  if(data.files.length){
    const files=[...data.files].filter(f=>f.size<=3000000&&/^image\/(png|jpeg|gif|webp)$/i.test(f.type));
    if(!files.length){toast('На полку можно добавить только небольшое изображение, ссылку или текст');return}
    for(const f of files){const reader=new FileReader();reader.onload=()=>add('image',reader.result,f.name);reader.readAsDataURL(f)}
    return;
  }
  const uri=data.getData('text/uri-list').split(/\r?\n/).map(x=>x.trim()).find(x=>x&&!x.startsWith('#'));
  const text=data.getData('text/plain');
  if(uri){const link=cleanLink(uri);if(link)add('link',link);else toast('На полку принимаются только ссылки HTTP и HTTPS');return}
  if(cleanLink(text))add('link',text.trim());
  else if(text&&/^(?:https?:|file:|javascript:|data:|[a-z]:\\)/i.test(text.trim()))toast('Этот адрес не поддерживается полкой');
  else if(text.trim())add('text',text);
}
// The shell can receive native WebView2 drops while the shelf is closed.
// Prevent browser-level navigation for every shell drop before enabling it;
// only explicit shelf targets consume the data. Existing internal handlers
// can still process their own drag/drop events.
document.addEventListener('dragover',e=>{e.preventDefault();if(!shelfTarget(e.target))over(false)},true);
document.addEventListener('drop',e=>{e.preventDefault();over(false)},true);
document.addEventListener('dragend',()=>over(false),true);
for(const el of [shelfButton,panel]){
  el.addEventListener('dragover',dragOver);el.addEventListener('dragleave',dragLeave);el.addEventListener('drop',dropHere);
}
host('shelfDrop',{on:true});
render();
const top=window.topbar;
top.openShelf=openShelf;
top.addLink=(uri,title)=>add('link',uri,title,false);
top.removeLink=uri=>{const value=cleanLink(uri);return !!value&&removeItem({type:'link',value})};
top.shelfTarget=(x,y)=>targetAt(x,y);
top.shelfOver=over;
top.dropTab=addTab;
 top.media=rows=>{
    const valid=rows.filter(v=>tabs.get(v.id)?.uri===v.uri);
    current=valid.find(v=>v.id===activeTabId&&v.audio&&!v.muted)||valid.find(v=>v.audio&&!v.muted)||valid.find(v=>v.id===activeTabId&&v.playing)||valid.find(v=>v.playing)||valid.find(v=>v.id===current?.id&&v.available)||valid.find(v=>v.available);
    paintMini();
    top.setPlayer(current?current.track||tabs.get(current.id)?.title||'Медиа':'Ничего не играет',!!current?.playing);
 };
 top.sync=()=>{
    const t=active();
    if(top.lastId!==activeTabId){top.lastId=activeTabId;host("miniCurrent",{tabId:activeTabId||0});if(modal==='topShelf')render()}
    top.setPage(t?.home?'Поиск по вкладкам':t?.title||t?.uri||'Поиск по вкладкам');
    top.setLoading(t?.isLoading?0.55:1);
 };
 top.sync();
 setInterval(scan,3000);
 document.addEventListener('visibilitychange',scan);
 scan();
})();
