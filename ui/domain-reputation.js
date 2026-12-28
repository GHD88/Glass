'use strict';
// An incoming native warning is local-only, never sent to an AI/service.
// Address checks are performed in the native top-level navigation callback.
let glassDomainReputationState=null;
function startDomainProtection(){
    if(!isDesktop)return;
    host('domainReputationConfig',{enabled:pref.pc.domainReputation!==false});
}
function glassDomainStatusText(state){
    const screen=state?.smartScreenRequested===true?' Защита Microsoft SmartScreen запрошена; применяется согласно настройкам и политике Windows.':' Microsoft SmartScreen зависит от среды WebView2 и настроек Windows.';
    if(pref.pc.domainReputation===false)return 'Локальные списки отключены.'+screen;
    const now=Date.now(),feeds=Array.isArray(state?.feeds)?state.feeds:[];
    const active=feeds.filter(f=>{
        const date=new Date(f.published);
        return f.usable&&Number.isFinite(date.getTime())&&date.getTime()<=now+300000&&now-date.getTime()<=Number(f.maxAgeHours)*3600000;
    });
    if(!active.length)return 'Актуальные списки недоступны. Проверка по списку не выполняется.'+screen;
    return feeds.map(f=>{
        if(!active.includes(f))return f.name+': недоступен или просрочен';
        return f.name+': '+Number(f.count).toLocaleString('ru-RU')+' доменов · версия от '+new Date(f.published).toLocaleString('ru-RU')+
            (f.failed?' · обновление не удалось; используется ещё актуальная версия':'');
    }).join(' | ')+'.'+screen;
}
function renderDomainReputationSettings(){
    const body=$('sectionBody');
    if(!isDesktop||section!=='Приватность'||!body)return;
    $('glassDomainReputationSettings')?.remove();
    const card=document.createElement('section');
    card.id='glassDomainReputationSettings';
    card.innerHTML='<h3>Опасные и поддельные сайты</h3><div class="settings"><label class="setting">'+ico('shield-check')+
        '<span>Предупреждать о доменах из списка опасных сайтов</span><input type="checkbox" id="glassDomainReputationToggle" '+
        (pref.pc.domainReputation!==false?'checked':'')+'></label><p id="glassDomainReputationStatus" role="status"></p>'+
        '<p>Glass предупреждает о записях CERT Polska (перечисленный домен и его поддомены) и PhishDestroy · Primary Live (точный домен, активный по DNS). Обновление в обычном режиме независимо: CERT каждые 5 минут, PhishDestroy не чаще раза в 6 часов при успехе. '+
        'Ни один адрес посещённой страницы не отправляется поставщикам списков. В инкогнито используются только ранее доступные локальные данные. '+
        'Списки не охватывают все мошеннические сайты, отсутствие предупреждения не является гарантией безопасности. Просроченные списки отключаются: CERT через 24 часа, PhishDestroy через 36 часов. Эвристические подсказки не блокируют обычные сайты.</p>'+
        '<button type="button" class="secondary" id="glassDomainReputationRefresh">Обновить статус</button></div>';
    body.append(card);
    $('glassDomainReputationStatus').textContent=glassDomainStatusText(glassDomainReputationState);
    $('glassDomainReputationToggle').onchange=e=>{
        pref.pc.domainReputation=e.target.checked;save(false);startDomainProtection();
        $('glassDomainReputationStatus').textContent=glassDomainStatusText(null);
    };
    $('glassDomainReputationRefresh').onclick=()=>host('domainReputationStatus');
    host('domainReputationStatus');
}
function glassDomainEvent(message,a){
    if(message==='domainReputationStatus'){
        glassDomainReputationState=a;
        if($('glassDomainReputationStatus'))$('glassDomainReputationStatus').textContent=glassDomainStatusText(a);
        return true;
    }
    if(message!=='domainReputationWarning')return false;
    const t=tabs.get(a.tabId);
    if(!t||a.tabId<=0||typeof a.request!=='string'||!/^[a-f0-9]{32}$/.test(a.request)||
        typeof a.uri!=='string'||!web(a.uri)||typeof a.host!=='string'||a.host.length>253)return true;
    // Do not store an unvisited risky destination among restored tabs/history
    // or sync it to devices. The exact URI remains in this short-lived UI ticket.
    Object.assign(t,{uri:'',title:'Переход остановлен',failure:'reputation',reputation:{request:a.request,uri:a.uri,host:a.host,source:a.source==='PhishDestroy · Primary Live'?a.source:'CERT Polska'},
        isLoading:false,lazy:false,sleeping:false,home:false,pending:'',canGoBack:false,canGoForward:false,favicon:'',isFavorite:false});
    thumbnails.delete(a.tabId);
    if(pair.includes(a.tabId))pair=[];
    drawTabs();if(a.tabId===activeTabId)updateNavigationUI();position();
    return true;
}
function renderDomainWarning(t,el){
    const warning=t.reputation;
    if(!warning){el.innerHTML='<div><h2>Переход остановлен</h2><p>Проверьте адрес и откройте новую вкладку.</p><button class="primary" data-act="home">На главную</button></div>';return}
    const id=activeTabId;
    el.innerHTML='<div class="glassDomainWarning">'+ico('shield-off')+
        '<h2>Этот сайт может быть опасным</h2><p class="glassRiskHost">'+h(warning.host)+'</p>'+
        '<p>Источник: '+h(warning.source||'CERT Polska')+'. '+(warning.source==='PhishDestroy · Primary Live'?'Точный домен есть в списке сообщённых активных угроз.':'Домен или его родительский домен находится в списке предупреждений.')+' Переход остановлен до загрузки страницы.</p>'+
        '<p>Не вводите пароли, данные карты или коды подтверждения. Список может содержать ошибочные записи; проверяйте адрес по известному источнику.</p>'+
        '<div class="glassRiskActions"><button type="button" class="primary" id="glassRiskBack">На главную</button>'+
        '<button type="button" class="secondary" id="glassRiskRetry">Проверить заново</button></div>'+
        '<button type="button" class="secondary glassRiskAllow" id="glassRiskAllow">Всё равно открыть этот адрес один раз</button>'+
        '<p role="status" id="glassRiskState"></p></div>';
    const still=()=>activeTabId===id&&tabs.get(id)===t&&t.failure==='reputation'&&t.reputation===warning;
    $('glassRiskBack').onclick=()=>{
        if(!still())return;
        host('domainReputationDecision',{tabId:id,request:warning.request,allow:false});delete t.reputation;
        act('home');
    };
    $('glassRiskRetry').onclick=()=>{if(still())navigate(warning.uri,id)};
    $('glassRiskAllow').onclick=()=>{
        if(!still())return;
        $('glassRiskAllow').disabled=true;
        $('glassRiskState').textContent='Запрошен разовый переход. Другие адреса проверяются отдельно.';
        host('domainReputationDecision',{tabId:id,request:warning.request,allow:true});
    };
}
