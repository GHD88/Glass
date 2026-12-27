'use strict';
let storeWorking=false,storeStage='';
const surfaceEase='cubic-bezier(.18,.83,.21,1)';
const motionAllowed=()=>tabMotion()&&!document.body.classList.contains('eco');
function initSurface(){
    const measure=()=>{
        const barEnd=Math.max($('bar').getBoundingClientRect().bottom,$('bookShelf').getBoundingClientRect().bottom);
        document.body.style.setProperty('--paneTop',(barEnd+6)+'px');
        document.body.style.setProperty('--libraryRailInset',(($('rail')?.offsetWidth||0)+($('arcRail')?.offsetWidth||0))+'px');
        position();
    };
    const observer=new ResizeObserver(measure);
    for(const id of ['strip','bar','bookShelf','rail'])observer.observe($(id));
    measure();
}
function updateStoreButton(t){
    if(t.translation?.phase!=='verify'||$('googleVerify')?.dataset.tab!==String(activeTabId))$('googleVerify')?.remove();
    const translate=$('translateButton');
    translate.dataset.phase=t.translation?.phase||'';
    translate.title=t.translation?.phase==='error'?'Повторить перевод':t.translation?'Google Переводчик · Показать оригинал':'Перевести страницу · Google';
    const button=$('installFromStore');
    if(!button)return;
    button.hidden=incognito||t.home||t.config||t.storeDirectReady!==false||!/^https:\/\/chromewebstore\.google\.com\/detail\/(?:[^/?#]+\/)?[a-p]{32}\/?(?:[?#]|$)/.test(t.uri);
    const id=t.uri?.match(/^https:\/\/chromewebstore\.google\.com\/detail\/(?:[^/?#]+\/)?([a-p]{32})\/?(?:[?#]|$)/)?.[1];
    button.disabled=storeWorking||!!t.isLoading||!!(id&&Array.isArray(extensions)&&extensions.some(x=>x.store===id));
    button.lastElementChild.textContent=storeWorking?storeStage:(id&&Array.isArray(extensions)&&extensions.some(x=>x.store===id))?'Установлено':'Установить в Glass';
}
function surfaceEvent(message,a){
    if(message==='storeDirect'){const t=tabs.get(a.tabId);if(t){t.storeDirectReady=!!a.ready;if(t===active())updateStoreButton(t)}return true}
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
function panelOutside(node){
    if(node.id==='library'&&node.dataset.panelSide==='left')
        return document.body.classList.contains('vertical')?'translateX(-20px)':'translateX(calc(-100% - 12px))';
    return 'translateX(calc(100% + 12px))';
}
function revealPanel(node){
    if(!node.hidden)return;
    const start=node.classList.contains('leaving')?getComputedStyle(node).transform:panelOutside(node);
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
    node.panelMotion=node.animate([{transform:start},{transform:panelOutside(node)}],{duration:185,easing:'cubic-bezier(.45,0,.85,.4)'});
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
let pendingLayout=0;
const closingTabEffects=[];
function tabVisualBox(node,strip){
    if(node.hidden||!node.offsetWidth||!node.offsetHeight)return null;
    const rect=node.getBoundingClientRect();
    if(rect.right<=strip.left||rect.left>=strip.right||rect.bottom<=strip.top||rect.top>=strip.bottom)return null;
    return rect;
}
function ghostClosingTab(source,strip,rect,vertical){
    while(closingTabEffects.length>=4)closingTabEffects[0].finish();
    const ghost=source.cloneNode(true), look=getComputedStyle(source);
    // Keep an inert visual only: the real tab and its hit targets are already removed.
    ghost.classList.remove('tabArrive','carried','drop');
    ghost.inert=true;ghost.setAttribute('aria-hidden','true');
    ghost.setAttribute('data-tab-exit',vertical?'rail':'strip');
    for(const n of [ghost,...ghost.querySelectorAll('[id],[data-act],[aria-current]')]){
        n.removeAttribute('id');n.removeAttribute('data-act');n.removeAttribute('aria-current');
    }
    const l=Math.max(strip.left,rect.left),r=Math.min(strip.right,rect.right);
    const t=Math.max(strip.top,rect.top),b=Math.min(strip.bottom,rect.bottom);
    if(r-l<2||b-t<2)return;
    const clip=document.createElement('div');
    clip.inert=true;clip.setAttribute('aria-hidden','true');clip.setAttribute('data-tab-exit-frame','');
    Object.assign(clip.style,{position:'fixed',pointerEvents:'none',overflow:'hidden',zIndex:'55',
        left:l+'px',top:t+'px',width:(r-l)+'px',height:(b-t)+'px'});
    Object.assign(ghost.style,{position:'absolute',boxSizing:'border-box',pointerEvents:'none',overflow:'hidden',
        left:(rect.left-l)+'px',top:(rect.top-t)+'px',minWidth:'0',minHeight:'0',maxWidth:'none',
        width:rect.width+'px',height:rect.height+'px',margin:'0',opacity:'1',animation:'none',transform:'none',
        background:look.background,borderColor:look.borderColor,borderRadius:look.borderRadius,
        transformOrigin:vertical?'center top':'left center',containerType:'inline-size'});
    const originalButtons=source.querySelectorAll('button'),ghostButtons=ghost.querySelectorAll('button');
    originalButtons.forEach((button,i)=>{
        const style=getComputedStyle(button);
        if(ghostButtons[i])Object.assign(ghostButtons[i].style,{display:style.display,padding:style.padding,gap:style.gap,
            minWidth:style.minWidth,maxWidth:style.maxWidth,height:style.height,margin:style.margin,flex:style.flex,justifyContent:style.justifyContent});
    });
    clip.append(ghost);document.body.append(clip);
    // Let the departing label fade before the neighboring label can overlap it.
    ghostButtons.forEach(button=>button.animate([{opacity:1},{opacity:0}],{duration:78,easing:'ease-out',fill:'forwards'}));
    const direction=vertical?'translate3d(-4px,0,0) scaleY(.81)':'translate3d(0,-3px,0) scaleX(.78)';
    const effect=ghost.animate([{opacity:.84,transform:'none'},{opacity:.44,offset:.46},{opacity:0,transform:direction}],
        {duration:185,easing:'cubic-bezier(.36,.03,.43,1)'});
    const record={finish:()=>{
        const i=closingTabEffects.indexOf(record);
        if(i>=0)closingTabEffects.splice(i,1);
        clip.remove();effect.onfinish=effect.oncancel=null;effect.cancel();
    }};
    closingTabEffects.push(record);
    effect.onfinish=effect.oncancel=record.finish;
}
function animateTabLayout(closing){
    if(!motionAllowed()||dragTab)return;
    const vertical=document.body.classList.contains('vertical'),strip=$(vertical?'railTabs':'tabs');
    const stripBox=strip?.getBoundingClientRect();
    if(!stripBox?.width||!stripBox.height)return;
    // A rapid second close may occur before the paint. Its exit is separate, but the
    // pending layout already remembers the earliest visible positions of the survivors.
    const removed=closing&&$('tab-'+closing);
    const removedBox=removed?.parentElement===strip?tabVisualBox(removed,stripBox):null;
    if(removedBox)ghostClosingTab(removed,stripBox,removedBox,vertical);
    if(pendingLayout)return;
    const old=[];
    for(const node of strip.children){
        if(!node.matches('.tab,.groupChip'))continue;
        if(node.tabSlide&&node.tabSlide!==node.tabLayoutSlide)continue;
        const rect=tabVisualBox(node,stripBox);
        if(rect)old.push([node,rect]);
    }
    pendingLayout=requestAnimationFrame(()=>{
        pendingLayout=0;
        if(!motionAllowed()||dragTab||!strip.isConnected||vertical!==document.body.classList.contains('vertical'))return;
        // Batch style reads and writes to avoid forced layout for each tab.
        for(const [node] of old)node.tabLayoutSlide?.cancel();
        const currentStripBox=strip.getBoundingClientRect();
        const changes=[];
        for(const [node,rect] of old){
            if(node.parentElement!==strip||node.tabSlide&&node.tabSlide!==node.tabLayoutSlide)continue;
            const now=tabVisualBox(node,currentStripBox);
            if(!now)continue;
            const x=rect.x-now.x,y=rect.y-now.y,dx=Math.abs(now.width-rect.width);
            if(Math.abs(x)+Math.abs(y)+dx<.6)continue;
            const scale=Math.max(.65,Math.min(1.42,rect.width/now.width));
            const anchor=dx>1?(scale-1)*now.width/2:0;
            changes.push([node,'translate3d('+(x+anchor)+'px,'+y+'px,0)'+(dx>1?' scaleX('+scale+')':'')]);
        }
        for(const [node,start] of changes){
            slideTab(node,start,'none');
            const anim=node.tabLayoutSlide=node.tabSlide;
            const clean=()=>{if(node.tabLayoutSlide===anim)node.tabLayoutSlide=null;};
            anim.addEventListener('finish',clean,{once:true});anim.addEventListener('cancel',clean,{once:true});
        }
    });
}
matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change',e=>{
    if(!e.matches)return;
    if(pendingLayout){cancelAnimationFrame(pendingLayout);pendingLayout=0;}
    while(closingTabEffects.length)closingTabEffects[0].finish();
    for(const node of document.querySelectorAll('#tabs > *,#railTabs > *')){node.tabLayoutSlide?.cancel();node.groupReveal?.cancel();node.glassGroupWave?.cancel()}
});
