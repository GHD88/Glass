(()=>{
 if(!isDesktop)return;
 const node=id=>document.getElementById(id);
 const bar=node('glassTop'),panel=document.createElement('div');
 panel.id='gtpanel';
 const $=id=>id==='panel'?panel:node('gt'+id);
 bar.hidden=false;
 bar.append(node('win'));
 function closeShelf(){if(modal==='topShelf')dismiss()}
 function openShelf(){
   dialog('topShelf','Полка','layers','<div id="gtDock"></div>');
   if(modal!=='topShelf')return;
   node('gtDock').append(panel);
   host('shelfDrop',{on:true});
   render();
 }
 let current;
 function send(cmd,data){
   switch(cmd){
    case 'open-search':tabPicker();break;
    case 'open-url':if(web(data)){closeShelf();createNewTab(true,data)}break;
    case 'toggle-media':
      if(current&&tabs.get(current.id)?.uri===current.uri){
        host('mediaCenterControl',{tabId:current.id,command:current.playing?'pause':'play',uri:current.uri});
        setTimeout(scan,300);
      }else glassMedia.open();
      break;
    case 'minimize':case 'maximize':host(cmd);break;
    case 'close':host(14);break;
   }
 }
 bar.onmousedown=e=>{
   if(e.button===0&&!e.target.closest('button'))host(e.detail===2?'maximize':'drag');
 };
 function scan(){if(!document.hidden&&modal!=='glassMedia')host('mediaCenterScan',{request:1999999})}
window.topbar = {
  setPage(title) { $('page').textContent = title; },
  setLoading(p) { $('load').style.width = p >= 1 ? '0' : p * 260 + 'px'; },
  setPlayer(title, playing) { $('title').textContent = title; $('play').textContent = playing ? '❚❚' : '▶'; }
};

$('player').onclick = () => send('toggle-media');
$('island').onclick = () => send('open-search');
document.querySelectorAll('.win').forEach(b => b.onclick = () => send(b.dataset.cmd));
addEventListener('keydown', e => {
  if (e.ctrlKey && !e.shiftKey && !e.altKey && e.code === 'KeyK') { e.preventDefault(); e.stopImmediatePropagation(); send('open-search'); }
  if (e.key === 'Escape') closeShelf();
},true);

// Полка
let items = [];
try { items = JSON.parse(incognito?null:localStorage.getItem('glass.topShelf.v1')) || []; } catch {}

if(!Array.isArray(items))items=[];
function syncLegacy(){if(typeof shelf==='undefined')return; const existing=new Map(shelf.map(v=>[v.uri,v]));shelf=items.filter(v=>v&&v.type==='link'&&typeof v.value==='string'&&web(v.value)).map(v=>existing.get(v.value)||({uri:v.value,title:v.name||domain(v.value),favicon:''}));}
syncLegacy();
function save() {
  try { if(!incognito)localStorage.setItem('glass.topShelf.v1', JSON.stringify(items)); }
  catch { console.warn('Полка переполнена: после перезапуска не всё сохранится'); }
  syncLegacy();render();
}
function button(text, fn) {
  const b = document.createElement('button');
  b.textContent = text; b.onclick = fn;
  return b;
}
function render() {
  $('count').textContent = items.length;
  const panel = $('panel');
  panel.replaceChildren();
  if (!items.length) panel.textContent = 'Перетащите сюда ссылку, текст или картинку';
  items.forEach((it, i) => {
    const row = document.createElement('div');
    row.className = 'item'; row.draggable = true;
    row.ondragstart = e => {
      e.dataTransfer.setData('text/plain', it.value);
      if (it.type !== 'text') e.dataTransfer.setData('text/uri-list', it.value);
    };
    if (it.type === 'image') {
      const img = document.createElement('img'); if(/^data:image\/(png|jpeg|gif|webp);base64,/i.test(it.value))img.src = it.value; row.append(img);
    }
    const name = document.createElement('span');
    name.textContent = it.name || it.value;
    row.append(name,
      button('Копировать', () => navigator.clipboard.writeText(it.value)),
      button('✕', e => { e.stopPropagation(); items.splice(i, 1); save(); }));
    if (it.type === 'link') name.onclick = () => send('open-url', it.value);
    panel.append(row);
  });
}
function add(type, value, name, reveal=true) { if(!value||value.length>4300000)return; if(type==='link'&&(!web(value)||items.some(v=>v.type==='link'&&v.value===value)))return; items.unshift({type, value, name}); save(); if(reveal&&modal!=='topShelf')openShelf(); }

$('shelfBtn').onclick = () => modal==='topShelf'?closeShelf():openShelf();

const drop = $('shelfBtn');
drop.ondragover = e => { e.preventDefault(); drop.classList.add('over'); };
drop.ondragleave = () => drop.classList.remove('over');
drop.ondrop = e => {
  e.preventDefault(); drop.classList.remove('over');
  const data = e.dataTransfer;
  if (data.files.length) {
    for (const f of data.files) {
      if (f.size>3000000||!/^image\/(png|jpeg|gif|webp)$/i.test(f.type)) continue; // пока только картинки
      const r = new FileReader();
      r.onload = () => add('image', r.result, f.name);
      r.readAsDataURL(f);
    }
    return;
  }
  const url = data.getData('text/uri-list').split('\n').find(l => l && !l.startsWith('#'));
  const text = data.getData('text/plain');
  if (url && /^https?:/.test(url.trim())) {
    const u = url.trim();
    add('link', u);
  } else if (/^https?:\/\//i.test(text.trim())) add('link',text.trim()); else if (text) add('text',text);
};
render();


 panel.ondragover=drop.ondragover;
 panel.ondrop=drop.ondrop;
 const top=window.topbar;
 top.openShelf=openShelf;
 top.addLink=(uri,title)=>{if(web(uri))add('link',uri,title,false)};
 top.removeLink=uri=>{items=items.filter(v=>v.type!=='link'||v.value!==uri);save()};
 top.media=rows=>{
    current=rows.find(v=>v.playing||v.audio)||rows.find(v=>v.id===current?.id&&v.available)||rows.find(v=>v.available);
    top.setPlayer(current?tabs.get(current.id)?.title||'Медиа':'Ничего не играет',!!current?.playing);
 };
 top.sync=()=>{
    const t=active();
    if(top.lastId!==activeTabId){top.lastId=activeTabId;host("miniCurrent",{tabId:activeTabId||0})}
    top.setPage(t?.home?'Поиск по вкладкам':t?.title||t?.uri||'Поиск по вкладкам');
    top.setLoading(t?.isLoading?0.55:1);
 };
 top.sync();
 setInterval(scan,3000);
 document.addEventListener('visibilitychange',scan);
 scan();
})();
