'use strict';
function recoverSettings(read=k=>localStorage.getItem(k)){
    const fallback={theme:{...defaults},spaces:[structuredClone(initial)],space:0,ai:-1,engine:'Google',pc:{logins:true}};
    const links=a=>Array.isArray(a)&&a.every(x=>typeof x?.title==='string'&&typeof x.uri==='string'&&web(x.uri));
    for(const k of ['glass.v1','glass.good']){
        try{
            const v=JSON.parse(read(k));
            if(!v||v.schema!=null&&v.schema!==1||!Array.isArray(v.spaces)||!v.spaces.length)continue;
            if(!v.spaces.every(s=>typeof s?.title==='string'&&links(s.quick)&&Array.isArray(s.groups)&&s.groups.every(g=>typeof g?.title==='string'&&links(g.links))))continue;
            const theme={...defaults,...v.theme};
            if(!Object.hasOwn(themes,theme.name)||!/^#[0-9a-f]{6}$/i.test(theme.color))continue;
            if(!Number.isInteger(v.space)||!v.spaces[v.space])v.space=0;
            if(!Object.hasOwn(engines,v.engine))v.engine='Google';
            if(![-1,-2].includes(v.ai))v.ai=-1;
            if(!v.pc||typeof v.pc!=='object'||Array.isArray(v.pc))v.pc={};
            if(typeof v.pc.logins!=='boolean')v.pc.logins=true;
            for(const key of ['allowed','denied','pipBlocked'])if(!Array.isArray(v.pc[key]))v.pc[key]=[];
            if(!Number.isFinite(v.pc.width))delete v.pc.width;
            for(const room of v.spaces)if(!Array.isArray(room.pairs))room.pairs=[];
            if(!Array.isArray(v.readingMarks))v.readingMarks=[];
            for(const room of v.spaces)if(!Array.isArray(room.tasks)||!room.tasks.every(x=>typeof x?.text==='string'))room.tasks=[];
            if(!Number.isFinite(v.pc.dockSpace))v.pc.dockSpace=72;
            return {...v,theme};
        }catch{}
    }
    return fallback;
}
function restoreClosed(){
    const prev=recentlyClosed.shift();if(!prev){toast('Нет закрытых вкладок');return}
    if(isDesktop)persistClosed();
    const dest=pref.spaces.indexOf(prev.room);
    if(isDesktop&&dest>=0&&dest!==pref.space)switchRoom(dest);
    const id=createNewTab(false),t=tabs.get(id);
    Object.assign(t,{pinned:prev.pinned,group:prev.group});
    tabs.delete(id);const ordered=[...tabs];ordered.splice(prev.idx,0,[id,t]);tabs=new Map(ordered);
    if(liveGroup(t))arrangeGroups();
    switchToTab(id);navigate(prev.uri,id);
}
function renderFailure(t){
    let el=$('retryPane');
    if(!el){$('page').insertAdjacentHTML('afterend','<section hidden id="retryPane"></section>');el=$('retryPane')}
    el.hidden=!t.failure;
    if(t.failure){
        $('page').hidden=true;
        const msg={network:'Не удалось загрузить страницу',renderer:'Страница перестала отвечать',create:'Не удалось запустить вкладку'};
        el.innerHTML='<div>'+ico('globe')+'<h2>'+msg[t.failure]+'</h2><p>'+h(t.uri)+'</p><button class="primary" data-act="retry">Повторить</button></div>';
    }
}
function initRelease(){
    setupDock();
    window.addEventListener('storage',e=>{
        if(e.key!=='glass.v1'||incognito||!e.newValue)return;
        try{
            const pc=JSON.parse(e.newValue).pc;
            if(!pc)return;
            for(const k of ['forms','logins'])pref.pc[k]=!!pc[k];
            pref.pc.noPasswords=pc.noPasswords||[];
            syncOptions();
        }catch{}
    });

}
function setupDock(){
    host('dockSpace',{size:pref.pc.dockSpace??72});
}
function screenOptions(){
    const size=pref.pc.dockSpace??72;
    return '<div class="settings"><label class="setting">'+ico('monitor')+'<span>Отступ кнопок над нижним доком</span><input id="dockSize" type="range" min="0" max="180" step="4" value="'+size+'"><small id="dockValue">'+size+' px</small></label></div>';
}
document.addEventListener('input',e=>{
    if(e.target.id==='dockSize')$('dockValue').textContent=e.target.value+' px';
});
document.addEventListener('change',e=>{
    if(e.target.id==='dockSize'){pref.pc.dockSpace=+e.target.value;save();setupDock()}
});
let resultLimit=80;
async function loadLibrary(type,version){
    try{
        const db=await database,store=db.transaction(type).objectStore(type);
        const source=type==='history'?store.index('timestamp'):store;
        const all=await new Promise((ok,fail)=>{
            const values=source.getAll(),keys=source.getAllKeys();
            values.onerror=keys.onerror=fail;
            keys.onsuccess=()=>ok(values.result.map((v,i)=>({...v,id:keys.result[i]})).reverse());
        });
        if(version!==libraryVersion)return;
        records=all;resultLimit=80;
        $('filter').oninput=()=>{resultLimit=80;renderLibrary();$('entries').scrollTop=0};
        renderLibrary();
    }catch{if(version===libraryVersion)$('entries').textContent='Хранилище недоступно. Откройте раздел ещё раз.'}
}
const gem={available:false,pending:false,turns:[],text:'',model:'gemini-3.6-flash',token:0};
function gemChat(){
    assistantView('gemChat',-2,`<div class="line"><h2>Gemini API</h2><span class="grow"></span>${button('gemClear','trash-2','Очистить чат')}</div>
    <p>Только для этого окна. Google получает сообщение и до 10 последних пар реплик после нажатия «Отправить». Возможна оплата по тарифу ключа.</p>
    <div class="line"><button class="link04" data-act="gemKey">${gem.available?'Сменить ключ':'Ввести API-ключ'}</button>${gem.available?button('gemForget','x','Забыть ключ'):''}</div>
    <input id="gemModel" type="text" aria-label="Модель Gemini" maxlength="67" value="${h(gem.model)}">
    <div id="gemTurns"></div>
    <textarea id="gemText" maxlength="36000" placeholder="Сообщение для Gemini"></textarea>
    <div class="line"><button data-act="gemInsert">Из черновика</button><button class="primary" data-act="gemSubmit"></button></div>`);
    $('gemText').value=gem.text;
    $('gemText').oninput=e=>gem.text=e.target.value;
    $('gemModel').oninput=e=>gem.model=e.target.value.trim();
    drawGem();
}
function drawGem(){
    if(!$('gemTurns'))return;
    $('gemTurns').innerHTML=gem.turns.map(t=>'<section class="noteCard"><b>'+(t.role==='user'?'Вы':'Gemini')+'</b><p>'+h(t.text)+'</p></section>').join('');
    $('gemTurns').scrollTop=$('gemTurns').scrollHeight;
    const b=document.querySelector('[data-act=gemSubmit]');
    b.disabled=!gem.available||(!gem.pending&&!gem.text.trim());
    b.textContent=gem.pending?'Остановить':'Отправить';
    $('gemText').disabled=gem.pending;
    $('gemModel').disabled=gem.pending;
    for(const key of ['gemKey','gemInsert'])document.querySelector('[data-act='+key+']').disabled=gem.pending;
    $('gemText').oninput=e=>{gem.text=e.target.value;b.disabled=!gem.available||!gem.text.trim()};
}
function releaseEvent(message,a){
    if(message==="welcomeReady"){if(firstGlassRun&&!modal&&tabs.size===1&&active()?.home)welcome();return true}
    switch(message){
    case 'diagnostics':{
        const time=t=>t?t+' мс':'Ещё нет';
        dialog('diagnostics','Диагностика запуска','monitor',`<p>Glass ${h(a.version)} · Windows ${h(a.os)} · ${Math.round(devicePixelRatio*100)}%<br>WebView2 ${h(a.runtime)}</p>
        <div class="settings"><p>Окно · ${time(a.shownAt)}</p><p>Интерфейс · ${time(a.inputAt)}</p><p>Первая страница · ${time(a.firstPageAt)}</p></div><p>Время от запуска окна, включая ожидание первого перехода.</p>
        <h3>Ошибки этого окна</h3>${a.issues.map(t=>'<p>'+h(t)+'</p>').join('')||'<p>Записей нет</p>'}`);
        break;
    }
    case 'webHints':{
        const input=document.activeElement;
        if(a.engine!==pref.engine||incognito||modal||a.token!==matchGeneration||![$('url'),$('query')].includes(input)||highlight>=0||input.value.trim().toLowerCase()!==a.text)break;
        const hints=a.items.map(title=>({title,uri:engines[a.engine]+encodeURIComponent(title),label:a.engine,icon:'search'}));
        if(hints.length)drawMatches(input,[...matchItems.filter(x=>x.label!=='Поиск').slice(0,3),...hints].slice(0,8));
        break;
    }
    case 'gemStatus':
        gem.available=a.available;if(!a.available){gem.turns=[];gem.text='';gem.pending=false;gem.token++}
        if(!$('side').hidden&&viewMode==='gemChat')gemChat();break;
    case 'gemAnswer':
        if(a.token!==gem.token||!gem.pending)break;
        gem.pending=false;
        if(a.answer){gem.turns.push({role:'user',text:gem.text},{role:'model',text:a.answer});gem.turns=gem.turns.slice(-20);gem.text='';if($('gemText'))$('gemText').value=''}
        else toast(a.error);
        drawGem();break;
    default:return false;
    }
    return true;
}
function releaseAction(action,arg){
    switch(action){
    case 'diagnostics':host('diagnostics');break;
    case 'gemChat':gemChat();break;
    case 'gemKey':case 'gemForget':host(action);break;
    case 'gemInsert':if(!gem.pending){gem.text=draft;$('gemText').value=draft;drawGem()}break;
    case 'gemClear':if(gem.pending)host('gemCancel');gem.pending=false;gem.token++;gem.turns=[];gem.text='';gemChat();break;
    case 'gemSubmit':
        if(gem.pending){host('gemCancel');break}
        if(!gem.available||!gem.text.trim())break;
        if(!/^gemini-[a-zA-Z0-9.-]{1,60}$/.test(gem.model))return toast('Проверьте название модели')||true;
        gem.pending=true;drawGem();
        host('gemSend',{token:++gem.token,model:gem.model,turns:[...gem.turns.slice(-20),{role:'user',text:gem.text}]});break;
    
    case 'moreResults':{
        const y=$('entries').scrollTop;resultLimit+=80;renderLibrary();$('entries').scrollTop=y;
        $('entries').querySelector('[data-act=moreResults]')?.focus({preventScroll:true});break;
    }
    case 'retry':{
        const t=active();if(!t.failure)break;
        delete t.failure;t.isLoading=true;t.keepSent=undefined;
        host('retryPage',{tabId:activeTabId,uri:t.uri});updateNavigationUI();drawTabs();position();break;
    }
    case 'peer':if(pair.includes(activeTabId))switchToTab(pair.find(n=>n!==activeTabId));break;
    default:return false;
    }
    return true;
}
function syncPeer(dual){
    if(!$('peerBtn'))$('bar').insertAdjacentHTML('beforeend','<button id="peerBtn" data-act="peer" title="Вторая страница Дуэта" aria-label="Вторая страница Дуэта">'+ico('columns-2')+' 2</button>');
    $('peerBtn').hidden=dual||!pair.includes(activeTabId)||focusMode;
}
