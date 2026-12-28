'use strict';
let viewMode='writer',sources=[],libraryType='',records=[],keyOrigin=0,libraryFocus,sideFocus,flyFocus;
let suspendedView=null,assistantSession=0;
const ordinaryChatMode=()=>['bumper','chat','both','gemChat'].includes(viewMode);
function assistantCanAutoDismiss(){
    return !$('side').hidden&&ordinaryChatMode()&&
        !(viewMode==='bumper'&&typeof glassBumper!=='undefined'&&glassBumper.keepOpenForPageInteraction());
}
function dismissOutsideChat(){
    if(assistantCanAutoDismiss())hideAssistant(false,true);
}
function assistantOwnsDialogTarget(target){
    return !!target.closest('#dialog,#sideMenu')&&/^bumper/i.test(modal);
}
// This grant belongs to the current shell. Never put it in preferences or cloud sync.
let aiPageAccess=false;
function aiAccessSwitch(){
    return '<label class="aiAccess"><span>Чтение вкладок для ИИ</span><input type="checkbox" role="switch" data-ai-access '+(aiPageAccess?'checked':'')+'></label>';
}

// This chip describes potential context. It never reads or sends a page.
let aiScopeLayout=null,aiScopeSignature='';
function aiScopeMarkup(){
    return '<div id="aiAccessRow" class="aiAccessRow">'+aiAccessSwitch()+
        '<button type="button" id="aiScopeButton" hidden aria-expanded="false" aria-controls="aiScopeDetails">'+
        '<span class="aiScopeIcon" aria-hidden="true">'+ico('eye-off')+'</span><span class="aiScopeCount">0</span>'+ico('chevron-down')+
        '</button><button type="button" id="voiceWakeSwitch" class="glassVoiceControl voiceWakeSwitch" role="switch" aria-checked="false" aria-label="Голосовая активация: ждёт фразу Гоша, слушай" data-voice-action="wake" hidden><span class="voiceWakeText"><b class="voiceWakeLabel">Голосовая активация</b><small class="voiceWakeStatus">«Гоша, слушай»</small></span><span class="voiceWakeLever" aria-hidden="true"></span></button><div id="aiScopeDetails" hidden class="aiScopeDetails" role="region" aria-label="Доступные вкладки ИИ"></div></div>';
}
function closeAiPageScope(){
    const b=$('aiScopeButton'),details=$('aiScopeDetails');if(!b||!details)return;
    if(!details.hidden){b.setAttribute('aria-expanded','false');details.hidden=true;}
}
function updateAiPageScope(rects){
    const t=active(),id=activeTabId;
    if(Array.isArray(rects))aiScopeLayout=t&&rects.some(r=>r.id===id&&r.w>0&&r.h>0)?{id,uri:t.uri}:null;
    const b=$('aiScopeButton'),details=$('aiScopeDetails'),side=$('side');if(!b||!details||!side)return;
    const show=!incognito&&viewMode==='bumper'&&!side.hidden&&!side.inert;
    b.hidden=!show;
    if(!show){closeAiPageScope();if(aiScopeSignature){details.replaceChildren();aiScopeSignature='';}return;}
    const eligible=aiPageAccess&&!document.hidden&&id>0&&t&&!t.home&&!t.config&&!t.lazy&&!t.sleeping&&!t.popupIntent&&!t.failure&&!t.reputation&&!t.isLoading&&
        web(t.uri)&&aiScopeLayout?.id===id&&aiScopeLayout.uri===t.uri&&!$('main').classList.contains('wide');
    const stage=eligible&&typeof glassBumper!=='undefined'?glassBumper.pageScopeState(id,t.uri):'';
    const title=eligible?String(t.title||domain(t.uri)).slice(0,200):'';
    const hostName=eligible?domain(t.uri):'';
    const marker=eligible?siteMark(t):'';
    const signature=JSON.stringify([!!eligible,aiPageAccess,title,hostName,marker,stage]);
    if(signature===aiScopeSignature)return;aiScopeSignature=signature;
    b.classList.toggle('hasPage',!!eligible);
    b.querySelector('.aiScopeCount').textContent=eligible?'1':'0';
    b.querySelector('.aiScopeIcon').innerHTML=ico(eligible?'eye':'eye-off');
    b.title=eligible?'1 вкладка доступна по запросу':aiPageAccess?'Нет доступной вкладки':'Чтение вкладок выключено';
    b.setAttribute('aria-label',b.title+'. Показать подробности');
    details.innerHTML='<header><b>Контекст вкладок</b><small>'+(eligible?'Доступна 1 вкладка':'Нет доступных вкладок')+'</small></header>'+
        (eligible?'<ul class="aiScopeList"><li class="aiScopeActive"><span class="aiScopeSite">'+marker+'</span><span class="aiScopeText"><b title="'+h(title)+'">'+h(title)+'</b><small>'+h(hostName)+'</small></span><span class="aiScopeTag">'+h(stage||'Активная')+'</span></li></ul>':
        '<p class="aiScopeEmpty">'+(aiPageAccess?'Откройте видимую загруженную веб-страницу.':'Включите чтение вкладок, чтобы помощник мог использовать текущую страницу по вашему запросу.')+'</p>')+
        '<p class="aiScopeNote">Только активная страница, по вашей команде. Список показывает доступность, а не факт чтения или отправки содержимого.</p>';
}
function bindAiPageScope(){
    const b=$('aiScopeButton'),details=$('aiScopeDetails'),row=$('aiAccessRow');if(!b||!details||!row)return;
    b.onclick=()=>{updateAiPageScope();if(b.hidden)return;const open=details.hidden;details.hidden=!open;b.setAttribute('aria-expanded',String(open));};
    row.addEventListener('keydown',e=>{if(e.key==='Escape'&&!details.hidden){e.preventDefault();e.stopPropagation();closeAiPageScope();b.focus();}});
    document.addEventListener('visibilitychange',()=>updateAiPageScope());
}

