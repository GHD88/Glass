'use strict';
let profileToken=0;
let extensionError='';
let extensions=[],setupReport='',onlineUpdate={status:'Проверяем наличие обновлений…',version:'1.0',busy:false};
function transferPanel(){return `<h3>Chrome, Edge и Яндекс Браузер</h3><p>Выберите профиль и проверьте закладки или историю перед импортом. Пароли не переносятся.</p><p>Закладки из папок будут объединены в один список. Структура папок не переносится.</p>
        <div id="autoProfiles"></div>
        <input id="transferFile" type="file" hidden>
        <div class="settings">${row('chooseTransfer','file-up','Импорт из файла','','HTML / JSON')}${row('export','bookmark','Экспорт закладок','','HTML')}</div>
        <div id="transferPreview"></div>`}
function renderExtras(){
    profileToken++;
    let body='';
    if(section==='Облачная синхронизация'){
        $('sectionBody').innerHTML=`<div class="extraPage"><h3>Облачная синхронизация</h3>
        <p>Войдите в один и тот же аккаунт Glass на каждом устройстве. После подключения данные обновляются через сервер Glass автоматически, без файлов и общих папок.</p>
        <p id="settingsCloudState" role="status">${h(glassLogin?glassCloud.statusText():'Вы не вошли в аккаунт Glass.')}</p>
        <div class="settings">${row('glassAccount','user-round',glassLogin?'Управлять синхронизацией':'Войти или создать аккаунт')}</div>
        <p>Пароли WebView2, cookies и данные инкогнито не синхронизируются.</p></div>`;
        return;
    }
    if(section==='Перенос данных')body=transferPanel();
    else if(section==='Расширения')body=`<section class="extensionManager" aria-label="Управление расширениями">
        <header class="extensionHero"><div><small>GLASS · ДОПОЛНЕНИЯ</small><h3>Мои расширения</h3><p>Управляйте расширениями, разрешениями и кнопками на панели.</p></div><div class="extensionEmblem">${ico('layers')}</div></header>
        <div class="extensionControls">
            <label class="extensionSearchBox">${ico('search')}<input id="extensionSearch" type="search" aria-label="Поиск установленных расширений" placeholder="Поиск по названию"></label>
            <div class="extensionFilters" role="group" aria-label="Показывать расширения">
                <button type="button" aria-pressed="true" data-extension-filter="all">Все</button><button type="button" aria-pressed="false" data-extension-filter="on">Включены</button><button type="button" aria-pressed="false" data-extension-filter="off">Выключены</button>
            </div>
        </div>
        <p id="extensionCount" role="status"></p><div id="addonList" class="extensionCards" aria-busy="true"><div class="extensionEmpty">Загрузка…</div></div>
        <details class="extensionSources">
            <summary>Добавить расширение</summary>
            <p>Glass поддерживает совместимые расширения Manifest V3. Не все расширения Chrome работают в Glass. Расширения из магазина обновляются вручную через «Сведения».</p>
            <div class="settings">${row('store','globe','Интернет-магазин Chrome','','Открыть ↗')}${row('extAdd','plus','Добавить из папки')}</div>
            <h4>Импорт из Chrome</h4><div id="chromeProfiles"></div><div id="chromeApps"></div>
        </details>
        </section>`;
    else body=`<h3>Glass 1.0</h3><div class="settings">${row('about','info','О браузере')}${row('feedback','message-circle','Обратная связь')}${row('diagnostics','monitor','Диагностика запуска')}${incognito?'':row('defaultBrowser','monitor','Браузер по умолчанию')}</div>
        <h3>Обновление Glass</h3>
        <div class="settings"><div class="setting"><span>Версия <strong id="onlineVersion">${h(onlineUpdate.version)}</strong></span></div>
        <div class="setting"><span id="onlineUpdateStatus" role="status">${h(onlineUpdate.status)}</span></div>
        ${row('checkOnlineUpdate','refresh-cw','Проверить и обновить')}
        ${row('releaseWebsite','globe','Загрузить с официального сайта')}</div>
        <p>Glass автоматически проверяет обновления при запуске. Установка новой версии начинается после проверки её подписи и контрольной суммы.</p>
        <details><summary>Дополнительные способы обновления</summary><div id="releaseWatch"></div><div class="settings">${row('inspectUpdate','download','Проверить установщик','','EXE')}</div><p id="setupReport">${h(setupReport)}</p></details>`;
    $('sectionBody').innerHTML='<div class="extraPage">'+body+'</div>';
    if($('transferFile'))$('transferFile').onchange=e=>previewTransfer(e.target.files[0]);
    if(section==='О Glass'){drawWatch();showOnlineUpdate();host('onlineUpdateStatus')}
    else {
        host('profiles');
        if(section==='Расширения'){
            $('extensionSearch').oninput=renderExtensionCards;
            document.querySelectorAll('[data-extension-filter]').forEach(button=>button.addEventListener('click',()=>{
                document.querySelectorAll('[data-extension-filter]').forEach(item=>item.setAttribute('aria-pressed',String(item===button)));
                renderExtensionCards();
            }));
            host('extList');
        }
    }
}
function extrasEvent(message,a){
    if(message==='onlineUpdateState'){onlineUpdate=a;showOnlineUpdate();return true}
    if(message==='profileList'&&($('autoProfiles')||$('chromeProfiles'))){
        const options=a.items.map((x,i)=>`<option value="${i}">${h(x.name)}</option>`);
        if($('autoProfiles'))$('autoProfiles').innerHTML=options.length?`<div class="settings"><label class="setting">${ico('monitor')}<span>Браузер</span><select id="profilePick">${options.join('')}</select></label>
            ${row('getBookmarks','bookmark','Закладки','','Предпросмотр')}${row('getHistory','history','История','','До 2 000 адресов')}</div>`:'<p>Профили Chrome, Edge, Brave или Яндекс Браузера не найдены. Можно использовать файл.</p>';
        const pick=$('profilePick');
        if(pick){
            pick.onchange=()=>{
                profileToken++;$('transferPreview').replaceChildren();
                const x=a.items[+pick.value];
                document.querySelector('[data-act=getBookmarks]').disabled=!x.bookmarks;
                document.querySelector('[data-act=getHistory]').disabled=!x.history;
            };pick.onchange();
        }
        if(!$("chromeProfiles"))return true;
        const chrome=options.filter((_,i)=>a.items[i].chrome);
        $('chromeProfiles').innerHTML=chrome.length?`<div class="settings"><label class="setting"><span>Профиль</span><select id="chromePick">${chrome.join('')}</select></label>${row('chromeList','refresh-cw','Найти расширения Chrome')}</div>`:'<p>Профиль Chrome не найден. Доступна установка из папки.</p>';
        if($('chromePick'))$('chromePick').onchange=()=>$('chromeApps').replaceChildren();
        return true;
    }
    if(message==='chromeApps'&&$('chromeApps')){
        $('chromeApps').innerHTML=a.items.map((x,i)=>`<div class="addon"><span>${h(x.name)} · ${h(x.version)}<small>${h(x.id)}</small></span><button data-act="chromeCopy" data-arg="${i}">Добавить в Glass</button></div>`).join('')||'<p>Подходящих расширений нет.</p>';
        return true;
    }
    if(message==='profileResult'){
        if(a.token===profileToken&&$('transferPreview'))previewTransfer(new File([a.data],'profile.json'));
        return true;
    }
    if(message==='setupInfo'){
        setupReport=a.text;
        if($('setupReport'))$('setupReport').textContent=a.text;
        return true;
    }
    if(message!=='addons')return false;
    extensions=a.items||[];
    extensionError=a.error||'';
    drawAddons(extensionError);
    if(extensionError&&!$('addonList')&&!$('addonShort'))toast(extensionError);
    renderExtensionCards();
    return true;
}
function renderExtensionCards(){
    const list=$('addonList'),search=$('extensionSearch');
    if(!list||!search)return;
    const mode=document.querySelector('[data-extension-filter][aria-pressed=true]')?.dataset.extensionFilter||'all';
    const query=search.value.trim().toLocaleLowerCase();
    const matches=extensions.map((x,i)=>({x,i})).filter(({x})=>
        (mode==='all'||Boolean(x.enabled)===(mode==='on'))&&[x.name,x.id].some(value=>String(value||'').toLocaleLowerCase().includes(query)));
    const focused=document.activeElement;
    const focusCard=focused?.closest('#addonList [data-addon-id]');
    const focusAction=focused?.dataset.act;
    const pins=pref.pc.extensionPins||[];
    $('extensionCount').textContent=extensions.length?`Показано: ${matches.length} из ${extensions.length}`:'';
    list.setAttribute('aria-busy','false');
    list.innerHTML=(extensionError?'<p class="extensionNotice" role="alert">'+h(extensionError)+'</p>':'')+matches.map(({x,i})=>{
        const pinned=pins.includes(x.id), pinText=(pinned?'Открепить от панели: ':'Закрепить на панели: ')+x.name;
        return `<article class="extensionCard" data-addon-id="${h(x.id)}">
            <div class="extensionCardHead"><div class="extensionEmblem">${ico('layers')}</div><div class="extensionCardTitle"><h4>${h(x.name)}</h4><small>${h(x.version||'Версия не указана')}</small></div>
                <button type="button" role="switch" aria-label="${h('Расширение «'+x.name+'»')}" aria-checked="${!!x.enabled}" data-act="extToggle" data-arg="${i}"></button>
            </div>
            <p class="extensionCardMeta"><span class="extensionState${x.enabled?' is-enabled':''}">${x.enabled?'Включено':'Выключено'}</span><span>${x.store?'Магазин Chrome':'Добавлено локально'}</span></p>
            <div class="extensionActions"><button type="button" data-act="addonInfo" data-arg="${i}">Сведения</button>
                <button type="button" data-act="dropAddon" data-arg="${i}">Удалить</button>
                <button type="button" data-act="pinAddon" data-arg="${i}" title="${h(pinText)}" aria-label="${h('Закрепить на панели: '+x.name)}" aria-pressed="${pinned}">${ico(pinned?'pin-off':'pin')}</button>
            </div></article>`;
    }).join('')+(!matches.length&&!extensionError?`<div class="extensionEmpty">${extensions.length?'Нет расширений по этому запросу.':'Пока нет расширений. Добавьте совместимое расширение через магазин Chrome или из папки.'}</div>`:'');
    if(focusCard&&focusAction){
        const replacement=[...list.querySelectorAll('[data-addon-id]')].find(card=>card.dataset.addonId===focusCard.dataset.addonId);
        (replacement&&[...replacement.querySelectorAll('button')].find(button=>button.dataset.act===focusAction)||search).focus({preventScroll:true});
    }
}

