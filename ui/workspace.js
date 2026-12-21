'use strict';
let viewMode='writer',sources=[],libraryType='',records=[],keyOrigin=0,libraryFocus,sideFocus,flyFocus;
let suspendedView=null;
let section='Внешний вид',libraryVersion=0,anchor,previousConfig=0;
const isFlyout=()=>isDesktop&&['profileMenu','markFolder','markMenu','translateNow','addons','recentFiles','splitPicker','moveRoom','downloads','menu','tabOptions','tablist','guard','groups','group','quickList','spaces','about'].includes(modal);
function initWorkspace(){
    initDuo();initToolbar();initSurface();
    if(!incognito)$('shield').insertAdjacentHTML('beforebegin','<button id="privateNew" data-act="incognito" title="Перейти в инкогнито · Ctrl+Shift+N" aria-label="Инкогнито">'+ico('hat-glasses')+'<span>Инкогнито</span></button>');
    document.querySelector('#home [data-act=themes]').dataset.act='themeDrawer';
    document.body.classList.add('pc04');
    $('rail').insertAdjacentHTML('beforebegin','<aside id="library" hidden></aside>');
    $('left').insertAdjacentHTML('beforeend','<section id="config" hidden></section>');
    $('side').insertAdjacentHTML('afterbegin',`
      <div id="divider" tabindex="0" role="separator" aria-label="Ширина панели ИИ" aria-orientation="vertical"></div>
      <button id="toPage" data-act="hideAI">${ico('arrow-left')}Назад к странице</button>
      <div id="services"></div><div id="modes"></div><div id="desk"></div>
      <div id="webTools" hidden><div class="line">${button('aiHome','square-pen','Новый чат')}<span id="hostName"></span>${button('aiReload','refresh-cw','Обновить')}</div>
      <button data-act="external">${ico('external-link')}Открыть в обычном браузере</button></div>`);
    $('bar').querySelector('[data-act=ai]').innerHTML=ico('sparkles')+'ИИ';
    $('search').querySelector('[data-act=ask]').innerHTML=ico('sparkles')+'ИИ';
    $('query').placeholder='Поиск или адрес сайта';
    $('strip').querySelector('[data-act=tablist]').title='Все вкладки';
    const split=$('divider');
    split.onpointerdown=e=>{split.setPointerCapture(e.pointerId);document.body.classList.add('sizing')};
    split.onpointermove=e=>{if(split.hasPointerCapture(e.pointerId))resizeSide(innerWidth-e.clientX)};
    split.onlostpointercapture=()=>{document.body.classList.remove('sizing');save()};
    split.onkeydown=e=>{
        if(!['ArrowLeft','ArrowRight'].includes(e.key))return;
        e.preventDefault();resizeSide($('side').offsetWidth+(e.key==='ArrowLeft'?24:-24));save();
    };
    document.addEventListener('pointerdown',e=>{
        if(e.target.closest('#sideMenu'))return;
        if(toggleTarget(e.target)===modal&&modal)return;
        if(isFlyout()&&!$('dialog').contains(e.target))closeFlyout(false);
        anchor=e.target.closest('button,.tab');
    },true);
    new ResizeObserver(()=>{if(isFlyout())anchorFlyout()}).observe($('dialog'));
}
function rememberFocus(){return {id:keyOrigin,el:document.activeElement}}
function restoreFocus(f){
    const from=activeTabId,previous=document.activeElement;
    requestAnimationFrame(()=>requestAnimationFrame(()=>{
        if(from!==activeTabId||modal||document.activeElement!==previous&&document.activeElement!==document.body)return;
        host('focus',{tabId:f?.id||0});
        if(!f?.id)(f?.el?.isConnected&&f.el!==document.body?f.el:document.querySelector('.current button'))?.focus({preventScroll:true});
    }));
}
function resizeSide(w){
    pref.pc.width=Math.max(356,Math.min(w,innerWidth-$('rail').offsetWidth-$('library').offsetWidth-390));
    fitWorkspace();
}
function fitWorkspace(){
    const visible=!$('side').hidden;
    if(innerWidth<1100&&paired){assistantView('chat');return}
    const full=visible&&(paired||innerWidth<840);
    $('left').hidden=false;
    $('main').classList.toggle('wide',full);
    $('toPage').hidden=!full;
    $('divider').hidden=full;
    $('side').classList.toggle('paired',paired);
    $('chat2').hidden=!paired;
    railLayout();
    const available=innerWidth-$('library').offsetWidth-$('rail').offsetWidth-390;
    const room=innerWidth-$('rail').offsetWidth-$('library').offsetWidth;
    const cap=pair.includes(activeTabId)&&room>=1090?room-734:available;
    const w=Math.min(cap,Math.max(356,pref.pc.width||Math.round(innerWidth*.34)));
    $('side').style.width=full?'100%':w+'px';
    $('divider').setAttribute('aria-valuenow',w);
    $('divider').setAttribute('aria-valuemin',356);
    $('divider').setAttribute('aria-valuemax',available);
    if(isFlyout())anchorFlyout();
    position();
}
function syncWorkspace(t){
    $('config').hidden=!t.config;
    if(!t.config&&$('config').childElementCount){
        if(themeEdit){themeEdit=null;apply(pref.theme)}
        $('config').replaceChildren();
    }
    if(t.config){
        $('home').hidden=$('page').hidden=true;$('bar').hidden=false;
        if(document.activeElement!==$('url'))$('url').value='glass://settings';
        $('protocol').innerHTML=ico('settings');
        $('protocol').title='Настройки GLASS';
        if(!$('config').childElementCount)renderConfig();
    }
    if($('pageTools'))$('pageTools').hidden=t.home||t.config||t.lazy;
    if($('translatePage'))$('translatePage').disabled=t.home||t.config||t.lazy;
}
function assistantView(mode,id=provider(),body=''){
    if(typeof stopRead==='function'&&['words','pageRead','fileRead'].includes(viewMode))stopRead();
    if(mode==='both'&&innerWidth<1100)return;
    if($('side').hidden)sideFocus=!active().home&&!active().config&&document.activeElement!==$('url')?{id:activeTabId}:rememberFocus();
    closeLibrary(false);dismiss();
    revealPanel($('side'));
    viewMode=mode;paired=mode==='both';
    if(pref.ai!==id){pref.ai=id;save()}
    const webMode=paired||mode==='chat';
    $('services').innerHTML=[-1,-2].map(n=>`<button data-act="provider" aria-pressed="${n===id}" data-arg="${n}">${ico(aiIcon(n))}${aiName(n)}</button>`).join('')+button('hideAI','x','Закрыть панель');
    $('modes').innerHTML=`<button data-act="prompt" aria-pressed="${mode==='writer'||mode==='pickTabs'}">Черновик</button><button data-act="chatMode" aria-pressed="${mode==='chat'}">Чат</button>`;
    $('desk').hidden=webMode;$('webTools').hidden=$('chatArea').hidden=!webMode;
    $('desk').innerHTML=body;
    $('desk').scrollTop=0;
    if(webMode){
        for(const n of paired?[-1,-2]:[id])if(!aiPages.has(n)){aiPages.set(n,aiURL(n));host(10,{tabId:n,uri:aiURL(n)})}
        showDomain();
    }else if(mode==='writer'){
        $('desk').innerHTML=`<div class="line"><h2>Черновик</h2><span class="grow"></span><button id="draftUndo" title="Вернуть предыдущий черновик" data-act="undoDraft">${ico('rotate-ccw')} Вернуть</button>${button('clearDraft','trash-2','Очистить черновик')}</div>
          <div id="pageTools"><button data-act="source" data-arg="discuss">${ico('file-text-sparkles')}Обсудить страницу</button><button data-act="source" data-arg="summary">${ico('book-open-text')}Кратко о странице</button>
          <details><summary>Выделенный текст</summary><button data-act="snippet">В заметки</button><button data-act="source" data-arg="translate">Перевести</button><button data-act="source" data-arg="explain">Объяснить</button></details></div>
          <div class="line"><b>Источники</b><span class="grow"></span><button class="link04" data-act="compareTabs">${ico('columns-2')}Сравнить вкладки</button></div>
          <div id="sources"></div><div class="line"><label for="question">Ваш вопрос</label><span class="grow"></span><small id="draftLength"></small></div>
          <textarea id="question" placeholder="Что хотите узнать?"></textarea>
          <details class="otherTools"><summary>Инструменты</summary>${toolButtons()}</details>
          <div class="draftBar"><button class="primary" data-act="copy" id="copyDraft" title="Ctrl + Enter">${ico('copy')}Копировать</button><button data-act="chatMode">Открыть ${aiName(id)}</button></div>`;
        $('translatePage').disabled=$('pageTools').hidden=active().home||active().config||active().lazy;
        $('question').oninput=e=>{draft=e.target.value;draftStatus()};
        $('question').onkeydown=e=>{if(e.ctrlKey&&e.key==='Enter'){e.preventDefault();$('copyDraft').click()}};
        refreshDraft();
    }
    fitWorkspace();host('focus');
    ($('question')||$('desk').querySelector('input,select')||$('services').querySelector('[aria-pressed=true]'))?.focus({preventScroll:true});
}
let priorDraft=null;
function rememberDraft(){
    if(draft.trim()||sources.length)priorDraft={text:draft,items:sources.slice()};
}
function draftStatus(){
    if(!$('question'))return;
    $('copyDraft').disabled=!draft.trim();
    $('draftLength').textContent=draft.length.toLocaleString('ru-RU')+' симв.';
    $('draftUndo').disabled=!priorDraft;
}
function refreshDraft(){
    if(!$('question'))return;
    $('question').value=draft;draftStatus();
    $('sources').innerHTML=sources.map((t,i)=>`<div class="line"><span>${i+1}</span><div><b title="${h(t.title)}">${h(t.title)}</b><small>${h(t.uri?domain(t.uri):'Локальный файл')}</small></div></div>`).join('')||'<small>Можно задать вопрос без источников.</small>';
}
function hideAssistant(){
    stopRead();
    if($('side').hidden)return;
    concealPanel($('side'));paired=false;batch++;fitWorkspace();restoreFocus(sideFocus);
}
function closeLibrary(focus=true){
    if(!libraryType)return;
    stopTasks();libraryType='';libraryVersion++;concealPanel($('library'),true);
    const prior=suspendedView;suspendedView=null;
    if(focus&&prior){revealPanel($('side'));paired=prior==='both'}
    fitWorkspace();if(focus)restoreFocus(libraryFocus);
}
function library(type){
    const fav=type==='favorites',panel=$('library'),term=$('filter')?.value||'';
    if(!libraryType)libraryFocus=isFlyout()?flyFocus:rememberFocus();
    $('toast').hidden=true;
    dismiss();
    if(!$('side').hidden){suspendedView=viewMode;concealPanel($('side'));paired=false}
    stopTasks();libraryType=type;const version=++libraryVersion;
    revealPanel(panel);
    panel.innerHTML=dockHeader(type)+(type==='downloads'?'<div id="files"></div>'+row('folder','folder-down','Папка загрузок'):`
        <input type="text" id="filter" aria-label="Поиск по названию или адресу" placeholder="Название или адрес">
        <div id="entries"></div>${fav?(incognito?'':importButtons()):'<button class="muted" data-act="clearHistory">Очистить историю</button>'}`);
    if(type==='downloads'){fitWorkspace();host('focus');transferList();host('downloads');panel.querySelector('[aria-pressed=true]').focus();return}
    fitWorkspace();host('focus');$('filter').value=term;$('filter').focus();
    records=[];loadLibrary(type,version);
}
function renderLibrary(){
    const term=$('filter').value.trim().toLowerCase(),now=new Date(),yesterday=new Date();
    yesterday.setDate(now.getDate()-1);
    let last='',count=0;
    $('entries').innerHTML=records.map((l,i)=>{
        if(!(l.title+' '+l.uri).toLowerCase().includes(term)||++count>resultLimit)return '';
        let heading='',time='';
        if(libraryType==='history'){
            const date=new Date(l.timestamp),day=date.toDateString();
            if(last!==day)heading='<h3>'+(day===now.toDateString()?'Сегодня':day===yesterday.toDateString()?'Вчера':date.toLocaleDateString('ru-RU',{day:'numeric',month:'long',year:'numeric'}))+'</h3>';
            last=day;time=date.toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit'});
        }
        return heading+`<div class="line entry"><button data-act="visit" data-arg="${i}" title="${h(l.uri)}">${site(l)}<span>${h(l.title)}<small>${h(domain(l.uri))}</small></span></button><small>${time}</small>${button('entryMenu','ellipsis','Действия',i)}</div>
        <div id="actions${i}" class="entryActions" hidden><button data-act="visitNew" data-arg="${i}">В новой вкладке</button><button data-act="erase" data-arg="${i}">Удалить</button></div>`;
    }).join('')+(count>resultLimit?row('moreResults','plus','Ещё результаты','',count-resultLimit):'')||'<p>'+(term?'Нет результатов. Попробуйте другое название или адрес.':libraryType==='history'?'История пока пуста. Здесь появятся посещённые страницы.':'Сохраните страницу через Ctrl+D, чтобы добавить закладку.')+'</p>';
}

