'use strict';
const closedKey='glass.closed.v1',backupKey='glass.backup.v1';
function persistClosed(){
    if(incognito||additional||!pref.pc.restore)return;
    try{localStorage.setItem(closedKey,JSON.stringify(recentlyClosed.map(({uri,title,room,idx,pinned})=>({uri,title,idx,pinned,room:pref.spaces.indexOf(room)}))))}catch{}
}
let findPageId=0,findDelay;
function closePageSearch(){
    clearTimeout(findDelay);
    if(findPageId)host('findStop',{tabId:findPageId});
    findPageId=0;$('pageSearch')?.remove();position();
}
function openPageSearch(id){
    if(findPageId!==id&&findPageId)closePageSearch();
    if(!$('pageSearch')){
        findPageId=id;
        $('bookShelf').insertAdjacentHTML('afterend','<div id="pageSearch"><input maxlength="320" id="findTerm" type="search" placeholder="Найти на странице" aria-label="Найти на странице">'+button('findPrev','arrow-up','Предыдущее')+button('findNext','arrow-down','Следующее')+button('closeFind','x','Закрыть')+'</div>');
        const field=$('findTerm');
        field.oninput=()=>{
            clearTimeout(findDelay);
            findDelay=setTimeout(()=>host('pageFind',{tabId:id,term:field.value}),125);
        };
        field.onkeydown=e=>{
            if(e.key==='Escape'){e.preventDefault();e.stopPropagation();closePageSearch();host('focus',{tabId:id})}
            if(e.key==='Enter'){e.preventDefault();host(e.shiftKey?'findPrev':'findNext',{tabId:id})}
        };
        position();
    }
    host('focus');$('findTerm').focus();$('findTerm').select();
}
function initDaily(){
    if(!incognito&&!additional&&pref.pc.restore){
        try{
            const entries=JSON.parse(localStorage.getItem(closedKey)||'[]');
            for(const x of entries.slice(0,25))if(web(x.uri))recentlyClosed.push({...x,room:pref.spaces[x.room]});
        }catch{}
    }
    $('address').querySelector('button').insertAdjacentHTML('afterend','<button type="button" id="scaleBadge" data-act="zoomReset" title="Исходный масштаб · Ctrl+0" hidden></button>');
    const repaint=()=>document.body.classList.toggle('quietWall',document.hidden||!active()?.home);
    document.addEventListener('visibilitychange',repaint);
    window.addEventListener('blur',()=>document.body.classList.add('quietWall'));
    window.addEventListener('focus',repaint);
    if(!incognito&&!additional)setInterval(()=>{if(releaseFolder)host('deviceInfo')},6*3600000);
}
function displaySite(t){
    if(findPageId&&(activeTabId!==findPageId||t.home||t.config))closePageSearch();
    if(!$('scaleBadge'))return;
    document.body.classList.toggle('quietWall',document.hidden||!t.home);
    $('scaleBadge').hidden=!t.scale||t.scale===100||t.home||t.config;
    $('scaleBadge').textContent=(t.scale||100)+'%';
    const lang=t.language?.split('-')[0];
    const offer=lang&&lang!=='ru'&&!t.translation&&!incognito&&pref.pc.offerTranslation!==false&&
        !t.noOffer&&!t.home&&!t.config&&web(t.uri)&&sitePrefs(t).offer!==false;
    $('translateButton').classList.toggle('languageOffer',!!offer);
    if(offer)$('translateButton').title='Перевести страницу? · '+lang.toUpperCase();
}
function sitePrefs(t){
    if(!web(t.uri))return {};
    return pref.pc.sites?.[new URL(t.uri).origin]||{};
}
function updateSite(t,fields){
    if(!web(t.uri))return;
    const key=new URL(t.uri).origin;
    pref.pc.sites={...pref.pc.sites,[key]:{...sitePrefs(t),...fields}};
    if(!incognito)save();
}
function siteZoom(id,t,scale){
    if(!eligible(id)||t.lazy)return;
    t.scale=Math.min(500,Math.max(25,scale));
    host('scale',{tabId:id,uri:t.uri,scale:t.scale});
    if(id===activeTabId)displaySite(t);
}
function dailyEvent(message,a){
    if(typeof gestureEvent==='function'&&gestureEvent(message,a))return true;
    const t=tabs.get(a.tabId);
    if(message==='siteAction'){
        if(!t||!eligible(a.tabId))return true;
        if(a.tabId!==activeTabId)switchToTab(a.tabId);
        act(a.action,a.tabId);return true;
    }
    if(message==='siteReady'||message==='siteScale'){
        if(!t||t.uri!==a.uri||!web(t.uri))return true;
        if(message==='siteReady'){
            t.language=a.language;t.noOffer=false;
            siteZoom(a.tabId,t,sitePrefs(t).scale||100);
        }else{
            t.scale=a.scale;
            if((sitePrefs(t).scale||100)!==a.scale)updateSite(t,{scale:a.scale});
        }
        if(a.tabId===activeTabId)displaySite(t);
        return true;
    }
    return false;
}
function editMark(item){
    dialog('editMark','Название закладки','bookmark','<form id="editMarkForm"><input type="text" required maxlength="180" aria-label="Название"><button class="primary">Сохранить</button></form>');
    const form=$('editMarkForm'),field=form.elements[0];field.value=markTitle(item);field.select();
    form.onsubmit=e=>{
        e.preventDefault();const title=field.value.trim();if(!title)return;
        queryDB(db=>{
            const tx=db.transaction(['favorites'],'readwrite'),store=tx.objectStore('favorites'),req=store.get(item.uri);
            req.onsuccess=()=>{if(req.result)store.put({...req.result,title})};
            tx.oncomplete=()=>{if($('editMarkForm')===form)dismiss();refreshBookmarks();if(libraryType==='favorites')library('favorites')};
            tx.onabort=()=>toast('Не удалось изменить закладку');
        });
    };
}
function dailySettings(){
    const opt=pref.pc;
    if(section==='Сайты'){
        const all=Object.entries(opt.sites||{}).filter(([url])=>web(url));
        $('sectionBody').innerHTML='<h3>Перевод и масштаб</h3><label class="setting">Предлагать перевод иностранных страниц<input type="checkbox" id="autoOffer" '+(opt.offerTranslation!==false?'checked':'')+'></label><p>Нажмите замок у адреса, чтобы изменить масштаб, сбросить разрешения или очистить данные сайта. Ctrl+0 возвращает 100%.</p>'+
        all.map(([url,s],i)=>row('forgetSite','rotate-ccw',url,i,(s.scale||100)+'% · '+(s.language||'авто')+' · Сбросить')).join('')+
        '<h3>Пароли и блокировка</h3>'+comfortSettings();
        $('autoOffer').onchange=e=>{opt.offerTranslation=e.target.checked;save()};bindDeny();return true;
    }
    if(section!=='Резервные копии')return false;
    const raw=localStorage.getItem(backupKey);
    $('sectionBody').innerHTML='<h3>Настройки этого устройства</h3><p>Копия хранится в профиле Glass. В неё входят тема, поиск, расположение кнопок и параметры вкладок. Пароли, история и данные сайтов не копируются.</p><div class="settings">'+row('saveBackup','download','Сохранить настройки')+(raw?row('restoreBackup','history','Восстановить настройки'):'')+'</div><h3>Сброс браузера</h3><p>Удаляет местные данные Glass, включая пароли, расширения и копию настроек. Скачанные файлы остаются.</p>'+row('resetGlass','trash-2','Сбросить Glass');
    return true;
}
const copiedOptions=['width','vertical','density','tools','hideMarks','rest','eco','ratio','dockSpace','offerTranslation','translateTo'];
function dailyAction(action,arg){
    const id=activeTabId,t=active();
    switch(action){
    case 'closeFind':closePageSearch();break;
    case 'findPrev':case 'findNext':host(action,{tabId:id});break;
    case 'escape':if(findPageId&&!modal){closePageSearch();break}return false;
    case 'pageFind':
        if(eligible(id)){dismiss();openPageSearch(id)}
        else if(t.config){$('findSetting').focus();$('findSetting').select()}
        else act('address');break;
    case 'zoomIn':case 'zoomOut':case 'zoomReset':{
        if(!eligible(id))break;
        const steps=[25,33,50,67,75,80,90,100,110,125,150,175,200,250,300,400,500],v=t.scale||100;
        const next=action==='zoomIn'?steps.find(n=>n>v)||500:action==='zoomOut'?steps.reverse().find(n=>n<v)||25:100;
        updateSite(t,{scale:next});siteZoom(id,t,next);
        if($('sitePercent'))$('sitePercent').textContent=next+'%';
        break;
    }
    case 'forgetSite':{
        const origin=Object.keys(pref.pc.sites||{}).filter(web)[+arg];delete pref.pc.sites[origin];save();
        for(const [key,tab] of tabs)if(web(tab.uri)&&new URL(tab.uri).origin===origin)siteZoom(key,tab,100);
        renderConfig();break;
    }
    case 'clearOrigin':{
        if(!eligible(id))break;
        const uri=t.uri;
        confirmAction('Очистить данные сайта?',new URL(uri).origin+' · Вы можете выйти из аккаунта. Будут удалены cookies, хранилища и разрешения сайта.',()=>host('clearOrigin',{tabId:id,uri}));break;
    }
    case 'clearGrants':host(action,{tabId:id,uri:t.uri});break;
    case 'forgetDownloads':closeDownloadMenu(false);confirmAction('Очистить историю загрузок?','Скачанные файлы останутся на устройстве. Активные загрузки не затрагиваются.',()=>host(action));break;
    case 'saveBackup':
        try{
            const pc=Object.fromEntries(copiedOptions.filter(k=>k in pref.pc).map(k=>[k,pref.pc[k]]));
            localStorage.setItem(backupKey,JSON.stringify({theme:pref.theme,engine:pref.engine,pc}));renderConfig();toast('Копия настроек сохранена');
        }catch{toast('Недостаточно места для копии')}
        break;
    case 'restoreBackup':{
        const b=JSON.parse(localStorage.getItem(backupKey)||'null');
        if(!b?.theme||!themes[b.theme.name]||!Object.hasOwn(engines,b.engine))return true;
        for(const k of copiedOptions){if(k in b.pc)pref.pc[k]=b.pc[k];else delete pref.pc[k]}
        pref.engine=b.engine;pref.theme=b.theme;save();apply(pref.theme);arrangeTools();$('bookShelf').hidden=!!pref.pc.hideMarks;
        updateDensity();syncOptions();drawHome();drawTabs();updateNavigationUI();toast('Настройки восстановлены');break;
    }
    case 'resetGlass':if(!incognito&&!additional)host(action);else toast('Откройте настройки в основном окне');break;
    default:return false;
    }
    return true;
}