function showOnlineUpdate(){
    if(!$('onlineUpdateStatus'))return;
    $('onlineUpdateStatus').textContent=onlineUpdate.status;
    $('onlineVersion').textContent=onlineUpdate.version;
    const button=document.querySelector('[data-act=checkOnlineUpdate]');
    if(button)button.disabled=!!onlineUpdate.busy;
}
function extrasAction(action,arg){
    if(incognito)return false;
    switch(action){
    case 'extras':openConfig('Перенос данных');break;
    case 'getBookmarks':case 'getHistory':
        $('transferPreview').replaceChildren();
        host('profileData',{index:+$('profilePick').value,history:action==='getHistory',token:++profileToken});break;
    case 'chromeList':host('chromeList',{index:+$('chromePick').value});break;
    case 'chromeCopy':host('chromeCopy',{index:+arg});break;
    case 'store':dismiss();createNewTab(true,'https://chromewebstore.google.com/?hl=ru&utm_source=ext_sidebar');break;
    case 'chooseTransfer':profileToken++;$('transferFile').click();break;
    case 'extAdd':case 'inspectUpdate':host(action);break;
    case 'checkOnlineUpdate':host('checkOnlineUpdate');break;
    case 'releaseWebsite':createNewTab(true,'https://glass-browser.host67.com/');break;
    case 'extUpdate':{const x=extensions[arg];if(x?.store){dismiss();host('extUpdate',{id:x.id})}break}
    case 'addonInfo':{
        const x=extensions[arg];
        if(!x)break;
        dialog('addonInfo',x.name,'layers','<p>'+h(x.version||'')+' · '+h(x.id)+'</p><h3>Разрешения</h3><p style="white-space:pre-wrap;overflow-wrap:anywhere">'+h(x.rights||(x.store?'Не указаны':'Проверьте manifest.json в папке расширения'))+'</p>'+row('extToggle','shield-check',x.enabled?'Выключить расширение':'Включить расширение',arg)+(x.store?row('extUpdate','refresh-cw','Проверить обновления',arg):''));break;
    }
    case 'extToggle':{const x=extensions[arg];if(!x)break;if(modal==='addonInfo')dismiss();host('extEnable',{id:x.id,enabled:!x.enabled});break}
    case 'dropAddon':{const x=extensions[arg];if(!x)break;confirmAction('Удалить расширение?',x.name,()=>host('extRemove',{id:x.id}));break}
    default:return false;
    }
    return true;
}
function transferData(text){
    const unique=new Map();
    let history=false;
    function put(url,title,time){
        if(typeof url!=='string'||url.length>8192||!web(url))return;
        const uri=new URL(url).href;
        const value={uri,uriToShow:uri,title:String(title||domain(uri)).slice(0,512),favicon:''};
        if(history){
            value.timestamp=new Date(Number(time)/1000);
            if(!(value.timestamp>0&&+value.timestamp<=Date.now()))return;
        }
        unique.set(uri+(history?' '+Number(value.timestamp):''),value);
        if(unique.size>10000)throw Error('Разделите файл на части до 10 000 записей.');
    }
    if(text.trimStart().startsWith('{')){
        const data=JSON.parse(text);
        if(Array.isArray(data['Browser History'])){
            history=true;
            for(const item of data['Browser History'])put(item?.url,item?.title,item?.time_usec);
        }else{
            const stack=data.roots?Object.values(data.roots):[data];
            while(stack.length){
                const item=stack.pop();
                if(!item)continue;
                if(Array.isArray(item.children))for(const child of item.children)stack.push(child);
                else put(item.url||item.uri,item.name||item.title);
            }
        }
    }else for(const item of parseBookmarks(text))put(item.uri,item.title);
    if(!unique.size)throw Error('В файле нет поддерживаемых записей HTTP или HTTPS.');
    return {history,entries:[...unique.values()]};
}
async function previewTransfer(file){
    const pane=$('transferPreview'),token=profileToken;
    if(!file||incognito||!pane)return;
    $('transferFile').value='';
    const view=document.createElement('div');
    pane.replaceChildren(view);
    try{
        if(file.size>24*1024*1024)throw Error('Выберите файл до 24 МБ.');
        const {history,entries}=transferData(await file.text());
        if(token!==profileToken||!pane.isConnected)return;
        view.innerHTML=`<p>${history?'История':'Закладки'} · ${entries.length} · Совпадения будут пропущены</p>`+
            entries.slice(0,3).map(e=>`<div>${h(e.title)} · ${h(domain(e.uri))}</div>`).join('')+
            '<div class="line"><button class="primary">Импортировать</button><button>Отмена</button></div>';
        view.querySelector('button:last-child').onclick=()=>view.remove();
        view.querySelector('.primary').onclick=async()=>{
            view.textContent='Импорт…';
            try{
                const count=await mergeTransfer(history,entries);
                view.textContent=`Добавлено: ${count}. Пропущено: ${entries.length-count}.`;
                if(!view.isConnected)toast(view.textContent);
            }catch{view.textContent='Не удалось сохранить данные.'}
        };
    }catch(e){view.textContent=e instanceof SyntaxError?'Ошибка формата JSON':e.message}
}
async function mergeTransfer(history,entries){
    if(incognito)throw Error();
    const db=await database;
    return new Promise((resolve,reject)=>{
        const key=history?'history':'favorites',tx=db.transaction(key,'readwrite'),store=tx.objectStore(key);
        let count=0;
        tx.onabort=()=>reject();
        tx.oncomplete=()=>{
            if(!history){
                const urls=new Set(entries.map(e=>e.uri));
                for(const t of tabs.values())if(urls.has(t.uri))t.isFavorite=true;
                updateStar();
            }
            resolve(count);
        };
        for(const entry of entries){
            const req=history?store.index('stampedURI').getKey([entry.uri,entry.timestamp]):store.getKey(entry.uri);
            req.onsuccess=()=>{if(req.result===undefined){store.add(entry);count++}};
        }
    });
}
