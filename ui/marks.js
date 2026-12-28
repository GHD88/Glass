'use strict';
// Bookmarks stay in IndexedDB. Only the arrangement of the bar is stored here.
const markKey='glass.bookbar.1';
let folders=[],barOrder=[],membership=new Map(),movingMark='';
const toolsOnBar={translateButton:'Переводчик',addonButton:'Расширения',transfers:'Загрузки',aiTool:'ИИ'};
function loadArrangement(){
    try{
        const data=JSON.parse(localStorage.getItem(markKey)||'{}');
        folders=(data.folders||[]).filter(f=>/^f[0-9a-f-]+$/.test(f.id)&&typeof f.name==='string');
        barOrder=Array.isArray(data.order)?data.order:[];
        membership=new Map(data.members||[]);
    }catch{folders=[];barOrder=[];membership=new Map()}
}
function saveArrangement(render=true){
    if(incognito)return;
    try{localStorage.setItem(markKey,JSON.stringify({folders,order:barOrder,members:[...membership]}))}
    catch{toast('Не удалось сохранить порядок закладок')}
    if(render)renderMarks();
}
function markFolder(uri){return folders.find(f=>f.id===membership.get(uri))}
function markTitle(item){return item.title||domain(item.uri)}
function removeMarkPlacement(uri){
    membership.delete(uri);
    barOrder=barOrder.filter(v=>v!==uri);
    saveArrangement(false);
}
// Both chrome surfaces use one projection of the two persistent collections.
// Ordinary top-level bookmarks win over equivalent workspace links. No data
// is merged or deleted: a hidden duplicate can reappear when its winner is
// removed or moved into a folder.
function orderedMarkItems(){
    const rank=new Map(barOrder.map((id,i)=>[id,i]));
    return [...folders,...bookmarkLinks].sort((a,b)=>(rank.get(a.id||a.uri)??-1)-(rank.get(b.id||b.uri)??-1));
}
function pinUri(uri){
    try{return web(uri)?new URL(uri).href:''}catch{return ''}
}
function sharedPinEntries(all=orderedMarkItems()){
    if(incognito)return [];
    const marks=[],seen=new Set();
    for(const v of all){
        if(v.id){marks.push({act:'markFolder',arg:v.id,key:'folder:'+v.id,link:v});continue}
        if(markFolder(v.uri))continue;
        const key=pinUri(v.uri);
        if(!key||seen.has(key))continue;
        seen.add(key);
        marks.push({act:'bookLink',arg:bookmarkLinks.indexOf(v),key:'link:'+key,link:v});
    }
    const quick=[];
    space().quick.forEach((v,index)=>{
        const key=pinUri(v.uri);
        if(!key||seen.has(key))return;
        seen.add(key);
        quick.push({act:'quick',arg:index,key:'link:'+key,link:v});
    });
    return [...quick,...marks];
}
function pinFocusKey(el){
    const b=el?.closest?.('button');
    return b?.dataset.pinKey||'';
}
function restorePinFocus(container,key,fallback=null){
    if(key)([...container.querySelectorAll('button[data-pin-key]')].find(b=>b.dataset.pinKey===key)||fallback)?.focus({preventScroll:true});
}
function renderMarks(){
    const links=$('bookLinks');if(!links||incognito)return;
    const all=orderedMarkItems();
    barOrder=all.map(v=>v.id||v.uri);
    const markup=sharedPinEntries(all).map(({act,arg,key,link})=>{
        if(act==='markFolder')return '<button draggable="true" data-act="markFolder" data-arg="'+arg+'" data-pin-key="'+h(key)+'" title="'+h(link.name)+'">'+ico('folder')+'<span>'+h(link.name)+'</span></button>';
        if(act==='bookLink')return markButton(link,key);
        return '<button data-act="quick" data-arg="'+arg+'" data-pin-key="'+h(key)+'" title="'+h(markTitle(link)+' · '+link.uri)+'" aria-label="'+h(markTitle(link))+'">'+siteMark(link)+'<span>'+h(markTitle(link))+'</span></button>';
    }).join('');
    if(links.markMarkup!==markup){
        const focused=links.contains(document.activeElement)?pinFocusKey(document.activeElement):'';
        links.markMarkup=markup;links.innerHTML=markup;
        restorePinFocus(links,focused);
    }
    window.glassArc?.renderPins();
}
function markButton(v,key='link:'+pinUri(v.uri)){
    return '<button draggable="true" data-act="bookLink" data-arg="'+bookmarkLinks.indexOf(v)+'" data-pin-key="'+h(key)+'" title="'+h(markTitle(v)+' · '+v.uri)+'">'+siteMark(v)+'<span>'+h(markTitle(v))+'</span></button>';
}
function markTarget(node){
    const b=node?.closest('[data-act=bookLink],[data-act=markFolder]');
    return b?.dataset.act==='markFolder'?b.dataset.arg:b?bookmarkLinks[b.dataset.arg]?.uri:'';
}
function moveMark(key,target='',into=false){
    if(!key||key===target)return;
    const dest=folders.find(f=>f.id===target);
    if(web(key)){
        if(dest&&into)membership.set(key,target);else membership.delete(key);
    }
    barOrder=barOrder.filter(v=>v!==key);
    const i=target&&!into?barOrder.indexOf(target):-1;
    barOrder.splice(i<0?barOrder.length:i,0,key);
    saveArrangement();
}
function dropBookmark(id,target){
    const t=tabs.get(id);
    if(incognito||!t||!web(t.uri)||t.home||t.config)return;
    const uri=t.uri,record=favoriteFromTab(id);
    const finish=()=>{
        for(const v of tabs.values())if(v.uri===uri)v.isFavorite=true;
        updateStar();moveMark(uri,target,!!target);refreshBookmarks();
        if(libraryType==='favorites')library('favorites');
        toast('Закладка добавлена');
    };
    isFavorite(uri,exists=>{
        if(!exists)return addFavorite(record,finish);
        if(target===undefined)return toast('Уже в закладках');
        finish();
    });
}
function folderEditor(folder,item){
    dialog('folderEditor',folder?'Переименовать папку':'Новая папка','folder',
        '<form id="folderForm"><input type="text" required maxlength="64" placeholder="Название папки"><button class="primary">Сохранить</button></form>');
    const input=$('folderForm').elements[0];
    input.value=folder?.name||'';input.select();
    $('folderForm').onsubmit=e=>{
        e.preventDefault();const name=input.value.trim();if(!name)return;
        if(folder)folder.name=name;
        else{
            const id='f'+crypto.randomUUID();folders.push({name,id});barOrder.unshift(id);
            if(item)membership.set(item.uri,id);
        }
        dismiss();saveArrangement();
    };
}
function markMenu(e){
    if(incognito||e.target.closest('[data-act=quick]'))return;
    e.preventDefault();e.stopPropagation();
    const key=markTarget(e.target),item=bookmarkLinks.find(v=>v.uri===key),folder=folders.find(f=>f.id===key);
    anchor=e.target.closest('button')||$('bookShelf');contextAt(e,anchor);
    const actions=[];
    function entry(label,icon,fn){
        actions.push(fn);
        return '<button class="markCmd" data-choice="'+(actions.length-1)+'">'+ico(icon)+'<span>'+h(label)+'</span></button>';
    }
    let body='';
    if(item){
        body+=entry('Изменить название','pencil',()=>editMark(item));
        body+=entry('Открыть в новой вкладке','external-link',()=>createNewTab(true,key));
        body+=entry('Открыть в фоновой вкладке','panels-top-left',()=>createNewTab(false,key));
        body+=entry('Копировать адрес','link-2',()=>navigator.clipboard.writeText(key).then(()=>toast('Адрес скопирован'),()=>toast('Не удалось скопировать адрес')));
        if(markFolder(key))body+=entry('Вернуть на панель','bookmark',()=>moveMark(key));
        for(const f of folders)if(f!==markFolder(key))body+=entry('В папку «'+f.name+'»','folder',()=>moveMark(key,f.id,true));
        body+=entry('Удалить закладку','x',()=>removeFavorite(key,()=>{
            for(const t of tabs.values())if(t.uri===key)t.isFavorite=false;
            updateStar();removeMarkPlacement(key);refreshBookmarks();
            if(libraryType==='favorites')library('favorites');
        }));
    }
    if(folder){
        body+=entry('Переименовать','edit',()=>folderEditor(folder));
        body+=entry('Убрать папку, оставить ссылки','x',()=>{
            folders=folders.filter(f=>f!==folder);
            for(const [url,id] of membership)if(id===key)membership.delete(url);
            saveArrangement();
        });
    }
    body+=entry(item?'В новую папку':'Новая папка','folder-plus',()=>folderEditor(null,item));
    body+=entry('Сортировать по названию','list',()=>{
        barOrder=[...folders,...bookmarkLinks].sort((a,b)=>(a.name||markTitle(a)).localeCompare(b.name||markTitle(b),'ru',{numeric:true})).map(v=>v.id||v.uri);
        saveArrangement();
    });
    body+=entry((pref.pc.hideMarks?'Показать':'Скрыть')+' классическую панель закладок · Ctrl+Shift+B',pref.pc.hideMarks?'eye':'eye-off',toggleMarkBar);
    dialog('markMenu',folder?.name||(item?markTitle(item):'Панель закладок'),'bookmark',body);
    $('dialog').querySelectorAll('[data-choice]').forEach(b=>b.onclick=()=>{dismiss();actions[b.dataset.choice]()});
}
function showMarkFolder(id){
    if(modal==='markFolder'&&$('dialog').dataset.folder===id){dismiss();return}
    const folder=folders.find(f=>f.id===id);if(!folder)return;
    anchor=[...$('bookLinks').children].find(b=>b.dataset.arg===id);
    const items=barOrder.filter(k=>membership.get(k)===id).map(k=>bookmarkLinks.find(v=>v.uri===k)).filter(Boolean);
    dialog('markFolder',folder.name,'folder',items.map(markButton).join('')||'<p>Перетащите вкладку на папку.</p>');
    $('dialog').dataset.folder=id;
}
function toggleMarkBar(){
    pref.pc.hideMarks=!pref.pc.hideMarks;
    $('bookShelf').hidden=pref.pc.hideMarks;
    if($('markVisible'))$('markVisible').checked=!pref.pc.hideMarks;
    save();position();
}
function toolOrder(){
    const keys=Object.keys(toolsOnBar);
    return [...new Set([...(Array.isArray(pref.pc.tools)?pref.pc.tools:[]),...keys])].filter(k=>keys.includes(k));
}
function arrangeTools(){
    const menu=$('bar').querySelector('[data-act=menu]');
    for(const id of toolOrder())menu.before($(id));
    if($('profileButton'))menu.before($('profileButton'));
    window.topbar?.place();
}
function toolSettings(){
    return (!incognito?glassArc.settings():'')+'<h3>Верхняя панель</h3><div class="settings"><label class="setting">Панель закладок в классическом стиле · Ctrl+Shift+B<input id="markVisible" type="checkbox" '+(pref.pc.hideMarks?'':'checked')+'></label>'+
        '<div id="toolOrder"></div></div>';
}
function bindToolSettings(){
    $('markVisible').onchange=toggleMarkBar;
    const order=toolOrder(),list=$('toolOrder');
    list.innerHTML=order.map((id,i)=>'<div class="setting"><span>'+toolsOnBar[id]+'</span><button aria-label="Левее" data-step="-1" '+(!i?'disabled':'')+'>'+ico('arrow-left')+'</button><button aria-label="Правее" data-step="1" '+(i===order.length-1?'disabled':'')+'>'+ico('arrow-right')+'</button></div>').join('');
    [...list.children].forEach((row,i)=>row.onclick=e=>{
        const b=e.target.closest('[data-step]');if(!b||b.disabled)return;
        const j=i+Number(b.dataset.step);
        [order[i],order[j]]=[order[j],order[i]];
        pref.pc.tools=order;save();arrangeTools();bindToolSettings();
        $('toolOrder').children[j].querySelector('button:not(:disabled)').focus({preventScroll:true});
    });
}
function initMarks(){
    const bar=$('bookShelf');
    $('bar').querySelector('[data-act=ai]').id='aiTool';
    arrangeTools();bar.hidden=!!pref.pc.hideMarks;
    if(incognito)return;
    bar.addEventListener('contextmenu',markMenu);
    $('dialog').addEventListener('contextmenu',e=>{if(modal==='markFolder')markMenu(e)});
    bar.addEventListener('dragstart',e=>{
        movingMark=markTarget(e.target);
        if(movingMark){e.dataTransfer.effectAllowed='move';e.dataTransfer.setData('text/plain',movingMark)}
    });
    bar.addEventListener('dragover',e=>{
        if(!movingMark)return;
        e.preventDefault();bar.classList.add('receiving');
        bar.querySelector('.markOver')?.classList.remove('markOver');
        e.target.closest('button')?.classList.add('markOver');
    });
    bar.addEventListener('drop',e=>{
        if(!movingMark)return;e.preventDefault();
        const target=markTarget(e.target);
        moveMark(movingMark,target,web(movingMark)&&!!target);movingMark='';
        bar.classList.remove('receiving');
    });
    document.addEventListener('dragend',()=>{
        movingMark='';bar.classList.remove('receiving');bar.querySelector('.markOver')?.classList.remove('markOver');
    });
    $('bookLinks').onwheel=e=>{if(e.deltaY&&e.currentTarget.scrollWidth>e.currentTarget.clientWidth){e.preventDefault();e.currentTarget.scrollLeft+=e.deltaY}};
    window.addEventListener('storage',e=>{if(e.key===markKey)refreshBookmarks()});
}