function allowAiRead(){
    if(aiPageAccess)return true;
    toast('Разрешите чтение вкладок в панели ИИ или в настройках ИИ');
    return false;
}
function setAiPageAccess(on){
    aiPageAccess=on===true;
    host('aiPageAccess',{enabled:aiPageAccess});
    for(const input of $$('[data-ai-access]'))input.checked=aiPageAccess;
    if(!aiPageAccess){
        ++batch;clips=[];
        glassBumper.revokePage();
        if(viewMode==='pickTabs'&&!$('side').hidden)pickTabs();
    }
    updateAiPageScope();
    toast(aiPageAccess?'Чтение по запросу разрешено до закрытия окна':'Чтение выключено. Уже созданные черновики сохранены.');
}
let section='Внешний вид',libraryVersion=0,anchor,previousConfig=0;
const isFlyout=()=>isDesktop&&['gMenu','profileMenu','markFolder','markMenu','quickContext','translateNow','addons','recentFiles','splitPicker','moveRoom','downloads','menu','tabOptions','tablist','guard','groups','group','quickList','spaces','about','arcNotifications','miniMusic','topShelf'].includes(modal);
// Resolve from the button that initiated the action, not the contents of its menu.
let panelClickSide='',dialogAnchorSide='',panelClickSequence=0,lastLibrarySide='right';
let contextPoint=null;
function contextAt(e,target){
    const box=target?.getBoundingClientRect();
    const mouse=e?.type==='contextmenu'&&(e.clientX!==0||e.clientY!==0);
    contextPoint={x:mouse?e.clientX:box?.left||8,y:mouse?e.clientY:box?.bottom||44};
}
const contextualFlyout=()=>['tabOptions','markMenu','quickContext'].includes(modal);

