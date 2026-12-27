'use strict';
// Native gestures require a deliberate modifier + physical right-button drag.
// A website cannot post this message: its WebView bridge stays disabled.
const gestureDirections=Object.freeze({left:'← Влево',right:'→ Вправо',up:'↑ Вверх',down:'↓ Вниз'});
const gestureCommands=Object.freeze({none:'Нет действия',back:'Назад',forward:'Вперёд',new:'Новая вкладка',reload:'Перезагрузить',next:'Следующая вкладка',previous:'Предыдущая вкладка',close:'Закрыть вкладку',restore:'Вернуть закрытую вкладку',home:'Главная'});
const gestureDefaults=Object.freeze({left:'back',right:'forward',up:'new',down:'reload'});
function gestureOptions(value=pref.pc.gestureInput){
    const src=value&&typeof value==='object'?value:{},out={enabled:src.enabled===true,trained:src.trained===true};
    for(const direction of Object.keys(gestureDirections))out[direction]=typeof src[direction]==='string'&&Object.hasOwn(gestureCommands,src[direction])?src[direction]:gestureDefaults[direction];
    return out;
}
function syncGestures(){
    const {trained,...config}=gestureOptions();
    host('gesturePreferences',config);
}
function startGestures(){if(isDesktop)syncGestures()}
function updateGestures(value){
    pref.pc.gestureInput=gestureOptions(value);save(false);syncGestures();
}
function renderGestureSettings(){
    const settings=$('sectionBody');
    if(!isDesktop||section!=='Вкладки'||!settings)return;
    $('gesturePreferences')?.remove();
    const card=document.createElement('section');card.id='gesturePreferences';
    const options=gestureOptions();
    card.innerHTML='<h3>Жесты мышью</h3><div class="settings"><label class="setting"><span>Включить жесты</span><input id="gestureEnabled" type="checkbox" '+(options.enabled?'checked':'')+'></label>'+
        '<p>Зажмите Alt и правую кнопку мыши на странице. Проведите по прямой в нужном направлении, отпустите кнопку, удерживая Alt. Обычный правый клик остаётся без изменений.</p>'+
        Object.entries(gestureDirections).map(([key,title])=>'<label class="setting gestureSetting"><span>'+title+'</span><select data-gesture-direction="'+key+'" aria-label="'+title+'">'+Object.entries(gestureCommands).map(([command,name])=>'<option value="'+command+'" '+(options[key]===command?'selected':'')+'>'+name+'</option>').join('')+'</select></label>').join('')+
        '<div class="line"><button type="button" class="secondary" id="gestureLearn">Обучение</button><button type="button" class="secondary" id="gestureReset">Сбросить команды</button></div></div>';
    settings.append(card);
    $('gestureEnabled').onchange=e=>{
        const current=gestureOptions();
        updateGestures({...current,enabled:e.target.checked});
        if(e.target.checked&&!current.trained)learnGestures();
    };
    for(const select of card.querySelectorAll('[data-gesture-direction]'))select.onchange=()=>{
        updateGestures({...gestureOptions(),[select.dataset.gestureDirection]:select.value});
    };
    $('gestureLearn').onclick=learnGestures;
    $('gestureReset').onclick=()=>{updateGestures({...gestureOptions(),...gestureDefaults});renderGestureSettings();toast('Команды жестов восстановлены')};
}
function classifyGesture(dx,dy,threshold=56){
    const x=Math.abs(dx),y=Math.abs(dy);
    if(Math.max(x,y)<threshold)return '';
    if(x>=y*1.6)return dx<0?'left':'right';
    if(y>=x*1.6)return dy<0?'up':'down';
    return '';
}
function learnGestures(){
    const cfg=gestureOptions();
    updateGestures({...cfg,trained:true});
    dialog('gestureTraining','Жесты мышью','sparkles',
        '<p>Зажмите <b>Alt + правую кнопку мыши</b> и проведите по прямой. Отпустите правую кнопку, пока держите Alt. Esc отменяет жест.</p>'+
        '<div class="gestureTrainingGrid">'+Object.entries(gestureDirections).map(([direction,title])=>'<div><b>'+title+'</b><small>'+gestureCommands[cfg[direction]]+'</small></div>').join('')+'</div>'+
        '<div id="gesturePractice" tabindex="0" role="group" aria-label="Область тренировки жестов"><span id="gesturePracticeDot"></span><strong>Попробуйте здесь</strong><small>Alt + ПКМ · 56 px</small></div>'+
        '<p role="status" id="gesturePracticeResult">Тренировка не изменяет вкладки или страницы.</p><button class="primary" data-act="dismiss">Готово</button>');
    const pad=$('gesturePractice'),dot=$('gesturePracticeDot'),result=$('gesturePracticeResult');
    if(!pad)return;
    let start=null,last=null;
    const finish=(e,cancel=false)=>{
        if(!start)return;
        const origin=start;start=null;
        if(pad.hasPointerCapture(origin.id))pad.releasePointerCapture(origin.id);
        dot.style.transform='translate(0,0)';pad.classList.remove('practicing');
        const direction=cancel||!e?.altKey?'':classifyGesture(e.clientX-origin.x,e.clientY-origin.y);
        result.textContent=direction?gestureDirections[direction]+' · '+gestureCommands[cfg[direction]]+'!':cancel?'Жест отменён':'Повторите по прямой, не отпуская Alt.';
    };
    pad.addEventListener('pointerdown',e=>{
        if(e.button!==2||!e.altKey||e.ctrlKey||e.shiftKey||e.metaKey||!e.isTrusted)return;
        e.preventDefault();e.stopPropagation();start={x:e.clientX,y:e.clientY,id:e.pointerId};
        last=e;pad.setPointerCapture(e.pointerId);pad.classList.add('practicing');
    });
    pad.addEventListener('pointermove',e=>{
        if(!start||e.pointerId!==start.id)return;
        last=e;
        if(!e.altKey||!(e.buttons&2)){finish(e,true);return}
        const dx=Math.max(-96,Math.min(96,e.clientX-start.x)),dy=Math.max(-48,Math.min(48,e.clientY-start.y));
        dot.style.transform='translate('+dx+'px,'+dy+'px)';
    });
    pad.addEventListener('pointerup',e=>{if(start&&e.pointerId===start.id){e.preventDefault();finish(e)}});
    pad.addEventListener('pointercancel',e=>finish(e,true));
    pad.addEventListener('lostpointercapture',e=>finish(e,true));
    pad.addEventListener('contextmenu',e=>{if(e.altKey||start){e.preventDefault();e.stopPropagation()}});
    pad.addEventListener('keydown',e=>{if(e.key==='Escape'&&start){e.preventDefault();e.stopPropagation();finish(last,true)}});
}
function gestureEvent(message,a){
    if(message!=='glassGesture')return false;
    const cfg=gestureOptions(),t=tabs.get(a.tabId);
    if(!cfg.enabled||modal||!t||a.tabId!==activeTabId||!eligible(a.tabId)||t.uri!==a.uri||
        !Object.hasOwn(gestureDirections,a.direction)||cfg[a.direction]!==a.action||
        !Object.hasOwn(gestureCommands,a.action)||a.action==='none'||a.action==='close'&&t.pinned)return true;
    act(a.action);return true;
}
