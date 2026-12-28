(()=>{
 if(!isDesktop)return;
 const node=id=>document.getElementById(id);
 const bar=node('glassTop'),panel=document.createElement('div');
 panel.id='gtpanel';
 const $=id=>id==='panel'?panel:node('gt'+id);
 // The original controls, not copies: retain native media state, drop targets,
 // keyboard focus and every handler when the chrome changes its composition.
 const player=node('gtplayer'),shelfButton=node('gtshelfBtn'),toolbar=node('bar'),strip=node('strip');
 player.className=shelfButton.className='gtSide';
 player.setAttribute('aria-label','Плеер');shelfButton.setAttribute('aria-label','Полка');
 player.title='Ничего не играет';shelfButton.title='Полка';
 player.insertAdjacentHTML('beforeend','<span class="gtWave" aria-hidden="true"><i></i><i></i><i></i><i></i></span>');
 shelfButton.firstChild.remove();
 shelfButton.insertAdjacentHTML('afterbegin',ico('layers'));
 const tabSearch=strip.querySelector('[data-act=tablist]:not(#tabMore)');
 tabSearch.id='gtTabSearch';tabSearch.removeAttribute('data-i');
 tabSearch.innerHTML=ico('search')+'<span class="gtTabsCount" aria-hidden="true"></span>';
 tabSearch.title='Поиск по вкладкам · Ctrl+K';tabSearch.setAttribute('aria-label','Поиск по вкладкам');
 const management=['privateNew','privateFlag','shield','overview','orientation'].map(node).filter(Boolean);
 const anchors=new Map([...management,tabSearch].map(el=>{
   const anchor=document.createComment(el.id+' original position');el.before(anchor);return [el,anchor];
 }));
 const afterAddress=document.createComment('Glass media toolbar');node('address').after(afterAddress);
 function visible(el){
   if(!el?.isConnected||el.hidden||getComputedStyle(el).visibility==='hidden')return false;
   const r=el.getBoundingClientRect();return r.width>0&&r.height>0;
 }
 function move(el,parent,before=null){
   if(!parent||!el||el===before)return false;
   if(el.parentNode===parent&&el.nextSibling===before)return false;
   const focused=document.activeElement===el;
   parent.insertBefore(el,before);if(focused&&visible(el))el.focus({preventScroll:true});
   return true;
 }
 function moveMany(nodes,parent,before=null){
   let changed=false;
   for(let i=nodes.length-1;i>=0;i--){changed=move(nodes[i],parent,before)||changed;before=nodes[i]}
   return changed;
 }
 function restore(el){
   const anchor=anchors.get(el);
   return anchor&&el.previousSibling!==anchor?move(el,anchor.parentNode,anchor.nextSibling):false;
 }
 function updateTabCount(){
   const count=String(roomTabs().length),span=tabSearch.querySelector('.gtTabsCount');
   if(span.textContent!==count)span.textContent=count;
   const body=document.body,classic=body.dataset.arcLayout==='classic'&&!body.classList.contains('vertical');
   // Mirror renderStrip's grouping rules: one handle per group and only
    // rendered member tabs (the active member remains visible when folded).
    const groups=new Set();
    let demand=0;
    for(const [id,tab] of roomTabs()){
      const group=liveGroup(tab);
      if(group&&!groups.has(group)){groups.add(group);demand+=group.folded?34:16;}
      if(!group?.folded||id===activeTabId)demand+=tab.pinned?40:112;
    }
   const compact=classic&&demand+360>strip.clientWidth;
   if(body.classList.contains('classicTabsCrowded')!==compact){body.classList.toggle('classicTabsCrowded',compact);if(classic&&typeof fitStrip==='function')fitStrip()}
 }
 // Only remove a sidebar duplicate when the same action is truly visible in
 // the toolbar. Narrow, incognito and editing layouts can use the fallback.
 function deduplicate(){
   const rail=node('arcRail');if(!rail)return;
   for(const [id,act] of [['addonButton','addons'],['translateButton','translateNow'],['transfers','recentFiles'],['overview','overview']]){
     const duplicate=rail.querySelector('[data-act='+act+']'),shown=visible(node(id));
     if(duplicate&&duplicate.hidden!==shown)duplicate.hidden=shown;
   }
   // Keep history, bookmarks and settings in the wide footer if available.
   // Compact/narrow/focus fallback restores the small rail's buttons.
   const footer=node('rail')?.querySelector('.railFoot');
   for(const action of ['favorites','history','settings']){
     const duplicate=rail.querySelector('[data-act='+action+']');
     const shown=visible(footer?.querySelector('[data-act='+action+']'));
     if(duplicate&&duplicate.hidden!==shown)duplicate.hidden=shown;
   }
 }
 function place(){
   const body=document.body,classes=body.classList,rail=node('arcRail'),title=node('arcArcticTitle');
   const top=classes.contains('arcTopChrome')&&toolbar.parentElement===strip;
   const vertical=classes.contains('vertical'),side=classes.contains('arcSideChrome')&&vertical;
   const style=body.dataset.arcLayout,classic=style==='classic'&&!vertical&&!classes.contains('focused')&&visible(toolbar);
   const fullTools=!side&&!classes.contains('focused')&&visible(toolbar)&&(top||node('left').clientWidth>=650);
   classes.toggle('titlebarClassic',classic);
   if(classes.contains('titlebarClassicWide'))classes.remove('titlebarClassicWide');
   let changed=false;
   if(!classic)for(const el of management)changed=restore(el)||changed;
   if(top&&style==='arc'&&visible(node('rail'))){
     const head=node('rail').querySelector('.railHead');
     changed=move(tabSearch,head,head.querySelector('[data-act=new]'))||changed;
   }else if(side&&title){
     // The first three children are the live workspace/count/page labels.
     changed=move(tabSearch,title,player.parentElement===title?player:null)||changed;
   }else if(!classic||tabSearch.parentElement!==strip)changed=restore(tabSearch)||changed;
   if(classic){
     // Incognito switches precede all other management controls, above tabs.
     const orientation=node('orientation');if(orientation)changed=restore(orientation)||changed;
     changed=moveMany(management.filter(el=>el!==orientation),strip,tabSearch)||changed;
   }
   if(fullTools&&!classes.contains('arcToolEditing')){
     const ordered=[player,shelfButton,node('translateButton'),node('addonButton'),node('transfers'),node('aiTool'),node('profileButton')].filter(Boolean);
     changed=moveMany(ordered,toolbar,toolbar.querySelector('[data-act=menu]'))||changed;
   }else if(side&&title){
     changed=move(player,title)||changed;
     changed=move(shelfButton,strip,node('win'))||changed;
   }else if(top){
     changed=move(player,toolbar,node('arcDragLeft')||node('address'))||changed;
     changed=move(shelfButton,toolbar,afterAddress)||changed;
   }else if(visible(toolbar)&&(node('left').clientWidth>=650||!visible(rail)&&node('address').offsetWidth+
       [player,shelfButton].filter(el=>el.parentElement===toolbar).reduce((sum,el)=>sum+el.offsetWidth+3,0)>=132)){
     changed=moveMany([player,shelfButton],toolbar,afterAddress)||changed;
   }else if(visible(rail)){
     changed=moveMany([player,shelfButton],rail,rail.querySelector(':scope > .arcRailBottom'))||changed;
   }else{
     changed=moveMany([player,shelfButton],strip,node('win'))||changed;
   }
   // Arctic keeps the four navigation controls untouched. Two existing
   // tools move into the tab sidebar footer; no duplicate buttons are made.
   const foot=node('rail')?.querySelector('.railFoot');
   const footerTools=[node('addonButton'),node('transfers')].filter(Boolean);
   if(side&&toolbar.parentElement===node('rail')&&foot&&!classes.contains('arcToolEditing')){
     changed=moveMany(footerTools,foot)||changed;
   }else if(footerTools.some(el=>el.parentElement===foot)){
     const menu=toolbar.querySelector('[data-act=menu]');
     const ordered=toolOrder().map(node).filter(Boolean);
     if(node('profileButton'))ordered.push(node('profileButton'));
     changed=moveMany(ordered,toolbar,menu)||changed;
   }
   // The final three actions stay together in every chrome composition. On
   // narrow windows media and shelf may live elsewhere; the toolbar order
   // still follows the classic sequence. Arctic retains its lower footer.
   if(!fullTools&&!classes.contains('arcToolEditing')&&visible(toolbar)){
     const actions=(side?[node('translateButton')]:[node('translateButton'),node('addonButton'),node('transfers')])
       .concat(node('aiTool'),node('profileButton')).filter(el=>el&&el.parentElement===toolbar);
     changed=moveMany(actions,toolbar,toolbar.querySelector('[data-act=menu]'))||changed;
   }
   updateTabCount();deduplicate();
   if(changed){
     window.glassArc?.queueTitle();
     if(!vertical&&typeof fitStrip==='function')fitStrip();
     if(modal==='topShelf'||modal==='miniMusic'||modal==='tablist')anchorFlyout();
   }
 }
 let placeFrame=0;
 function queuePlace(){if(!placeFrame)placeFrame=requestAnimationFrame(()=>{placeFrame=0;place()})}
 new MutationObserver(queuePlace).observe(document.body,{attributes:true,attributeFilter:['class','data-arc-layout']});
 new MutationObserver(queuePlace).observe(node('main'),{childList:true});
 new MutationObserver(queuePlace).observe(toolbar,{childList:true,subtree:true,attributes:true,attributeFilter:['hidden']});
 new MutationObserver(updateTabCount).observe(node('tabCount'),{childList:true,characterData:true,subtree:true});
 const placementSize=new ResizeObserver(queuePlace);
 for(const el of [strip,node('left'),toolbar,node('rail'),node('arcRail'),node('addonButton'),node('translateButton'),node('transfers'),node('overview'),player])if(el)placementSize.observe(el);
 addEventListener('resize',queuePlace);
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
  setPlayer(title, playing) { player.title = title; player.setAttribute('aria-label','Плеер · '+title); player.classList.toggle('playing',!!playing); window.glassArc?.queueTitle(); $('title').textContent = title; $('play').textContent = playing ? '❚❚' : '▶'; },
  place,updateTabCount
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
  $('count').hidden=items.length===0;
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
    const automatic=!!t&&!t.home&&!t.config&&web(t.uri||'')&&pref.pc?.pipSuggest!==false&&!pref.pc?.pipBlocked?.includes(domain(t.uri));
    const miniState=JSON.stringify([activeTabId||0,t?.uri||'',automatic]);
    if(top.miniState!==miniState){top.miniState=miniState;host("miniCurrent",{tabId:activeTabId||0,automatic})}
    if(top.lastId!==activeTabId){top.lastId=activeTabId;if(modal==='topShelf')render()}
    updateTabCount();
    top.setPage(t?.home?'Поиск по вкладкам':t?.title||t?.uri||'Поиск по вкладкам');
    top.setLoading(t?.isLoading?0.55:1);
 };
 top.sync();
 setInterval(scan,3000);
 document.addEventListener('visibilitychange',scan);
 scan();
})();
