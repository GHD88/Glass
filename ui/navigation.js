'use strict';

// Icons come only from the loaded WebView or bundled Glass artwork. Restoring
// tabs must not send requests to every site (or to an external logo service).
function validTabIcon(value){
    return typeof value==='string'&&value.length<=16384&&/^data:image\/png;base64,iVBORw0KGgo[\w+/=]+$/.test(value);
}

const configPages=[
    ['Внешний вид','palette','тема фон стиль цвет светлый тёмный тёмная светлая обои прозрачность стекло анимация скругление шрифт типографика clay georgia стиль компоновка arc arctic панель'],
    ['Главная','house','стартовая страница часы виджеты док отступ задачи быстрые ссылки группы таймер'],
    ['Вкладки','panels-top-left','ширина плотность размер положение слева сверху вертикальные восстановление запуск сон память диспетчер задач энергосбережение'],
    ['Поиск','search','поисковик адрес подсказки google яндекс duckduckgo bing'],
    ['Приватность','shield-check','история инкогнито реклама трекеры пароли автозаполнение фильтр блокировка'],
    ['ИИ','sparkles','чат chatgpt gemini ollama черновик искусственный интеллект'],
    ['Сайты','lock-keyhole','масштаб зум перевод язык разрешения пароли формы хранение фильтры'],
    ['Резервные копии','history','копия восстановить настройки сбросить очистка профиль'],
    ['Облачная синхронизация','monitor','аккаунт вход облако устройства закладки история пароли синхронизация'],
    ['Перенос данных','file-up','импорт экспорт закладки история файл html json'],
    ['Расширения','layers','дополнения плагины chrome'],
    ['О Glass','info','версия обновления диагностика браузер по умолчанию']
];
const settingTargets=[
    ['Внешний вид','Оформление окна и панели','[data-act=arcCustomize]','компоновка стиль arc arctic боковая панель'],
    ['Внешний вид','Шрифт интерфейса','[data-key=font]','шрифт буквы georgia typography'],
    ['Внешний вид','Тема Clay','[data-act=preset][data-arg=Clay]','claude clay кремовая терракота тема'],
    ['Главная','Отступ кнопок над нижним доком','#dockSize','док отступ над доком высота'],
    ['Вкладки','Ширина вкладок','#tabDensity','плотность вкладок размер вкладки'],
    ['Вкладки','Сон вкладок','#rest','спящие вкладки пауза'],
    ['Вкладки','Жесты мышью','#gestureEnabled','жесты мышь команды обучение alt мышью'],
    ['Приватность','Опасные сайты','#glassDomainReputationToggle','фишинг опасные поддельные сайты домены защита'],
    ['Внешний вид','Цвет темы в поиске','[data-key=searchTint]','цвет поиска акцент'],
    ['Сайты','Предлагать перевод','#autoOffer','язык переводчик'],
    ['Главная','Настроить кнопки','#toolOrder button','панель порядок кнопки положение'],
    ['Главная','Панель закладок','#markVisible','закладки скрыть'],
    ['Резервные копии','Сброс браузера','[data-act=resetGlass]','удалить данные сбросить'],
    ['Сайты','Пароли и формы','[data-act=formClear]','пароли пароль автозаполнение']
];
function wordsMatch(text,q){
    const words=text.toLowerCase().replaceAll('ё','е').split(/[^а-яa-z0-9]+/);
    return q.split(/\s+/).every(token=>words.some(w=>w.startsWith(token)));
}
function configFrame(){
    const pages=incognito?configPages.slice(0,6):configPages;
    if(!pages.some(([name])=>name===section))section=pages[0][0];
    const menu=pages.map(([name,icon])=>'<button data-act="section" data-arg="'+name+'" aria-pressed="'+(section===name)+'">'+ico(icon)+'<span>'+name+'</span></button>').join('');
    $('config').scrollTop=0;
    $('config').innerHTML='<article><div class="configTitle">'+(section==='О Glass'?'':'<button id="configBack" data-act="back">'+ico('arrow-left')+'Назад</button>')+'<h2>Настройки</h2>'+
        '<label class="configSearch">'+ico('search')+'<input type="search" id="findSetting" aria-label="Найти раздел настроек" placeholder="Поиск по настройкам"></label></div>'+
        '<div id="configLayout"><nav id="sections" aria-label="Настройки">'+menu+'<p id="noSection" hidden>Ничего не найдено</p></nav>'+
        '<section id="sectionBody" aria-label="'+section+'"></section></div></article>';
    const input=$('findSetting'),buttons=$$('#sections button');
    function filter(){
        const q=input.value.trim().toLowerCase().replaceAll('ё','е');
        buttons.forEach((b,i)=>{
            const match=q&&settingTargets.find(t=>t[0]===pages[i][0]&&wordsMatch(t[0]+' '+t[1]+' '+t[3],q));
            b.hidden=!match&&!wordsMatch(pages[i].join(' '),q);
            b.querySelector('span:last-child').textContent=pages[i][0]+(match?' → '+match[1]:'');
            b.dataset.control=match?match[2]:'';
        });
        $('noSection').hidden=buttons.some(b=>!b.hidden);
    }
    input.oninput=filter;
    for(const b of buttons)b.onclick=e=>{
        e.stopPropagation();
        const q=input.value;
        act('section',b.dataset.arg);
        const next=$('findSetting');
        if(!next)return;
        next.value=q;next.oninput();
        const field=b.dataset.control&&$('sectionBody').querySelector(b.dataset.control);
        const dest=field&&!field.disabled?field:$('sectionBody');
        if(dest===$('sectionBody'))dest.tabIndex=-1;
        const details=dest.closest('details');if(details)details.open=true;
        dest.focus();
        if(document.activeElement!==dest){$('sectionBody').tabIndex=-1;$('sectionBody').focus()}
    };
    $('config').onkeydown=e=>{
        const search=$('findSetting');
        if(e.key==='Escape'&&search?.value){e.stopPropagation();e.preventDefault();search.value='';search.oninput();search.focus()}
    };
    input.onkeydown=e=>{
        if(e.key==='Escape'&&input.value){e.preventDefault();e.stopPropagation();input.value='';filter()}
        if(e.key==='Enter'||e.key==='ArrowDown'){
            e.preventDefault();const first=buttons.find(b=>!b.hidden);
            if(e.key==='Enter')first?.click();else first?.focus();
        }
    };
}
function sameSiteIcon(from,to){
    return !!from&&!!to&&web(from)&&web(to)&&new URL(from).origin===new URL(to).origin;
}
function sessionIcons(){
    const icons=Object.create(null);
    let left=256*1024;
    for(const [,t] of userTabEntries()){
        if(!web(t.uri)||!validTabIcon(t.favicon)||t.favicon.length>left)continue;
        const origin=new URL(t.uri).origin;
        if(!icons[origin]){icons[origin]=t.favicon;left-=t.favicon.length}
    }
    return icons;
}
function restoreIcon(cache,uri){
    const value=web(uri)&&cache?.[new URL(uri).origin];
    return validTabIcon(value)?value:'';
}
const builtinSites=new Map([
    ['vk.com','vk'],['vk.ru','vk'],['m.vk.com','vk'],['m.vk.ru','vk'],
    ['youtube.com','youtube'],['google.com','google'],['google.ru','google'],
    ['github.com','github'],['discord.com','discord'],['chatgpt.com','openai'],
    ['gemini.google.com','gemini'],['twitch.tv','twitch'],['web.telegram.org','telegram'],
    ['reddit.com','reddit'],['notion.so','notion'],['open.spotify.com','spotify']
]);
function siteMark(t){
    if(validTabIcon(t.favicon))return '<img class="siteMark" alt="" draggable="false" src="'+t.favicon+'">';
    const name=domain(t.uri),brand=builtinSites.get(name);
    if(brand)return '<i class="siteMark brand-'+brand+'" aria-hidden="true">'+ico(brand)+'</i>';
    if(!name)return ico('globe');
    const hue=Array.from(name).reduce((n,c)=>(n*31+c.codePointAt(0))%360,0);
    return '<i class="siteMark letterMark" style="--hue:'+hue+'" aria-hidden="true">'+h(name[0].toUpperCase())+'</i>';
}
function updateDensity(){
    document.body.dataset.density=pref.pc.density||'normal';
}
function densitySetting(){
    const choices=[['compact','Компактная'],['normal','Обычная'],['wide','Широкая']];
    return '<label class="setting">'+ico('panels-top-left')+'<span>Ширина вкладок</span><select id="tabDensity">'+choices.map(([value,text])=>'<option value="'+value+'" '+(value===(pref.pc.density||'normal')?'selected':'')+'>'+text+'</option>').join('')+'</select></label>';
}
function tabPicker(){
    const old=modal==='tablist'?$('tabQuery')?.value:'';
    dialog('tablist','Все вкладки','panels-top-left',
        '<input type="text" autocomplete="off" id="tabQuery" placeholder="Найти вкладку или группу" aria-label="Поиск по вкладкам"><div id="tabResults"></div><div id="remoteTabsMenu" hidden></div>'+
        (recentlyClosed.length?row('restore','rotate-ccw','Вернуть закрытую','','Ctrl+Shift+T'):'')+row('overview','layout-grid','Обзор вкладок','','Ctrl+Shift+E')+(roomTabs().some(([,v])=>liveGroup(v))?row('toggleAllGroups','layers','Свернуть / развернуть группы','','Ctrl+Alt+G'):'')+row('new','plus','Новая вкладка','','Ctrl+T'));
    const input=$('tabQuery'),list=$('tabResults');
    input.value=old||'';
    const match=()=>{
        const q=input.value.trim().toLowerCase();
        list.innerHTML=userTabEntries().map(([key,t])=>{
            const title=t.home?'Новая вкладка':t.title;
            const info=[liveGroup(t)?.title,!inRoom(t)?pref.spaces[t.room]?.title:null,t.home?'':compactUrl(t.uri)].filter(Boolean).join(' · ');
            if(!(title+' '+info+' '+(t.home?'':t.uri)).toLowerCase().includes(q))return '';
            return '<div class="line tabResult"><button data-act="switch" data-arg="'+key+'" aria-current="'+(key===activeTabId)+'" title="'+h(t.home?'':t.uri)+'">'+tabIcon(t)+'<span>'+h(t.home?title:compactLinkTitle(title,t.uri))+(info?'<small>'+h(info)+'</small>':'')+'</span>'+(key===activeTabId?ico('check'):'')+'</button>'+button('closeOne','x','Закрыть вкладку',key)+'</div>';
        }).join('')||'<p>Вкладок не найдено</p>';
        anchorFlyout();
    };
    input.oninput=match;
    input.onkeydown=e=>{
        if(e.key==='Enter'&&!e.isComposing){e.preventDefault();list.querySelector('[data-act=switch]')?.click()}
        if(e.key==='ArrowDown'){e.preventDefault();list.querySelector('button')?.focus()}
    };
    glassCloud.mountRemoteTabs();
    match();
}
function tabBatch(id,right){
    const items=roomTabs(),start=items.findIndex(([i])=>i===id);
    if(start<0)return;
    const batch=items.filter(([i,t],index)=>i!==id&&!t.pinned&&!t.config&&(!right||index>start));
    if(!batch.length){dismiss();toast('Нет подходящих вкладок');return}
    const room=space();
    confirmAction('Закрыть вкладки ('+batch.length+')?','Закреплённые вкладки и настройки останутся открытыми. Вернуть вкладки можно через меню «Вкладки и окна».',()=>{
        const valid=batch.filter(([i,v])=>tabs.get(i)===v&&!v.pinned&&inRoom(v));
        if(!valid.length)return;
        closedSets.unshift({room,entries:valid.map(([i,v])=>({uri:v.home?'':v.uri,group:v.group,selected:i===activeTabId}))});
        closedSets.length=Math.min(12,closedSets.length);
        if(valid.some(([i])=>i===activeTabId)&&tabs.has(id))switchToTab(id);
        for(const [i] of valid)closeTab(i);
    });
    document.querySelector('#dialog .primary').textContent='Закрыть вкладки';
}
function navigationAction(action,arg){
    if(/^tabNumber[1-9]$/.test(action)){
        const items=roomTabs(),n=+action.at(-1),tab=items[n===9?items.length-1:n-1];
        if(tab)act('switch',tab[0]);
        return true;
    }
    const id=+arg||activeTabId,t=tabs.get(id);
    switch(action){
    case 'tablist':tabPicker();break;
    case 'copyAddress':{
        const uri=t?.pending||t?.uri;
        if(t&&!t.home&&!t.config&&web(uri)){navigator.clipboard.writeText(uri).then(()=>toast('Адрес скопирован'),()=>toast('Не удалось скопировать адрес'));dismiss()}
        break;}
    case 'closeAfter':case 'closeOthers':tabBatch(id,action==='closeAfter');break;
    case 'extensionsPage':openConfig('Расширения');break;
    case 'configPage':openConfig(arg);break;
    case 'escape':
        if(closeBranch(true))return true;
        if(modal==='menu'&&$('findAction')?.value){$('findAction').value='';$('findAction').oninput();return true}
        if(modal==='menu'&&$('menuReturn')){$('menuReturn').click();return true}
        return false;
    default:return false;
    }
    return true;
}
