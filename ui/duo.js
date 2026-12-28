'use strict';
const lastRoomTab=new WeakMap();
let pair=[],focusMode=false;
const inRoom=t=>(t.room??0)===pref.space;
const roomTabs=()=>userTabEntries().filter(([,t])=>inRoom(t));
const eligible=id=>{const t=tabs.get(id);return !!t&&!t.popupIntent&&!t.failure&&!t.home&&!t.config&&web(t.uri)&&inRoom(t)};
function initDuo(){
    $('page').insertAdjacentHTML('afterend',`<section id="duo" hidden>
      <section class="leaf"><div class="leafHead" id="head0"></div><div class="leafSite" id="view0"></div></section>
      <div role="separator" aria-label="Ширина левой страницы" aria-orientation="vertical" aria-valuemin="25" aria-valuemax="75" tabindex="0" id="seam"></div>
      <section class="leaf"><div class="leafHead" id="head1"></div><div class="leafSite" id="view1"></div></section>
    </section>`);
    $('address').insertAdjacentHTML('beforebegin','<button id="splitBtn" data-act="split" title="Две страницы · Ctrl+Shift+D">'+ico('columns-2')+'</button>');
    $('orientation').insertAdjacentHTML('afterend',button('spaces','layers','Пространства')+'<button id="exitFocus" data-act="focusMode">'+ico('minimize-2')+'Выйти из фокуса</button>');
    const seam=$('seam');
    seam.title='Двойной щелчок — поровну';
    seam.ondblclick=()=>{resizePair(.5);save()};
    seam.onpointerdown=e=>{seam.setPointerCapture(e.pointerId)};
    seam.onpointermove=e=>{
        if(!seam.hasPointerCapture(e.pointerId))return;
        const box=$('duo').getBoundingClientRect();
        resizePair((e.clientX-box.left-6)/(box.width-12));
    };
    seam.onlostpointercapture=save;
    seam.ondblclick=()=>{resizePair(.5);save()};
    seam.onkeydown=e=>{
        if(!['ArrowLeft','ArrowRight','Home'].includes(e.key))return;
        e.preventDefault();resizePair(e.key==='Home'?.5:(pref.pc.ratio||.5)+(e.key==='ArrowLeft'?-.04:.04));save();
    };
    new ResizeObserver(position).observe($('left'));
}
function resizePair(r){
    pref.pc.ratio=Math.max(.25,Math.min(.75,r));
    for(const v of space().pairs||[])if(pair.length===2&&pair.every((id,i)=>tabs.get(id)?.uri===v.urls[i]))v.ratio=pref.pc.ratio;
    position();
}
function showDuo(){
    if(pair.length&&!pair.every(eligible))pair=[];
    const joined=pair.includes(activeTabId);
    const visible=joined&&!focusMode&&$('left').clientWidth>=730;
    $('duo').hidden=!visible;
    $('splitBtn').classList.toggle('on',joined);
    $('splitBtn').title=joined?'Завершить разделение · Ctrl+Shift+D':'Две страницы · Ctrl+Shift+D';
    if(!visible)return false;
    const total=$('duo').clientWidth-12;
    const px=Math.max(310,Math.min(total-310,Math.round((pref.pc.ratio||.5)*total)));
    $('duo').style.setProperty('--first',px+'px');
    $('seam').setAttribute('aria-valuenow',Math.round(px*100/total));
    pair.forEach((id,i)=>{
        const t=tabs.get(id),head=$('head'+i);
        const markup=`<button data-act="chooseLeaf" data-arg="${id}" title="${h(t.uri)}">${tabIcon(t)}<span>${h(t.title)}<small>${h(domain(t.uri))}</small></span></button>`+
          button('clip',clips.some(v=>v.id===id&&v.uri===t.uri)?'check':'plus','В сравнение · выделенный текст',id)+(i?button('pairClips','sparkles','Сравнить выделения'):button('savePair','bookmark','Сохранить Дуэт'))+(i?button('endSplit','x','Завершить разделение'):button('swap','columns-2','Поменять местами'))+button('choosePair','chevron-down','Выбрать страницу',i);
        if(head.dataset.html!==markup){head.innerHTML=markup;head.dataset.html=markup}
        head.classList.toggle('selected',id===activeTabId);
    });
    return true;
}
function choosePair(slot=1){
    const base=pair.includes(activeTabId)?pair[1-slot]:activeTabId;
    if(!eligible(base)){dismiss();return toast('Откройте сайт для разделения экрана')}
    const choices=roomTabs().filter(([id])=>eligible(id)&&id!==base);
    dialog('splitPicker',slot?'Открыть справа':'Открыть слева','columns-2',
        (choices.length?'<h3>Открытые вкладки</h3>'+choices.map(([id,t])=>row('join','globe',t.title,slot+'-'+id,domain(t.uri)).replace(ico('globe'),tabIcon(t))).join(''):'<h3>Новая вкладка</h3>')+
        '<form id="pairForm"><input type="text" aria-label="Адрес или поиск" placeholder="Адрес или поиск" required><button class="primary">Открыть рядом</button></form>');
    $('pairForm').onsubmit=e=>{
        e.preventDefault();const url=address(e.target.elements[0].value);
        if(url)joinPair(slot,createNewTab(false,url),base);
    };
}
function joinPair(slot,id,base=pair.includes(activeTabId)?pair[1-slot]:activeTabId){
    if(!eligible(base)||!eligible(id)||base===id)return;
    dismiss();closeLibrary(false);
    if(!$('side').hidden)hideAssistant();
    setFocusMode(false);
    if(innerWidth<730){toast('Для двух страниц расширьте окно');return}
    pair=slot?[base,id]:[id,base];
    wakeTab(id);wakeTab(base);
    switchToTab(base);position();
}
function selectLeaf(id){
    if(!pair.includes(id)||id===activeTabId||$('duo').hidden)return;
    activeTabId=id;
    if(document.activeElement===$('url'))$('url').blur();
    drawTabs();updateNavigationUI();
    $('tab-'+id)?.scrollIntoView({block:'nearest',inline:'nearest'});
}
function setFocusMode(value){
    focusMode=value;
    if(value){dismiss();closeLibrary(false);if(!$('side').hidden)hideAssistant()}
    document.body.classList.toggle('focused',value);
    railLayout();position();
}
function switchRoom(n){
    if(!pref.spaces[n])return;
    if(active()&&inRoom(active()))lastRoomTab.set(space(),activeTabId);
    if(incognito)space().vertical=pref.pc.vertical;
    pref.space=n;if(incognito)pref.pc.vertical=space().vertical??pref.pc.vertical;else pref.pc.vertical=glassArc.currentStyle()!=='classic';changed();pair=[];railLayout();
    const last=lastRoomTab.get(space());
    const dest=inRoom(tabs.get(last)||{room:-1})?last:roomTabs()[0]?.[0];
    if(dest)switchToTab(dest);else createNewTab();
}
function duoAction(action,arg){
    const id=+arg;
    switch(action){
    case 'split':
        if(pair.includes(activeTabId)){pair=[];position();break}
        if(innerWidth<730){dismiss();toast('Для двух страниц расширьте окно');break}
        closeLibrary(false);if(!$('side').hidden)hideAssistant();
        choosePair();break;
    case 'endSplit':pair=[];position();break;
    case 'swap':pair.reverse();position();break;
    case 'choosePair':choosePair(id);break;
    case 'join':joinPair(...arg.split('-').map(Number));break;
    case 'beside':joinPair(1,id,activeTabId);break;
    case 'chooseLeaf':selectLeaf(id);host('focus',{tabId:id});break;
    case 'focusMode':setFocusMode(!focusMode);break;
    case 'space':switchRoom(id);break;
    case 'moveRoom':
        dialog('moveRoom','Перенести вкладку','layers',pref.spaces.map((s,i)=>i===pref.space?'':row('sendRoom','folder',s.title,id+'-'+i)).join(''));break;
    case 'sendRoom':{
        const [key,dest]=arg.split('-').map(Number);
        if(!tabs.has(key)||!pref.spaces[dest])break;
        dismiss();tabs.get(key).room=dest;
        if(liveGroup(tabs.get(key)))delete tabs.get(key).group;
        if(key===activeTabId)switchRoom(pref.space);else drawTabs();
        toast('Вкладка перенесена · '+pref.spaces[dest].title);break;
    }
    default:return false;
    }
    return true;
}
