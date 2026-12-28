'use strict';
let meterTimer,latestUsage;
function syncOptions(){
    if(typeof glassArcAI!=='undefined')glassArcAI.sync();
    const {rest,filter,eco,allowed}=pref.pc;
    const cookieOptions=typeof cookiePrivacyPrefs!=='undefined'?{cookieRestriction:cookiePrivacyPrefs.enabled,cookieCompatibility:cookiePrivacyPrefs.compat}:{};
    host('preferences',{rest,filter,eco,allowed,logins:!!pref.pc.logins,forms:!!pref.pc.forms,noPasswords:pref.pc.noPasswords||[],denied:pref.pc.denied||[],...cookieOptions});
    trayPreferences();
    document.body.classList.toggle('eco',eco);
    if(eco){hidePeek();thumbnails.clear()}
}
function currentHost(){
    const t=active();
    return t&&!t.home&&!t.config&&web(t.uri)?new URL(t.uri).hostname.replace(/\.$/,''):'';
}
function siteRule(){
    const name=currentHost();
    if(!name||!pref.pc.filter)return '';
    const off=pref.pc.allowed.includes(name);
    return row('toggleSite',off?'shield-off':'shield-check',name,'',off?'Без фильтра':'Защищён');
}
function exceptionRows(){
    const list=pref.pc.allowed;
    return list.length?'<h3>Сайты без фильтра</h3>'+list.map((name,i)=>row('removeSite','shield-check',name,i,'Защитить')).join(''):'';
}
function ecoRow(){
    return row('eco','zap','Энергосбережение','',pref.pc.eco?'Вкл. · 2 мин':'Выкл.');
}
function stopTasks(){
    clearInterval(meterTimer);meterTimer=null;latestUsage=null;
}
function openTasks(){
    const side=requestedLibrarySide();
    if(libraryType==='tasks'&&librarySide()===side){closeLibrary();return}
    const {panel}=beginLibraryPanel('tasks',{side});
    panel.innerHTML=`<div id="taskHead">${ico('monitor')}<strong>Диспетчер задач</strong>${button('closeLibrary','x','Закрыть')}</div>
    <div id="meter"><div><small>Память</small><b id="ram">…</b></div><div><small>Процессор</small><b id="usageCpu">…</b></div><div><small>Во сне</small><b id="nap">…</b></div></div>
    <div id="energy">${ecoRow()}</div>
    <small id="policy"></small>
    <div class="line"><b>Вкладки окна</b><span class="grow"></span><button id="restAll" data-act="sleepAll">${ico('moon')}Усыпить фоновые</button></div>
    <div id="activities"><div id="jobs"></div>
    <details><summary>Процессы WebView2 и GLASS</summary><div id="processes"></div></details>
    <p id="measureNote"></p></div>`;
    fitWorkspace();host('focus');panel.querySelector('button').focus();
    host('measure');
    meterTimer=setInterval(()=>{if(!document.hidden)host('measure')},2000);
}
function renderTasks(data){
    if(libraryType!=='tasks')return;
    if(data.error){$('measureNote').textContent='Не удалось обновить показатели. Повторяем замер…';return}
    latestUsage=data;
    const ps=data.processes,states=new Map(data.states.map(t=>[t.id,t]));
    const proc=new Map(ps.map(p=>[p.pid,p])),mb=n=>Math.round(n/1048576).toLocaleString('ru-RU')+' МБ';
    const pct=n=>n.toLocaleString('ru-RU',{maximumFractionDigits:1})+' %';
    $('ram').textContent=mb(ps.reduce((n,p)=>n+p.bytes,0));
    $('usageCpu').textContent=ps.some(p=>p.cpu>=0)?pct(ps.reduce((n,p)=>n+Math.max(0,p.cpu),0)):'…';
    $('nap').textContent=data.states.filter(t=>t.asleep&&t.id>0&&!tabs.get(t.id)?.popupIntent).length+' / '+userTabEntries().length;
    $('policy').textContent=pref.pc.eco?'Фоновые вкладки засыпают через 2 минуты. Анимации и новые превью отключены.':'Автосон'+(pref.pc.rest?' через '+pref.pc.rest+' мин':' выключен')+'. Звук и загрузки не прерываются.';
    let count=0;
    const html=userTabEntries().map(([id,t])=>{
        const state=states.get(id),p=proc.get(state?.pid);
        const status=state?.asleep?'Во сне':state?.visible||id===activeTabId?'На экране':state?.busy?(state.reason||'Занята'):t.lazy?'Отложена':!state?'Внутренняя':'В фоне';
        const shared=p&&data.states.some(s=>s.id!==id&&s.pid===p.pid);
        const can=state&&!state.asleep&&!state.visible&&!state.busy&&id!==activeTabId;
        if(can)count++;
        return `<div class="taskItem"><button data-act="switch" data-arg="${id}" title="${h(t.title)}">${tabIcon(t)}<span>${h(t.home?'Новая вкладка':t.title)}<small>${status} · ${h(pref.spaces[t.room]?.title||'GLASS')}${state?.hits?' · Блокировок: '+state.hits:''}</small></span></button>
        <div class="taskRam" title="Рабочий набор основного процесса страницы">${p?mb(p.bytes):'—'}<small>${p?(shared?'Общий · ':'')+'PID '+p.pid:''}</small></div>
        ${can?button('napTab','moon','Приостановить',id):state?.asleep?button('switch','circle-play','Вернуть на экран',id):'<span class="spacer"></span>'}</div>`;
    }).join('');
    const focused=document.activeElement;
    if($('jobs').innerHTML!==html){
        const restore=$('jobs').contains(focused)?[focused.dataset.act,focused.dataset.arg]:null;
        $('jobs').innerHTML=html;
        if(restore)$('jobs').querySelector('[data-act="'+restore[0]+'"][data-arg="'+restore[1]+'"]')?.focus({preventScroll:true});
    }
    $('restAll').disabled=!count;
    const kinds={Browser:'Браузер',Renderer:'Страница',Gpu:'Графика',Utility:'Служба'};
    $('processes').innerHTML=ps.slice().sort((a,b)=>b.bytes-a.bytes).map(p=>`<div class="line"><span>${h(kinds[p.kind]||p.kind)} · ${p.pid}</span><span class="grow"></span>${p.cpu>=0?pct(p.cpu):'—'}<b>${mb(p.bytes)}</b></div>`).join('');
    $('measureNote').textContent=(data.partialData?'Часть данных недоступна. ':'')+'Сумма рабочих наборов GLASS и WebView2. Общая память может учитываться несколько раз. У вкладки указан процесс основной страницы. Обновление каждые 2 секунды.';
}
function perfAction(action,arg){
    if(typeof cookiePrivacyAction==='function'&&cookiePrivacyAction(action,arg))return true;
    const opt=pref.pc;
    switch(action){
    case 'tasks':openTasks();break;
    case 'eco':
        opt.eco=!opt.eco;save();syncOptions();
        if(libraryType==='tasks'){$('energy').innerHTML=ecoRow();host('measure')}
        if(active().config)renderConfig();
        break;
    case 'napTab':case 'sleepAll':
        host(action==='sleepAll'?'sleepAll':'sleep',{tabId:+arg});setTimeout(()=>{if(libraryType==='tasks')host('measure')},450);break;
    case 'toggleSite':{
        const site=currentHost();if(!site)break;
        opt.allowed=opt.allowed.includes(site)?opt.allowed.filter(x=>x!==site):[...opt.allowed,site];
        save();syncOptions();guard();toast('Обновите страницу для применения фильтра');break;
    }
    case 'removeSite':opt.allowed.splice(+arg,1);save();syncOptions();renderConfig();break;
    default:return false;
    }
    return true;
}