function anchorFlyout(){
    const el=$('dialog'),r=(modal==='profileMenu'?$('profileButton'):modal==='translateNow'?$('translateButton'):modal==='recentFiles'?$('transfers'):modal==='addons'?$('addonButton'):modal==='menu'?document.querySelector('#bar [data-act=menu]'):modal==='tablist'?document.querySelector('#strip [data-act=tablist]'):anchor)?.getBoundingClientRect();
    if(modal==='splitPicker'&&!$('page').hidden&&$('left').clientWidth>=730&&!pair.includes(activeTabId)){
        const box=$('page').getBoundingClientRect(),width=$('left').getBoundingClientRect().right-box.right-14;
        el.style.cssText='top:'+box.top+'px;left:'+(box.right+8)+'px;width:'+width+'px;height:'+box.height+'px;max-height:'+box.height+'px';
        position();return;
    }
    const tab=modal==='tabOptions'&&r;
    const rail=tab&&!$('rail').hidden;
    const x=modal==='splitPicker'?$('left').getBoundingClientRect().right-el.offsetWidth-8:tab?(rail?r.right+6:r.left):(r?.right||innerWidth)-el.offsetWidth+6;
    const y=modal==='splitPicker'?Math.max($('bar').getBoundingClientRect().bottom,$('bookShelf').getBoundingClientRect().bottom)+6:Math.min(innerHeight-190,Math.max(44,rail?Math.min(r.top,innerHeight-el.offsetHeight-8):r?.bottom||44));
    const limit=innerWidth-el.offsetWidth-6,space=branchMin+branchGap+8;
    let left=Math.max(6,Math.min(limit,x));
    // Keep a full column available even for a tab near the middle.
    if((tab||modal==='menu')&&limit>=space&&left<space&&innerWidth-left-el.offsetWidth<space)
        left=left>limit/2?space:innerWidth-el.offsetWidth-space;
    el.style.cssText='top:'+y+'px;max-height:'+(innerHeight-y-8)+'px;left:'+left+'px';
    layoutBranch();
    position();
}
function closeFlyout(focus=true){
    if(!isFlyout())return;
    dismiss();if(focus)restoreFocus(flyFocus);
}
function embedded(type,title,body){
    if(type==='downloads')$('toast').hidden=true;
    if(type==='pickTabs'||type==='localDialog'){
        assistantView(type,provider(),'<div class="line">'+button('prompt','arrow-left','К черновику')+'<h2>'+title+'</h2></div>'+body);
        return true;
    }
    if(type==='themes'&&active().config){$('sectionBody').innerHTML=body;return true}
    $('dialog').style.cssText='';
    if(!isFlyout())flyFocus=rememberFocus();
    return false;
}
function openConfig(name=section){
    dismiss();closeLibrary(false);
    if($('left').hidden)hideAssistant();
    section=name;
    let id=[...tabs.keys()].find(i=>tabs.get(i).config&&inRoom(tabs.get(i)));
    if(!active().config)previousConfig=activeTabId;
    if(!id){
        id=createNewTab(false);
        Object.assign(tabs.get(id),{home:false,config:true,title:'Настройки'});
    }
    if(activeTabId!==id)switchToTab(id);else renderConfig();
    host('focus');
}
function renderConfig(){
    if(themeEdit){themeEdit=null;apply(pref.theme)}
    const opt=pref.pc;
    configFrame();
    if(dailySettings())return;
    if(['Перенос данных','Расширения','О Glass'].includes(section))return renderExtras();
    if(section==='Главная'){
        $('sectionBody').innerHTML=widgetSettings()+'<h3>Ссылки</h3><div class="settings">'+row('quickList','layout-grid','Быстрый доступ')+row('groups','folder-open','Сохранённые группы')+'</div><h3>Окно</h3>'+screenOptions()+toolSettings();
        bindWidgetSettings();bindToolSettings();return;
    }
    if(section==='Внешний вид')return showThemes();
    const pages={
        'Вкладки':'<h3>Расположение и запуск</h3><div class="settings">'+row('orientation','panel-left','Панель вкладок','',opt.vertical?'Слева':'Сверху')+densitySetting()+
        (incognito||additional?'<p>Это окно не восстанавливается после закрытия.</p>':row('restoreMode','history','Восстанавливать вкладки','',opt.restore?'Вкл.':'Выкл.'))+
        '</div><h3>Производительность</h3><div class="settings">'+ecoRow()+'<label class="setting">Приостанавливать фоновые вкладки<select id="rest" '+(opt.eco?'disabled':'')+'>'+[0,5,15,30,60].map(i=>`<option value="${i}" ${i===opt.rest?'selected':''}>${i?i+' мин':'Никогда'}</option>`).join('')+'</select></label>'+
        row('tasks','monitor','Диспетчер задач')+'</div><p>Ctrl + 1–8 переключают вкладки по порядку, Ctrl + 9 открывает последнюю.</p>',
        'Поиск':'<h3>Поисковая система</h3><div class="settings">'+Object.keys(engines).map(v=>row('chooseEngine','globe',v,v,v===pref.engine?'Выбрано':'')).join('')+'</div><p>При вводе поискового запроса Glass получает варианты от выбранной системы. В инкогнито используются только локальные совпадения.</p>',
        'Приватность':exceptionRows()+row('filterMode','shield-check','Фильтр рекламы','',opt.filter?'Вкл.':'Выкл.')+row('history','history','История')+row('incognito','hat-glasses',incognito?'Обычный режим':'Инкогнито')+(incognito?row('endPrivate','x','Завершить инкогнито'):'')+'<p>При переключении режимов приватные вкладки остаются открытыми. История инкогнито не записывается. Скачанные файлы остаются на компьютере.</p>'+(incognito?comfortSettings():row('section','lock-keyhole','Пароли и параметры сайтов','Сайты')),
        'ИИ':row('prompt','sparkles','Черновик','',aiName(provider()))+row('localOpen','monitor','Локальный чат Ollama')+'<p>Сайты ChatGPT и Gemini открываются по запросу. Страницы не отправляются автоматически. Для локального чата запустите Ollama с установленной моделью.</p>'
    };
    $('sectionBody').innerHTML=pages[section];bindDeny();
    if($('tabDensity'))$('tabDensity').onchange=e=>{pref.pc.density=e.target.value;updateDensity();save()};
}
function workspaceAction(action,arg){
    if(dailyAction(action,arg)||toolbarAction(action,arg)||navigationAction(action,arg)||clusterAction(action,arg))return true;
    if(releaseAction(action,arg)||ideasAction(action,arg))return true;
    if(connectAction(action,arg))return true;
    if(comfortAction(action,arg))return true;
    if(extrasAction(action,arg))return true;
    if(perfAction(action,arg))return true;
    if(duoAction(action,arg))return true;
    const id=+arg,rec=records[id],t=active();
    switch(action){
    case 'escape':
        if(!$('addressMatches').hidden){clearMatches();break}
        if(isFlyout())closeFlyout();
        else if(modal)dismiss();
        else if(libraryType)closeLibrary();
        else if(document.activeElement===$('url'))$('url').blur();
        else if(!$('side').hidden)hideAssistant();
        else if(focusMode)setFocusMode(false);
        else if(t.config)act('back');
        else $('query').blur();
        break;
    case 'downloads':case 'history':case 'favorites':
        if(libraryType===action)closeLibrary();else library(action);break;
    case 'closeLibrary':closeLibrary();break;
    case 'entryMenu':{
        const menu=$('actions'+id),open=menu.hidden;
        $$('.entryActions').forEach(e=>e.hidden=true);menu.hidden=!open;
        if(open&&libraryType==='favorites'&&!menu.querySelector('[data-act=editBookmark]'))menu.insertAdjacentHTML('afterbegin',button('editBookmark','pencil','Изменить название',id));
        if(open)menu.querySelector('button').focus();break;
    }
    case 'visit':case 'visitNew':
        closeLibrary(false);if(action==='visitNew')createNewTab(true,rec.uri);else navigate(rec.uri);break;
    case 'editBookmark':if(libraryType==='favorites'&&rec)editMark(rec);break;
    case 'erase':{
        const type=libraryType,refresh=()=>{if(type===libraryType)library(type)};
        if(type==='history')removeHistoryItem(rec.id,refresh);
        else removeFavorite(rec.uri,()=>{for(const tab of tabs.values())if(tab.uri===rec.uri)tab.isFavorite=false;updateStar();removeMarkPlacement(rec.uri);refreshBookmarks();refresh()});
        break;
    }
    case 'ai':if($('side').hidden)assistantView('writer');else hideAssistant();break;
    case 'ask':{
        const q=$('query').value.trim();
        if(!$('side').hidden&&(!q||q===draft)){hideAssistant();break}
        if(q&&q!==draft){rememberDraft();draft=q;sources=[]}
        assistantView('writer');break;
    }
    case 'undoDraft':{
        if(!priorDraft)break;
        const old=priorDraft;priorDraft={text:draft,items:sources.slice()};
        draft=old.text;sources=old.items;refreshDraft();$('question').focus();break;
    }
    case 'provider':assistantView(paired?'both':viewMode==='writer'?'writer':'chat',id);break;
    case 'chatMode':assistantView('chat');break;
    case 'clearDraft':rememberDraft();draft='';sources=[];refreshDraft();break;
    case 'new':case 'switch':case 'address':case 'next':case 'previous':closeLibrary(false);return false;
    case 'menu':commandMenu([...ideaMenu(),
        ['tablist','list-filter','Все вкладки'],...(recentlyClosed.length?[['restore','rotate-ccw','Вернуть вкладку','','Ctrl+Shift+T']]:[]),
        ...(!t.pinned?[['editCluster','folder',liveGroup(t)?'Настроить группу':'Добавить в группу',activeTabId]]:[]),
        ...(eligible(activeTabId)?[['copyAddress','link-2','Скопировать адрес',activeTabId]]:[]),
        ...(incognito?[]:[['extensionsPage','layers','Расширения']]),
        ['new','plus','Новая вкладка','','Ctrl+T'],['incognito','hat-glasses',incognito?'Обычный режим':'Инкогнито','','Ctrl+Shift+N'],
        ...(incognito?[['endPrivate','x','Завершить инкогнито']]:[]),
        ...(!t.home&&!t.config?[['phoneQR','layout-grid','На телефон · QR-код'],['article','book-open-text','Режим чтения','','F9'],['translateNow','languages','Перевести страницу'],['floatVideo','monitor','Картинка в картинке','','Ctrl+Shift+P']]:[]),
        ['split','columns-2',pair.includes(activeTabId)?'Завершить разделение':'Две страницы','','Ctrl+Shift+D'],
        ['focusMode','maximize-2',focusMode?'Выйти из фокуса':'Режим фокуса','','Ctrl+Shift+F'],
        ['spaces','layers','Пространства','',space().title],...(incognito?[]:[['profileMenu','user-round','Аккаунт Glass'],['connect','monitor','Мои устройства']]),['feedback','message-circle','Обратная связь'],
        ['home','house','Главная','','Alt+Home'],['overview','layout-grid','Обзор вкладок','','Ctrl+Shift+E'],
        ['orientation','panel-left','Вкладки '+(pref.pc.vertical?'сверху':'слева'),'','Ctrl+Shift+U'],
        ['favorites','bookmark','Закладки','','Ctrl+B'],['history','history','История','','Ctrl+H'],
        ['downloads','download','Загрузки','','Ctrl+J'],['guard','shield-check','Фильтр рекламы'],
        ['quickList','layout-grid','Быстрый доступ'],['groups','folder-open','Группы вкладок'],
        ['pageFind','search','Найти на странице','','Ctrl+F'],['findWords','search','Поиск во вкладках','','Ctrl+Shift+K'],['voiceBox','mic','Команды'],['tasks','monitor','Диспетчер задач','','Ctrl+Shift+M'],['settings','settings','Настройки','','Ctrl+,'],...(incognito?[]:[['extras','file-up','Перенос данных']]),['about','info','О браузере','','1.0']
    ]);break;
    case 'themeDrawer':closeLibrary(false);if(!$('side').hidden)hideAssistant();showThemes();$('dialog').querySelector('[data-act=dismiss]').focus();break;
    case 'themes':openConfig('Внешний вид');break;
    case 'engine':openConfig('Поиск');break;
    case 'section':section=arg;renderConfig();break;
    case 'chooseEngine':pref.engine=arg;save();renderConfig();break;
    case 'apply':pref.theme=themeEdit;themeEdit=null;changed();renderConfig();toast('Оформление сохранено');break;
    case 'orientation':case 'filterMode':
        if(!t.config||modal)return false;
        desktopAction(action,arg);dismiss();renderConfig();break;
    case 'back':case 'home':
        if(!t.config)return false;
        if(action==='back'){
            const settingsId=activeTabId;
            if(previousConfig!==settingsId&&tabs.has(previousConfig)&&inRoom(tabs.get(previousConfig)))switchToTab(previousConfig);
            closeTab(settingsId);
        }
        else createNewTab();break;
    case 'reload':if(t.config){renderConfig();break}return false;
    case 'bookmark':if(!t.config)return false;library('favorites');break;
    case 'openFile':
        if(!transfers.some(f=>f.id===id&&f.complete))break;
        if(!/\.(txt|png|jpe?g|gif|webp|pdf|mp[34]|wav|webm)$/i.test(transfers.find(f=>f.id===id).name)){
            dialog('openConfirm','Открыть файл?','info','<p>'+h(transfers.find(f=>f.id===id).name)+'</p><p>Открывайте файлы только из знакомых источников.</p><button class="primary" data-act="confirm">Открыть файл</button>');
            navAction=()=>host('openFile',{id});break;
        }
        return false;
    default:return false;
    }
    return true;
}
