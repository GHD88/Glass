'use strict';
const puzzle='<span class="ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"><path d="M4 5h5a3 3 0 1 1 6 0h4v5a3 3 0 1 1 0 6v5h-6a3 3 0 1 0-6 0H4v-5a3 3 0 1 0 0-6z"/></svg></span>';
function initToolbar(){
    $('bar').querySelector('[data-act=home]').remove();
    const badge=$('strip').querySelector('button.brand');
    badge.id='glassCommandButton';badge.dataset.act='gMenu';badge.title='Меню G · Поиск и инструменты';badge.setAttribute('aria-label','Меню G · Поиск и инструменты');
    $('url').placeholder='Поиск или адрес сайта';
    $('address').insertAdjacentHTML('afterend',
        '<button hidden id="installFromStore" data-act="storeInstall" type="button" title="Установить в Glass — проверка подписи и разрешений" aria-label="Установить расширение в Glass">'+puzzle+'<span>Установить в Glass</span></button><div id="extensionPins"></div><button id="addonButton" data-act="addons" title="Расширения">'+puzzle+'</button>'+
        '<button id="translateButton" data-act="translateNow" title="Перевести страницу">'+ico('languages')+'</button>');
    const ai=$('bar').querySelector('[data-act=ai]');
    ai.before($('transfers'));
    $('bar').querySelector('[data-act=menu]').insertAdjacentHTML('beforebegin','<button id="profileButton" data-act="profileMenu" title="Аккаунт Glass">'+ico('user-round')+'</button>');
    updateProfileButton();
    $('bar').insertAdjacentHTML('afterend','<nav id="bookShelf" aria-label="Панель закладок"><div id="bookLinks"></div><button data-act="favorites">'+ico('folder')+'Все закладки</button></nav>');
    $('tabs').insertAdjacentHTML('afterend','<button hidden id="tabMore" data-act="tablist"></button>');
    window.addEventListener('resize',fitStrip);
    document.addEventListener('animationend',e=>{
        if(e.target===$('dialog')||e.target===$('library'))position();
    });
    refreshBookmarks();
    if(!incognito&&pref.pc?.extensionPins?.length)host('extList');
}
function updateToolbar(t){
    updateStoreButton(t);displaySite(t);
    $('translateButton').disabled=t.home||t.config;
    $('bar').querySelector('[data-act=reload]').disabled=t.home;
    const addon=$('addonButton');
    addon.hidden=incognito&&document.body.dataset.arcLayout!=='classic';
    addon.disabled=incognito;
    addon.title=incognito?'Расширения недоступны в инкогнито':'Расширения';
    updateProfileButton();
}
let bookmarkLinks=[],bookmarkRequest=0;
function refreshBookmarks(){
    const links=$('bookLinks');
    if(!links||incognito)return;
    const ticket=++bookmarkRequest;
    getFavoritesAsJson(list=>{
        if(ticket!==bookmarkRequest)return;
        loadArrangement();
        bookmarkLinks=list.filter(item=>web(item.uri)).map(({uri,title,favicon,savedAt})=>({uri,title,favicon,savedAt})).sort((a,b)=>(b.savedAt||0)-(a.savedAt||0));
        renderMarks();
    });
}
function toggleTarget(target){
    if(target.closest('#overlay'))return null;
    if(target.closest('#gtplayer'))return 'miniMusic';
    if(target.closest('#gtshelfBtn'))return 'topShelf';
    const action=target.closest('[data-act]')?.dataset.act;
    return ({split:'splitPicker',themeDrawer:'themes'})[action]||action;
}
function toolbarAction(action,arg){
    if(modal&&(action===modal||action==='split'&&modal==='splitPicker'||action==='themeDrawer'&&modal==='themes')&&
       ['translateNow','guard','menu','gMenu','spaces','profileMenu','tablist','recentFiles','addons','overview','splitPicker','themes','groups','quickList'].includes(modal)){
        if(isFlyout())closeFlyout();else dismiss();
        return true;
    }
    switch(action){
    case 'profileMenu':profileMenu();break;
    case 'translateNow':openTranslate();break;
    case 'launchAddon':{
        const x=extensions[arg];if(!x)break;
        if(!x.enabled){toast('Сначала включите расширение');break}
        if(modal)dismiss();
        host('launchAddon',{id:x.id,tabId:activeTabId});break;
    }
    case 'storeInstall':host('storeInstall',{tabId:activeTabId});break;
    case 'locateSetting':{
        const [name,,selector]=settingTargets[arg];openConfig(name);
        $('sectionBody').querySelector(selector)?.focus();break;
    }
    case 'toggleMarks':toggleMarkBar();break;
    case 'markFolder':showMarkFolder(arg);break;
    case 'bookLink':if(bookmarkLinks[arg]){dismiss();closeLibrary(false);navigate(bookmarkLinks[arg].uri)}break;
    case 'recentFiles':
        if(libraryType==='downloads'&&librarySide()===requestedLibrarySide()){closeLibrary();break}
        closeDownloadMenu(false,false);dialog('recentFiles','Последние загрузки','download','<div id="recentList"></div><div class="recentDownloadFooter"><button type="button" data-act="folder" title="Папка загрузок" aria-label="Папка загрузок">'+ico('folder-open')+'<span>Папка</span></button><button type="button" data-act="downloads" title="История загрузок · Ctrl+J" aria-label="История загрузок">'+ico('history')+'<span>История</span></button></div>');
        transferList();host('downloads');break;
    case 'addons':
        if(incognito)break;
        dialog('addons','Расширения','layers','<div id="addonShort"></div>'+row('extensionsPage','settings','Управление расширениями')+row('store','globe','Интернет-магазин Chrome'));
        drawAddons();host('extList');break;
    case 'pinAddon':{
        const id=extensions[arg]?.id;if(!id)break;
        const pins=pref.pc.extensionPins||[];
        pref.pc.extensionPins=pins.includes(id)?pins.filter(k=>k!==id):pins.concat(id);
        save();drawAddons(extensionError);$('extensionSearch')?.oninput?.();break;
    }
    default:return false;
    }
    return true;
}
function drawAddons(error){
    if(!$('extensionPins')||incognito)return;
    const pins=pref.pc.extensionPins||[];
    $('extensionPins').innerHTML=extensions.map((x,i)=>x.enabled&&pins.includes(x.id)?
        '<button data-act="launchAddon" data-arg="'+i+'" title="'+h(x.name)+' · Открыть">'+h(Array.from(x.name)[0])+'</button>':'').join('');
    if(!$('addonShort'))return;
    const focused=document.activeElement;
    const key=focused?.closest('#addonShort')?[focused.dataset.act,focused.dataset.arg]:null;
    $('addonShort').innerHTML=(error?'<p role="alert">'+h(error)+'</p>':'')+extensions.map((x,i)=>{
        const pinned=pins.includes(x.id),pinText=(pinned?'Открепить: ':'Закрепить: ')+x.name;
        return `<div class="addonQuick extensionPopupRow">${puzzle}<button type="button" class="launchAddon" data-act="launchAddon" data-arg="${i}"${x.enabled?'':' disabled'}>${h(x.name)}<small>${x.enabled?'Открыть':'Выключено'}</small></button>
            <button type="button" data-act="pinAddon" data-arg="${i}" title="${h(pinText)}" aria-label="${h('Закрепить на панели: '+x.name)}" aria-pressed="${pinned}">${ico(pinned?'pin-off':'pin')}</button>
            <button type="button" role="switch" aria-label="${h('Расширение «'+x.name+'»')}" aria-checked="${!!x.enabled}" data-act="extToggle" data-arg="${i}"></button></div>`;
    }).join('')+(!extensions.length&&!error?'<p>Здесь появятся установленные расширения.</p>':'');
    if(key)$$('#addonShort button').find(b=>b.dataset.act===key[0]&&b.dataset.arg===key[1])?.focus();
}
function fitStrip(){
    const strip=$('tabs'),more=$('tabMore');
    if(!more||!isDesktop||dragTab)return;
    const nodes=[...strip.children].filter(n=>!n.hidden);
    more.hidden=true;
    if(!nodes.length)return;
    const narrow=innerWidth<=660;
    const room=strip.clientWidth+Math.max(0,$('drag').offsetWidth-(narrow?12:24));
    const current=nodes.find(n=>n.classList.contains('current'));
    const cost=n=>n===current?(narrow?Math.min(72,Math.max(34,Math.floor(room/2))):112):n.classList.contains('groupChip')?(n.getAttribute('aria-expanded')==='false'?38:20):38;
    let available=room-(!narrow&&nodes.reduce((sum,n)=>sum+cost(n),0)>room?64:0);
    const show=new Set();
    if(current){show.add(current);available-=cost(current)}
    const activeGroup=liveGroup(active());
    const activeHeader=activeGroup&&groupChips.get(activeGroup);
    if(activeHeader&&nodes.includes(activeHeader)&&cost(activeHeader)<=available){show.add(activeHeader);available-=cost(activeHeader)}
    for(const n of nodes){
        if(show.has(n))continue;
        if(cost(n)<=available){available-=cost(n);show.add(n)}
    }
    for(const n of nodes)n.classList.toggle('overflowed',!show.has(n));
    const omitted=new Set(nodes.filter(n=>!show.has(n)&&n.classList.contains('tab')).map(n=>+n.dataset.id));
    for(const n of nodes){
        if(show.has(n)||!n.classList.contains('groupChip')||n.getAttribute('aria-expanded')!=='false')continue;
        const group=liveGroup(tabs.get(+n.dataset.member));
        for(const [id,t] of roomTabs())if(liveGroup(t)===group&&id!==activeTabId)omitted.add(id);
    }
    const count=omitted.size;
    more.hidden=narrow||!count;more.textContent='+'+count;more.title='Ещё вкладок · '+count;
}
