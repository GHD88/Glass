'use strict';
let storeWorking=false,storeStage='';
const surfaceEase='cubic-bezier(.18,.83,.21,1)';
const motionAllowed=()=>tabMotion()&&!document.body.classList.contains('eco');
function initSurface(){
    const measure=()=>{
        const barEnd=Math.max($('bar').getBoundingClientRect().bottom,$('bookShelf').getBoundingClientRect().bottom);
        document.body.style.setProperty('--paneTop',(barEnd+6)+'px');
        position();
    };
    const observer=new ResizeObserver(measure);
    for(const id of ['strip','bar','bookShelf'])observer.observe($(id));
    measure();
}
function updateStoreButton(t){
    if(t.translation?.phase!=='verify'||$('googleVerify')?.dataset.tab!==String(activeTabId))$('googleVerify')?.remove();
    const translate=$('translateButton');
    translate.dataset.phase=t.translation?.phase||'';
    translate.title=t.translation?.phase==='error'?'Повторить перевод':t.translation?'Google Переводчик · Показать оригинал':'Перевести страницу · Google';
    const button=$('installFromStore');
    if(!button)return;
    button.hidden=incognito||t.home||t.config||!/^https:\/\/chromewebstore\.google\.com\/detail\/(?:[^/?#]+\/)?[a-p]{32}(?:[/?#]|$)/.test(t.uri);
    button.disabled=storeWorking;
    button.lastElementChild.textContent=storeWorking?storeStage:'Установить в Glass';
}
function surfaceEvent(message,a){
    if(message==='storeBusy'){storeWorking=a.busy;storeStage=a.stage||'Проверка…';updateStoreButton(active());return true}
    if(message!=='pageTranslation')return false;
    const t=tabs.get(a.tabId);
    if(t){
        t.translation=a.language?a:null;
        if(t===active()){updateStoreButton(t);displaySite(t);position()}
    }
    return true;
}
function openTranslate(){
    const t=active();
    if(!eligible(activeTabId))return toast('Откройте страницу для перевода');
    if(t.translation?.phase==='verify'){
        if($('googleVerify')){$('googleVerify').remove();position();return}
        dismiss();hideAssistant();closeLibrary(false);
        $('left').insertAdjacentHTML('beforeend','<section id="googleVerify" data-tab="'+activeTabId+'"><div class="line"><strong>Проверка Google</strong><span>'+h(t.translation.domain)+'</span><button id="endCheck">Отменить перевод</button></div><div id="googleCheckBody"></div></section>');
        $('endCheck').onclick=()=>host('translatePage',{tabId:activeTabId,language:'original'});
        position();return;
    }
    const languages={ru:'Русский',en:'Английский',de:'Немецкий',fr:'Французский',es:'Испанский',it:'Итальянский',tr:'Турецкий',uk:'Украинский',ja:'Японский',ko:'Корейский','zh-CN':'Китайский'};
    dialog('translateNow','Google Переводчик','languages',
        (t.translation?'<small role="status">'+({loading:'Переводим страницу…',active:'Перевод включён',error:'Перевод прерван. Можно повторить запрос.'}[t.translation.phase]||'')+'</small>':'')+
        '<div class="languageLine"><span>Автоопределение</span>'+ico('arrow-right')+'<select id="targetLang" aria-label="Язык перевода">'+Object.entries(languages).map(([k,v])=>'<option value="'+k+'">'+v+'</option>').join('')+'</select></div>'+
        '<div class="line"><button class="secondary" id="originalPage">Оригинал</button><button class="primary" id="googlePage">'+(t.translation?.phase==='error'?'Повторить':'Перевести')+'</button></div>'+
        '<label class="setting"><input type="checkbox" id="offerHere">Предлагать перевод на этом сайте</label><small>Google получит текст страницы по мере прокрутки. Поля ввода пропускаются.</small>');
    const lang=$('targetLang');
    const rule=sitePrefs(t);$('offerHere').checked=rule.offer!==false;
    $('offerHere').onchange=e=>{updateSite(t,{offer:e.target.checked});displaySite(t)};
    lang.value=t.translation?.language||rule.language||(languages[pref.pc.translateTo]?pref.pc.translateTo:'ru');
    $('originalPage').disabled=!t.translation;
    if(t.translation?.phase==='loading'){
        $('googlePage').disabled=true;$('originalPage').textContent='Отменить';
    }
    const start=language=>{
        if(t===active())host('translatePage',{tabId:activeTabId,language});
        dismiss();
    };
    $('googlePage').onclick=()=>{updateSite(t,{language:lang.value});start(lang.value)};
    $('originalPage').onclick=()=>start('original');
}
let surfaceFrame;
function trackMotion(){
    if(surfaceFrame)return;
    const tick=()=>{
        surfaceFrame=0;
        position();
        if(['library','side','dialog','sideMenu','outgoingPopup'].some(id=>$(id)?.getAnimations().some(a=>a.playState==='running')))
            surfaceFrame=requestAnimationFrame(tick);
    };
    surfaceFrame=requestAnimationFrame(tick);
}
function revealPanel(node){
    if(!node.hidden)return;
    const start=node.classList.contains('leaving')?getComputedStyle(node).transform:'translateX(calc(100% + 12px))';
    node.panelMotion?.cancel();
    node.classList.remove('leaving');node.inert=false;node.hidden=false;
    if(!motionAllowed())return;
    node.panelMotion=node.animate([{transform:start},{transform:'translateX(0)'}],{duration:285,easing:surfaceEase});
    trackMotion();
}
function concealPanel(node,clear=false){
    if(node.hidden)return;
    const start=getComputedStyle(node).transform;
    node.panelMotion?.cancel();
    node.hidden=true;node.inert=true;
    const end=()=>{
        node.classList.remove('leaving');
        if(clear)node.replaceChildren();
        position();
    };
    if(!motionAllowed()){end();return}
    node.classList.add('leaving');
    node.panelMotion=node.animate([{transform:start},{transform:'translateX(calc(100% + 12px))'}],{duration:185,easing:'cubic-bezier(.45,0,.85,.4)'});
    node.panelMotion.onfinish=end;trackMotion();
}
function enterPopup(){
    const node=$('dialog');
    $('outgoingPopup')?.remove();
    if(!motionAllowed()||!isFlyout())return;
    node.popupMotion?.cancel();
    node.style.transformOrigin=modal==='tabOptions'?'top left':'top right';
    node.popupMotion=node.animate([{opacity:.3,transform:'translateY(-5px) scale(.965)'},{opacity:1,transform:'none'}],{duration:185,easing:surfaceEase});
    trackMotion();
}
function exitPopup(){
    const dialog=$('dialog');
    if(!motionAllowed()||!isFlyout()||!dialog.offsetWidth||modal==='translateNow')return;
    $('outgoingPopup')?.remove();
    const clone=dialog.cloneNode(true),box=dialog.getBoundingClientRect();
    clone.id='outgoingPopup';clone.inert=true;
    for(const el of clone.querySelectorAll('[id]'))el.removeAttribute('id');
    clone.style.cssText='position:fixed;pointer-events:none;overflow:hidden;z-index:89;background:var(--surface);border-radius:18px;left:'+box.left+'px;top:'+box.top+'px;width:'+box.width+'px;height:'+box.height+'px';
    document.body.append(clone);
    const anim=clone.animate([{opacity:.78},{opacity:0,transform:'translateY(-4px) scale(.975)'}],{duration:110,easing:'ease-in'});
    anim.onfinish=()=>{clone.remove();position()};trackMotion();
}
let pendingLayout;
function animateTabLayout(closing){
    if(!motionAllowed()||dragTab||pendingLayout)return;
    const old=[...document.querySelectorAll('#tabs .tab,#railTabs .tab')].filter(n=>n.offsetWidth).map(n=>[n,n.getBoundingClientRect()]);
    pendingLayout=requestAnimationFrame(()=>{
        pendingLayout=0;
        if(dragTab)return;
        for(const [node,rect] of old){
            if(!node.isConnected||!node.offsetWidth||node.tabSlide)continue;
            const now=node.getBoundingClientRect(),x=rect.x-now.x,y=rect.y-now.y;
            if(Math.abs(now.width-rect.width)>1&&now.width>0){
                const scale=Math.max(.65,Math.min(1.45,rect.width/now.width));
                slideTab(node,'translate3d('+(x+(scale-1)*now.width/2)+'px,'+y+'px,0) scaleX('+scale+')','none');
                continue;
            }
            if(Math.abs(x)+Math.abs(y)<.5)continue;
            slideTab(node,'translate3d('+x+'px,'+y+'px,0)','none');
        }
    });
    const removed=closing&&$('tab-'+closing);
    if(!removed?.offsetWidth)return;
    const rect=removed.getBoundingClientRect(),ghost=removed.cloneNode(true);
    ghost.removeAttribute('id');ghost.inert=true;ghost.classList.remove('tabArrive');
    ghost.style.cssText='position:fixed;pointer-events:none;z-index:55;overflow:hidden;min-width:0;left:'+rect.left+'px;top:'+rect.top+'px;width:'+rect.width+'px;height:'+rect.height+'px';
    document.body.append(ghost);
    const effect=ghost.animate([{opacity:.85},{opacity:0,transform:'translateY(4px) scale(.88)'}],{duration:135,easing:'ease-out'});
    effect.onfinish=()=>ghost.remove();
}