function elementPanelSide(node){
    if(!node?.isConnected)return '';
    const r=node.getBoundingClientRect();
    return r.width>0&&r.height>0?(r.left+r.right<innerWidth?'left':'right'):'';
}
function librarySide(){return $('library')?.dataset.panelSide==='left'?'left':'right'}
function modalPanelSide(){
    const id={gMenu:'glassCommandButton',profileMenu:elementPanelSide($('profileButton'))?'profileButton':'glassCommandButton',recentFiles:'transfers',addons:'addonButton',translateNow:'translateButton',miniMusic:'gtplayer',topShelf:'gtshelfBtn'}[modal];
    return (id&&elementPanelSide($(id)))||dialogAnchorSide||elementPanelSide(anchor)||'right';
}
function requestedLibrarySide(){
    return panelClickSide||(modal?modalPanelSide():'')||(libraryType?librarySide():lastLibrarySide);
}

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
      <div id="services"></div><div id="modes"></div>${aiScopeMarkup()}<div id="desk"></div>
      <div id="webTools" hidden><div class="line">${button('aiHome','square-pen','Новый чат')}<span id="hostName"></span>${button('aiReload','refresh-cw','Обновить')}</div>
      <button data-act="external">${ico('external-link')}Открыть в обычном браузере</button></div>`);
    document.addEventListener('change',e=>{if(e.target.matches('[data-ai-access]'))setAiPageAccess(e.target.checked)});
    bindAiPageScope();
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
    document.addEventListener('click',e=>{
        const trigger=e.target.closest('button,[data-act]');
        if(!trigger)return;
        const token=++panelClickSequence;
        panelClickSide=trigger.closest('#library')?librarySide():trigger.closest('#dialog,#sideMenu')?modalPanelSide():elementPanelSide(trigger);
        setTimeout(()=>{if(panelClickSequence===token)panelClickSide=''},0);
    },true);
    // Do not collapse before the clicked element has received its action. The
    // side panel changes page geometry during dismissal, so a pointerdown
    // collapse would move the intended target underneath the user's pointer.
    new MutationObserver(()=>host('chatVisible',{visible:!$('side').hidden&&!$('side').inert&&ordinaryChatMode()}))
        .observe($('side'),{attributes:true,attributeFilter:['hidden','inert']});
    const outsideChat=e=>{
        if(e.button!==0&&e.type!=='contextmenu'&&e.button!==1)return;
        const panel=$('side'),target=e.target;
        if(!panel||!assistantCanAutoDismiss()||!(target instanceof Element))return;
        if(target.closest('#side,#homeAsk,[data-act=ai],[data-act=ask],[data-act=bumperOpen],[data-act=prompt],[data-act=chatMode]')||
            assistantOwnsDialogTarget(target))return;
        const session=assistantSession;
        setTimeout(()=>{
            if(session===assistantSession)dismissOutsideChat();
        },0);
    };
    document.addEventListener('click',outsideChat,true);
    document.addEventListener('auxclick',outsideChat,true);
    document.addEventListener('contextmenu',outsideChat,true);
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
    pref.pc.width=Math.max(356,Math.min(w,innerWidth-$('rail').offsetWidth-($('arcRail')?.offsetWidth||0)-$('library').offsetWidth-390));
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
    const room=innerWidth-$('rail').offsetWidth-($('arcRail')?.offsetWidth||0)-$('library').offsetWidth;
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
        $('protocol').classList.remove('domainWarning');$('protocol').innerHTML=ico('settings');
        $('protocol').title='Настройки GLASS';
        if(!$('config').childElementCount)renderConfig();
    }
    if($('pageTools'))$('pageTools').hidden=t.home||t.config||t.lazy;
    if($('translatePage'))$('translatePage').disabled=t.home||t.config||t.lazy;
}
function assistantView(mode,id=provider(),body=''){
    if(viewMode==='bumper'&&mode!=='bumper'&&typeof glassBumper!=='undefined')glassBumper.leave();
    if(typeof stopRead==='function'&&['words','pageRead','fileRead'].includes(viewMode))stopRead();
    if(mode==='both'&&innerWidth<1100)return;
    if($('side').hidden)sideFocus=!active().home&&!active().config&&document.activeElement!==$('url')?{id:activeTabId}:rememberFocus();
    closeLibrary(false);dismiss();
    revealPanel($('side'));
    assistantSession++;viewMode=mode;paired=mode==='both';host('chatVisible',{visible:ordinaryChatMode()});
    if(pref.ai!==id){pref.ai=id;save()}
    const webMode=paired||mode==='chat';
    $('services').innerHTML=(mode==='bumper'?'<div class="bumperServiceHeader">'+ico('sparkles')+'<span><b>GLASS AI</b><small>Встроенный помощник</small></span></div>':[-1,-2].map(n=>`<button data-act="provider" aria-pressed="${n===id}" data-arg="${n}">${ico(aiIcon(n))}${aiName(n)}</button>`).join(''))+button('hideAI','x','Закрыть панель');
    $('modes').innerHTML=`<button data-act="bumperOpen" aria-pressed="${mode==='bumper'}">${h(glassBumper.name())}</button><button data-act="prompt" aria-pressed="${mode==='writer'||mode==='pickTabs'}">Черновик</button><button data-act="chatMode" aria-pressed="${mode==='chat'}">Веб-чаты</button>`;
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
    fitWorkspace();updateAiPageScope();host('focus');
    ($('bumperInput')||$('question')||$('desk').querySelector('input,select')||$('services').querySelector('[aria-pressed=true]'))?.focus({preventScroll:true});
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
function hideAssistant(focus=true,preserveDraft=true){
    if(viewMode==='bumper'&&typeof glassBumper!=='undefined')glassBumper.leave(preserveDraft);
    stopRead();
    if($('side').hidden)return;
    assistantSession++;host('chatVisible',{visible:false});
    concealPanel($('side'));paired=false;batch++;closeAiPageScope();updateAiPageScope();fitWorkspace();if(focus)restoreFocus(sideFocus);
}
function closeLibrary(focus=true){
    if(!libraryType)return;
    closeDownloadMenu(false,false);closeEntryMenu();stopTasks();libraryType='';libraryVersion++;concealPanel($('library'),true);
    const prior=suspendedView;suspendedView=null;
    if(focus&&prior==='bumper'&&typeof glassBumper!=='undefined'){glassBumper.open();return}
    if(focus&&prior){revealPanel($('side'));paired=prior==='both'}
    fitWorkspace();if(focus)restoreFocus(libraryFocus);
}
function beginLibraryPanel(type,{side=requestedLibrarySide()}={}){
    const panel=$('library');
    if(!libraryType)libraryFocus=isFlyout()?flyFocus:rememberFocus();
    $('toast').hidden=true;
    dismiss();
    if(!$('side').hidden){
        if(assistantCanAutoDismiss()){suspendedView=null;hideAssistant(false,true)}
        else{if(viewMode==='bumper'&&typeof glassBumper!=='undefined')glassBumper.leave();suspendedView=viewMode;concealPanel($('side'));paired=false}
    }
    stopTasks();libraryType=type;
    const version=++libraryVersion;
    if(librarySide()!==side){
        panel.panelMotion?.cancel();
        panel.classList.remove('leaving');
        panel.hidden=true;panel.inert=true;
    }
    panel.dataset.panelSide=side;panel.dataset.panelKind=type;lastLibrarySide=side;
    revealPanel(panel);
    return {panel,version};
}
function library(type,{searchOnly=false,side=requestedLibrarySide()}={}){
    const fav=type==='favorites',term=$('filter')?.value||'';
    closeDownloadMenu(false,false);const {panel,version}=beginLibraryPanel(type,{side});
    panel.innerHTML=dockHeader(type)+(type==='downloads'?'<input id="downloadFilter" type="text" aria-label="Поиск загрузок по названию или сайту" placeholder="Найти загрузку"><div id="files"></div>'+row('folder','folder-down','Папка загрузок'):`
        <input type="text" id="filter" aria-label="Поиск по названию или адресу" placeholder="Название или адрес">
        ${fav?'':'<label class="profileHistoryFilter"><input type="checkbox" id="historySearchOnly"'+(searchOnly?' checked':'')+'><span>Только отправленные запросы</span></label>'}
        <div id="entries"></div>${fav?(incognito?'':importButtons()):'<button id="clearLibraryHistory" class="muted" data-act="clearHistory">Очистить всю историю</button>'}`);
    if(type==='downloads'){fitWorkspace();host('focus');$('downloadFilter').oninput=transferList;transferList();host('downloads');panel.querySelector('[aria-pressed=true]').focus();return}
    fitWorkspace();host('focus');$('filter').value=term;$('filter').focus();
    records=[];
    if($('historySearchOnly')){
        const filter=$('historySearchOnly'),clear=$('clearLibraryHistory');
        clear.hidden=filter.checked;
        filter.onchange=()=>{clear.hidden=filter.checked;resultLimit=80;renderLibrary();$('entries').scrollTop=0};
    }
    loadLibrary(type,version);
}
function closeEntryMenu(focus=false){
    const menu=document.querySelector('#entries .entryActions:not([hidden])');
    if(!menu)return false;
    menu.hidden=true;
    const trigger=$('entries')?.querySelector('[aria-controls="'+menu.id+'"]');
    trigger?.setAttribute('aria-expanded','false');
    if(focus)trigger?.focus({preventScroll:true});
    return true;
}
function renderLibrary(){
    const term=$('filter').value.trim().toLowerCase(),now=new Date(),yesterday=new Date();
    yesterday.setDate(now.getDate()-1);
    const searchOnly=libraryType==='history'&&!!$('historySearchOnly')?.checked;
    let last='',count=0;
    $('entries').innerHTML=records.map((l,i)=>{
        const query=l.localSearch?l.title:null;
        if((searchOnly&&!query)||!((query||l.title)+' '+l.uri).toLowerCase().includes(term)||++count>resultLimit)return '';
        let heading='',time='';
        if(libraryType==='history'){
            const date=new Date(l.timestamp),day=date.toDateString();
            if(last!==day)heading='<h3>'+(day===now.toDateString()?'Сегодня':day===yesterday.toDateString()?'Вчера':date.toLocaleDateString('ru-RU',{day:'numeric',month:'long',year:'numeric'}))+'</h3>';
            last=day;time=date.toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit'});
        }
        return heading+`<div class="line entry"><button data-act="visit" data-arg="${i}" title="${h(l.uri)}">${query?ico('search'):site(l)}<span>${h(query||compactLinkTitle(l.title,l.uri))}<small>${query?'Поисковый запрос · ':''}${h(compactUrl(l.uri))}</small></span></button><small>${time}</small><button type="button" class="entryMore" data-act="entryMenu" data-arg="${i}" aria-label="Действия" title="Действия" aria-expanded="false" aria-controls="actions${i}">${ico('ellipsis')}</button></div>
        <div id="actions${i}" class="entryActions" hidden><button type="button" data-act="visitNew" data-arg="${i}">${ico('external-link')} В новой вкладке</button><button type="button" data-act="visitBackground" data-arg="${i}">${ico('panels-top-left')} В фоне</button><button type="button" data-act="copyEntry" data-arg="${i}">${ico('link-2')} Копировать адрес</button><button type="button" data-act="erase" data-arg="${i}">${ico('trash-2')} Удалить</button></div>`;
    }).join('')+(count>resultLimit?row('moreResults','plus','Ещё результаты','',count-resultLimit):'')||'<p>'+(term?'Нет результатов. Попробуйте другое название или адрес.':searchOnly?'История поиска пока пуста.':libraryType==='history'?'История пока пуста. Здесь появятся посещённые страницы.':'Сохраните страницу через Ctrl+D, чтобы добавить закладку.')+'</p>';
}

function anchorFlyout(){
    const dock=Math.max(0,Math.min(innerHeight-80,parseFloat(getComputedStyle(document.body).getPropertyValue('--dockInset'))||0));
    const bottom=innerHeight-dock;
    const el=$('dialog');
    if(contextualFlyout()&&contextPoint){
        const w=el.offsetWidth,h=el.offsetHeight,margin=8;
        let x=contextPoint.x+3,y=contextPoint.y+3;
        if(x+w>innerWidth-margin)x=contextPoint.x-w-3;
        if(y+h>bottom-margin)y=contextPoint.y-h-3;
        x=Math.max(margin,Math.min(x,innerWidth-w-margin));
        y=Math.max(margin,Math.min(y,bottom-h-margin));
        el.style.cssText='top:'+y+'px;left:'+x+'px;max-height:'+Math.max(72,bottom-y-margin)+'px';
        layoutBranch();position();return;
    }
    if(modal==='miniMusic'||modal==='topShelf'){
        const button=$(modal==='miniMusic'?'gtplayer':'gtshelfBtn'),rect=button?.getBoundingClientRect();
        if(!rect)return;
        const w=el.offsetWidth,h=el.offsetHeight;
        const horizontal=!!button.closest('#strip')||!!button.closest('#bar')&&!button.closest('#rail');
        const x=horizontal?rect.left+(rect.width-w)/2:rect.left<innerWidth/2?rect.right+9:rect.left-w-9;
        const top=Math.max(6,Math.min(horizontal?rect.bottom+6:rect.top,bottom-h-6));
        el.style.cssText='top:'+top+'px;left:'+Math.max(6,Math.min(x,innerWidth-w-6))+'px;max-height:'+Math.max(80,bottom-top-6)+'px';
        position();return;
    }
    if(modal==='arcNotifications'){
        const button=document.querySelector('[data-act=arcNotifications].arcBell');
        const rect=button?.getBoundingClientRect();
        const top=Math.max(8,Math.min(rect&&rect.height>0?rect.bottom+8:Math.max(46,$('bar').getBoundingClientRect().bottom+8),Math.max(8,bottom-170)));
        el.style.cssText='top:'+top+'px;left:'+Math.max(6,innerWidth-el.offsetWidth-12)+'px;max-height:'+Math.min(460,Math.max(100,bottom-top-8))+'px;';
        position();return;
    }
    const visibleTool=(id,act)=>elementPanelSide($(id))?$(id):document.querySelector('#arcRail [data-act='+act+']')||anchor;
    const r=(modal==='gMenu'?$('glassCommandButton'):modal==='profileMenu'?(elementPanelSide($('profileButton'))?$('profileButton'):$('glassCommandButton')):modal==='translateNow'?visibleTool('translateButton','translateNow'):modal==='recentFiles'?visibleTool('transfers','recentFiles'):modal==='addons'?visibleTool('addonButton','addons'):modal==='menu'?document.querySelector('#bar [data-act=menu]'):modal==='tablist'?(elementPanelSide(anchor)&&anchor.dataset.act==='tablist'?anchor:$('gtTabSearch')||document.querySelector('#strip [data-act=tablist]')):anchor)?.getBoundingClientRect();
    if(modal==='splitPicker'&&!$('page').hidden&&$('left').clientWidth>=730&&!pair.includes(activeTabId)){
        const box=$('page').getBoundingClientRect(),width=$('left').getBoundingClientRect().right-box.right-14;
        const height=Math.min(box.height,bottom-box.top-8);
        if(width>=180&&height>=72){
            el.style.cssText='top:'+box.top+'px;left:'+(box.right+8)+'px;width:'+width+'px;height:'+height+'px;max-height:'+height+'px';
            position();return;
        }
    }
    const tab=modal==='tabOptions'&&r;
    const rail=tab&&!$('rail').hidden;
    const x=modal==='splitPicker'?$('left').getBoundingClientRect().right-el.offsetWidth-8:tab?(rail?r.right+6:r.left):(r?.right||innerWidth)-el.offsetWidth+6;
    const desiredY=modal==='splitPicker'?Math.max($('bar').getBoundingClientRect().bottom,$('bookShelf').getBoundingClientRect().bottom)+6:Math.max(44,rail?Math.min(r.top,bottom-el.offsetHeight-8):r?.bottom||44);
    // Leave room for the scrollable body, even in a short docked window.
    const y=Math.max(6,Math.min(desiredY,Math.max(6,bottom-190)));
    const limit=innerWidth-el.offsetWidth-6,space=branchMin+branchGap+8;
    let left=Math.max(6,Math.min(limit,x));
    // Keep a full column available even for a tab near the middle.
    if((tab||modal==='menu')&&limit>=space&&left<space&&innerWidth-left-el.offsetWidth<space)
        left=left>limit/2?space:innerWidth-el.offsetWidth-space;
    el.style.cssText='top:'+y+'px;max-height:'+Math.max(0,bottom-y-8)+'px;left:'+left+'px';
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
    dialogAnchorSide=panelClickSide||(modal?modalPanelSide():'')||elementPanelSide(document.activeElement)||'right';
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
    if(['Облачная синхронизация','Перенос данных','Расширения','О Glass'].includes(section))return renderExtras();
    if(section==='Главная'){
        $('sectionBody').innerHTML=widgetSettings()+'<h3>Ссылки</h3><div class="settings">'+row('quickList','layout-grid','Быстрый доступ')+row('groups','folder-open','Сохранённые группы')+'</div><h3>Окно</h3>'+screenOptions()+toolSettings();
        bindWidgetSettings();bindToolSettings();return;
    }
    if(section==='Внешний вид')return showThemes();
    const pages={
        'Вкладки':'<h3>Расположение и запуск</h3><div class="settings">'+row('orientation','panels-top-left',incognito?'Панель вкладок':'Стиль браузера','',incognito?(opt.vertical?'Слева':'Сверху'):glassArc.currentLabel())+densitySetting()+treeSettings()+
        (incognito||additional?'<p>Вкладки этого окна не сохраняются для восстановления.</p>':'<p>При обычном запуске восстанавливаются вкладки основного окна. После аварийного закрытия Glass предложит восстановить их или начать заново.</p>')+
        '</div><h3>Производительность</h3><div class="settings">'+ecoRow()+'<label class="setting">Приостанавливать фоновые вкладки<select id="rest" '+(opt.eco?'disabled':'')+'>'+[0,5,15,30,60].map(i=>`<option value="${i}" ${i===opt.rest?'selected':''}>${i?i+' мин':'Никогда'}</option>`).join('')+'</select></label>'+
        row('tasks','monitor','Диспетчер задач')+'</div><p>Ctrl + 1–8 переключают вкладки по порядку, Ctrl + 9 открывает последнюю.</p>'+traySettings(),
        'Поиск':'<h3>Поисковая система</h3><div class="settings">'+Object.keys(engines).map(v=>row('chooseEngine','globe',v,v,v===pref.engine?'Выбрано':'')).join('')+'</div>' +
            (!incognito?'<section class="networkHintsInfo" id="networkHintsInfo"><h3>Сетевые подсказки</h3><strong class="networkHintsStatus">'+h(networkHintsStatus())+'</strong><p>'+h(networkHintsDisclosure())+'</p>'+
                (pref.networkHints===true?'':row('allowNetworkHints','search','Разрешить сетевые подсказки'))+'</section>':'<p>В режиме инкогнито сетевые подсказки не отправляются.</p>')+
            '<p>Подсказки показаны одним списком: сетевые выше, посещённые страницы и недавний поиск ниже.</p>',
        'Приватность':exceptionRows()+row('filterMode','shield-check','Фильтр рекламы и трекеров','',opt.filter?'Вкл.':'Выкл.')+privacyProtectionDetails()+row('history','history','История')+row('incognito','hat-glasses',incognito?'Обычный режим':'Инкогнито')+(incognito?row('endPrivate','x','Завершить инкогнито'):'')+'<p>При переключении режимов приватные вкладки остаются открытыми. История инкогнито не записывается. Скачанные файлы остаются на компьютере.</p>'+(incognito?comfortSettings():row('section','lock-keyhole','Пароли и параметры сайтов','Сайты')+(pref.networkHints===true?row('revokeNetworkHints','shield-check','Отозвать согласие на сетевые подсказки') :'')),
        'ИИ':aiAccessSwitch()+'<p>До закрытия этого окна помощник сможет читать выбранные страницы, выделения и снимки только по вашей команде. Отправка в чат требует отдельного действия.</p>'+row('prompt','sparkles','Черновик','',aiName(provider()))+row('localOpen','monitor','Локальный чат Ollama')+'<p>Сайты ChatGPT и Gemini открываются по запросу. Для локального чата запустите Ollama с установленной моделью.</p>'
    };
    $('sectionBody').innerHTML=pages[section];bindDeny();bindTreeSettings();
    if(typeof renderGestureSettings==='function')renderGestureSettings();
    if(typeof renderDomainReputationSettings==='function')renderDomainReputationSettings();
    if($('tabDensity'))$('tabDensity').onchange=e=>{pref.pc.density=e.target.value;updateDensity();save()};
}
function askNetworkHintsConsent(){
    if(incognito||pref.networkHints===true)return;
    dialog('networkHintsConsent','Сетевые подсказки','search',
        '<p>'+h(networkHintsDisclosure())+'</p><p>После разрешения Glass автоматически показывает сетевые подсказки в обычном режиме.</p>'+
        '<div class="line"><button type="button" class="primary" id="allowNetworkHints">Разрешить</button><button type="button" class="secondary" data-act="dismiss">Не сейчас</button></div>');
    $('allowNetworkHints').onclick=()=>{
        if(setNetworkHintsConsent(true)){
            dismiss();if(active()?.config)renderConfig();
            toast('Сетевые подсказки разрешены');
        }
    };
}
function revokeNetworkHintsConsent(){
    if(incognito||pref.networkHints!==true)return;
    dialog('networkHintsRevoke','Отозвать согласие?','shield-check',
        '<p>Glass перестанет отправлять набираемые слова поисковой системе. Локальные подсказки останутся доступными.</p>'+
        '<div class="line"><button type="button" class="primary" id="revokeNetworkHints">Отозвать согласие</button><button type="button" class="secondary" data-act="dismiss">Отмена</button></div>');
    $('revokeNetworkHints').onclick=()=>{
        if(setNetworkHintsConsent(false)){dismiss();if(active()?.config)renderConfig();toast('Согласие отозвано')}
    };
}
function workspaceAction(action,arg){
    if(glassArc.action(action,arg))return true;
    if(action==='escape'&&(closeDownloadMenu(true)||closeEntryMenu(true)))return true;
    if(typeof glassCommand!=='undefined'&&glassCommand.action(action,arg))return true;
    if(dailyAction(action,arg)||toolbarAction(action,arg)||navigationAction(action,arg)||clusterAction(action,arg))return true;
    if(releaseAction(action,arg)||ideasAction(action,arg))return true;
    if(connectAction(action,arg))return true;
    if(trayAction(action))return true;
    if(comfortAction(action,arg))return true;
    if(extrasAction(action,arg))return true;
    if(perfAction(action,arg))return true;
    if(duoAction(action,arg))return true;
    const id=+arg,rec=records[id],t=active();
    switch(action){
    case 'escape':
        if(matchSource){clearMatches();break}
        if(isFlyout())closeFlyout();
        else if(modal)dismiss();
        else if(libraryType)closeLibrary();
        else if(document.activeElement===$('url'))$('url').blur();
        else if(!$('side').hidden)hideAssistant();
        else if(focusMode)setFocusMode(false);
        else if(t.config)act('back');
        else $('query').blur();
        break;
    case 'downloads':case 'history':case 'favorites':{
        const side=requestedLibrarySide();
        if(libraryType===action&&librarySide()===side)closeLibrary();else library(action,{side});break;
    }
    case 'closeLibrary':closeLibrary();break;
    case 'entryMenu':{
        const menu=$('actions'+id);if(!menu)break;
        const open=menu.hidden;closeEntryMenu();menu.hidden=!open;
        const trigger=$('entries')?.querySelector('[data-act=entryMenu][data-arg="'+id+'"]');
        trigger?.setAttribute('aria-expanded',String(open));
        if(open&&libraryType==='favorites'&&!menu.querySelector('[data-act=editBookmark]'))menu.insertAdjacentHTML('afterbegin',button('editBookmark','pencil','Изменить название',id));
        if(open)menu.querySelector('button').focus();else trigger?.focus({preventScroll:true});break;
    }
    case 'visit':case 'visitNew':case 'visitBackground':
        if(!rec||!web(rec.uri))break;
        if(action==='visitBackground'){closeEntryMenu(true);createNewTab(false,rec.uri);break}
        closeLibrary(false);if(action==='visitNew')createNewTab(true,rec.uri);else navigate(rec.uri);break;
    case 'copyEntry':
        if(rec&&web(rec.uri)){closeEntryMenu(true);navigator.clipboard.writeText(rec.uri).then(()=>toast('Адрес скопирован'),()=>toast('Не удалось скопировать адрес'))}break;
    case 'editBookmark':if(libraryType==='favorites'&&rec)editMark(rec);break;
    case 'erase':{
        const type=libraryType,searchOnly=!!$('historySearchOnly')?.checked,refresh=()=>{if(type===libraryType)library(type,{searchOnly})};
        if(type==='history')removeHistoryItem(rec.id,refresh);
        else removeFavorite(rec.uri,()=>{for(const tab of tabs.values())if(tab.uri===rec.uri)tab.isFavorite=false;updateStar();removeMarkPlacement(rec.uri);refreshBookmarks();refresh()});
        break;
    }
    case 'ai':
        if(!$('side').hidden)hideAssistant();
        else if(viewMode==='writer'&&(draft.trim()||sources.length))assistantView('writer');
        else glassBumper.open();
        break;
    case 'ask':toggleHomeQuestion();break;
    case 'undoDraft':{
        if(!priorDraft)break;
        const old=priorDraft;priorDraft={text:draft,items:sources.slice()};
        draft=old.text;sources=old.items;refreshDraft();$('question').focus();break;
    }
    case 'provider':assistantView(paired?'both':viewMode==='writer'?'writer':'chat',id);break;
    case 'chatMode':assistantView('chat');break;
    case 'clearDraft':rememberDraft();draft='';sources=[];refreshDraft();break;
    case 'new':case 'switch':case 'address':case 'next':case 'previous':if(libraryType!=='notes')closeLibrary(false);return false;
    case 'gMenu':case 'menu':commandMenu([...ideaMenu(),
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
        ['orientation','panels-top-left',incognito?'Вкладки '+(pref.pc.vertical?'сверху':'слева'):'Стиль браузера','','Ctrl+Shift+U'],
        ['favorites','bookmark','Закладки','','Ctrl+B'],['history','history','История','','Ctrl+H'],
        ['downloads','download','История загрузок','','Ctrl+J','скачанные файлы история загрузок'],['guard','shield-check','Фильтр рекламы'],
        ['quickList','layout-grid','Быстрый доступ'],['groups','folder-open','Группы вкладок'],
        ['pageFind','search','Найти на странице','','Ctrl+F'],['findWords','search','Поиск во вкладках','','Ctrl+Shift+K'],['voiceBox','mic','Команды'],['tasks','monitor','Диспетчер задач','','Ctrl+Shift+M'],['settings','settings','Настройки','','Ctrl+,'],...(incognito?[]:[['extras','file-up','Перенос данных']]),['about','info','О браузере','','1.0']
    ],action==='gMenu');break;
    case 'themeDrawer':closeLibrary(false);if(!$('side').hidden)hideAssistant();showThemes();$('dialog').querySelector('[data-act=dismiss]').focus();break;
    case 'themes':openConfig('Внешний вид');break;
    case 'engine':openConfig('Поиск');break;
    case 'section':section=arg;renderConfig();break;
    case 'chooseEngine':clearMatches();pref.engine=arg;save();renderConfig();break;
    case 'allowNetworkHints':askNetworkHintsConsent();break;
    case 'revokeNetworkHints':revokeNetworkHintsConsent();break;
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
        if(!transfers.some(f=>f.id===id&&f.complete&&!f.missing))break;
        return false;
    default:return false;
    }
    return true;
}

let homeQuestion='';
function toggleHomeQuestion(){
    if($('homeAsk'))return $('homeAsk').closeQuestion();
    if(!$('side').hidden)hideAssistant(false,true);
    clearMatches();
    const search=$('search'),query=$('query'),id=activeTabId;
    if(!search.getBoundingClientRect().width)return;
    const box=document.createElement('form');box.id='homeAsk';box.autocomplete='off';
    box.innerHTML='<header>'+ico('sparkles')+'<b>'+h(glassBumper.name())+'</b><button type="button" aria-label="Закрыть">'+ico('x')+'</button></header>'+
        '<div class="askLine"><textarea placeholder="Задайте вопрос…" maxlength="12000" aria-label="Вопрос ИИ"></textarea><button type="submit" aria-label="Отправить">'+ico('arrow-up')+'</button></div>';
    document.body.append(box);search.dataset.chatOpen='';
    const input=box.querySelector('textarea'),events=new AbortController(),signal=events.signal;
    input.value=query.value.trim()||homeQuestion;
    box.closeQuestion=()=>{
        homeQuestion=input.value;events.abort();box.remove();delete search.dataset.chatOpen;
    };
    function place(){
        const r=search.getBoundingClientRect();
        if(id!==activeTabId||!r.width)return box.closeQuestion();
        box.style.width=r.width+'px';box.style.left=r.left+'px';
        box.style.top=Math.max(8,Math.min(r.top,innerHeight-box.offsetHeight-8))+'px';
    }
    box.querySelector('header button').onclick=()=>{box.closeQuestion();query.focus()};
    box.onsubmit=e=>{
        e.preventDefault();const q=input.value.trim();if(!q)return;
        input.value='';query.value='';box.closeQuestion();glassBumper.open();
        if($('bumperInput')){glassBumper.prefill(q);$('bumperForm').requestSubmit()}
    };
    document.addEventListener('keydown',e=>{
        if(e.key==='Escape'){e.preventDefault();e.stopImmediatePropagation();box.closeQuestion();query.focus()}
        else if(e.target===input&&e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();box.requestSubmit()}
    },{signal,capture:true});
    document.addEventListener('pointerdown',e=>{if(!box.contains(e.target)&&!e.target.closest?.('[data-act=ask]'))box.closeQuestion()},{signal,capture:true});
    window.addEventListener('resize',place,{signal});
    $('home').addEventListener('scroll',place,{signal});
    place();input.focus();
}
