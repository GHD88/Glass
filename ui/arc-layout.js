'use strict';
/* Original Glass chrome inspired by Arc-style sidebar layouts, not Firefox CSS. */
window.glassArc=(()=>{
  let editing=false, moved='', frame=0, widthDrag=null, barAnchor=null, bookAnchor=null;
  const modes=['arc','arctic','compact','classic'], widths=[210,280];
  const pc=()=>pref.pc;
  const mode=()=>modes.includes(pc()?.arcMode)?pc().arcMode:'classic';
  function prepare(){
    if(!isDesktop)return;
    if(!pref.pc||typeof pref.pc!=='object')pref.pc={};
    if(!modes.includes(pc().arcMode))pc().arcMode='classic';
    if(!['arc','arctic'].includes(pc().arcExpandedMode))pc().arcExpandedMode=pc().arcMode==='arctic'?'arctic':'arc';
    if(!incognito)pc().vertical=pc().arcMode!=='classic';
    if(typeof pc().arcServiceRail!=='boolean')pc().arcServiceRail=pc().arcMode!=='classic';
    if(!Number.isFinite(pc().arcWidth))pc().arcWidth=244;
    pc().arcWidth=Math.min(widths[1],Math.max(widths[0],pc().arcWidth));
  }
  function applyLayout(){
    if(!isDesktop)return;
    document.body.dataset.arcLayout=mode();
    document.body.classList.toggle('arcServicesOn',pc().arcServiceRail);
    document.body.style.setProperty('--arcRailWidth',pc().arcWidth+'px');
    if($('arcRailResize'))$('arcRailResize').setAttribute('aria-valuenow',String(pc().arcWidth));
    clearTimeout(frame);frame=setTimeout(()=>{if($('arcRail')){measure();railLayout();placement();position()}},0);
  }
  let balancedToolbar=false;
  function placement(){
    if(!barAnchor||!bookAnchor)return;
    const sidebar=document.body.classList.contains('vertical')&&!document.body.classList.contains('focused');
    const side=sidebar&&mode()==='arctic'&&innerWidth>=1010;
    const top=sidebar&&['arc','compact'].includes(mode())&&innerWidth>=1120;
    document.body.classList.toggle('arcTopChrome',top);
    document.body.classList.toggle('arcSideChrome',side);
    const bar=$('bar'),shelf=$('bookShelf'),dest=side?$('rail'):top?$('strip'):$('left');
    const chromeMoved=bar.parentElement!==dest;
    if(chromeMoved){
      if(typeof clearMatches==='function'&&matchSource)clearMatches();
      if(side)$('arcSpace').before(bar);else if(top)$('drag').before(bar);else barAnchor.after(bar);
    }
    const bookDest=side?$('rail'):$('left');
    if(shelf.parentElement!==bookDest){if(side)bar.after(shelf);else bookAnchor.after(shelf)}
    const balanced=top&&mode()==='arc';
    if(balanced!==balancedToolbar){balancedToolbar=balanced;arrangeTools()}
    // renderStrip may have measured before the sidebar toolbar left #strip.
    // Refit once after moving it home so classic tabs reclaim the freed space.
    if(chromeMoved&&!sidebar&&typeof fitStrip==='function')fitStrip();
    window.topbar?.place();
    measure();if(balanced)alignAddress();queueArcticTitle();position();
  }
  let gripFrame=0;
  function measure(){
    const total=($('arcRail')?.offsetWidth||0)+($('rail')?.offsetWidth||0);
    document.body.style.setProperty('--libraryRailInset',total+'px');
    // Never resize the address field inside a ResizeObserver delivery.
    if(!gripFrame)gripFrame=requestAnimationFrame(()=>{gripFrame=0;alignAddress()});
  }
  function alignAddress(){
    // Match the left edge of the page and keep both drag handles equally wide.
    if(mode()==='arc'&&document.body.classList.contains('arcTopChrome')){
      const grip=$('arcDragLeft'),address=$('address'),total=$('left').getBoundingClientRect().left;
      if(!grip||!address)return;
      const r=address.getBoundingClientRect(),width=grip.getBoundingClientRect().width;
      const room=(r.width+width*2-200)/2;
      const next=Math.round(Math.max(15,Math.min(room,total-r.left+width)));
      if(Math.abs(next-width)>=1)document.body.style.setProperty('--arcGrip',next+'px');
    }
  }
  let arcticTitleFrame=0;
  function queueArcticTitle(){if(!arcticTitleFrame)arcticTitleFrame=requestAnimationFrame(drawArcticTitle)}
  function drawArcticTitle(){
    arcticTitleFrame=0;
    const title=$('arcArcticTitle');if(!title||mode()!=='arctic')return;
    const tab=active(),room=space();
    const label=tab?.home?'Главная':tab?.config?'Настройки':(tab?.title||domain(tab?.uri||'')||'Новая вкладка');
    const values=[room.title||'Личное',String(roomTabs().length),label];
    for(let i=0;i<values.length;i++)if(title.children[i].textContent!==values[i])title.children[i].textContent=values[i];
    // Center on the window, while retaining actual, unobstructed drag space.
    const d=$('drag').getBoundingClientRect(),player=$('gtplayer');
    const reserve=player?.parentElement===title?player.offsetWidth+20:12;
    const midpoint=Math.max(reserve+40,Math.min(d.width-40,innerWidth/2-d.left));
    const maxWidth=Math.max(70,Math.min(380,2*Math.min(midpoint-reserve,d.width-midpoint-8)));
    const left=midpoint+'px',max=maxWidth+'px';
    if(title.style.left!==left)title.style.left=left;
    if(title.style.maxWidth!==max)title.style.maxWidth=max;
  }
  let railMotion=null;
  function stopRailMotion(settle=false){
    if(!railMotion)return;
    const {rail,timer,done}=railMotion;railMotion=null;
    clearTimeout(timer);rail.removeEventListener('transitionend',done);
    rail.classList.remove('arcRailMotion');rail.style.removeProperty('width');rail.style.removeProperty('transition');
    if(settle){measure();fitWorkspace();position()}
  }
  function animateRail(rail,from,to){
    if(!rail||rail.hidden||Math.abs(from-to)<1)return;
    // Capture the actual width on interrupted transitions. Only the rail's
    // real geometry moves, never a transformed/hidden native WebView.
    rail.style.setProperty('transition','none');rail.style.width=from+'px';
    void rail.offsetWidth;
    rail.classList.add('arcRailMotion');rail.style.removeProperty('transition');
    const done=e=>{if(e.target===rail&&e.propertyName==='width')stopRailMotion(true)};
    rail.addEventListener('transitionend',done);
    railMotion={rail,done,timer:setTimeout(()=>stopRailMotion(true),450)};
    rail.style.width=to+'px';
  }
  function canAnimateRail(old,value,rail){
    return rail&&!rail.hidden&&!document.hidden&&!document.body.classList.contains('still')&&!document.body.classList.contains('eco')&&
      !matchMedia('(prefers-reduced-motion: reduce)').matches&&((old==='compact'&&['arc','arctic'].includes(value))||(value==='compact'&&['arc','arctic'].includes(old)));
  }
  function setMode(value){
    if(!modes.includes(value)||incognito||value===mode())return;
    const old=mode(),rail=$('rail'),from=rail?.getBoundingClientRect().width||0;
    const animate=canAnimateRail(old,value,rail),oldBar=$('bar').parentElement;
    stopRailMotion();
    if(['arc','arctic'].includes(value))pc().arcExpandedMode=value;
    pc().arcMode=value;pc().vertical=value!=='classic';if(!pc().arcServiceRailChoice)pc().arcServiceRail=value!=='classic';
    save();applyLayout();railLayout();fitWorkspace();renderPins();host('windowLayout',{style:value});
    if(animate){
      // Settle all constraints once at the destination before animating. During
      // the transition the ResizeObserver updates actual page clipping/layout.
      animateRail(rail,from,rail.getBoundingClientRect().width);
      if(oldBar!==$('bar').parentElement&&!$('bar').hidden)$('bar').animate([{opacity:.42},{opacity:1}],{duration:180,easing:'ease-out'});
      position();
    }
  }
  // Every style shows the same top-level bookmarks and workspace quick
  // links; keep their original actions, context commands and persistence.
  function renderPins(){
    const list=$('arcServicePins');if(!list)return;
    const focused=list.contains(document.activeElement)?[document.activeElement.dataset.act,document.activeElement.dataset.arg]:null;
    const seen=new Set();
    function entry(link,index,act){
      if(!web(link.uri))return '';
      const key=new URL(link.uri).href;if(seen.has(key))return '';seen.add(key);
      const label=link.title||domain(link.uri);
      return '<button type="button" class="arcService" data-act="'+act+'" data-arg="'+index+'" title="'+h(label)+' · правая кнопка для изменения" aria-label="'+h(label)+'">'+site(link)+'</button>';
    }
    const markup=incognito?'':space().quick.map((link,index)=>entry(link,index,'quick')).join('')+
      topLevelMarks().map(link=>entry(link,bookmarkLinks.indexOf(link),'bookLink')).join('')+
      button('addLink','plus','Закрепить ссылку');
    if(list.pinMarkup===markup)return;
    list.pinMarkup=markup;list.innerHTML=markup;
    if(focused)([...list.querySelectorAll('button')].find(b=>b.dataset.act===focused[0]&&b.dataset.arg===focused[1])||list.querySelector('[data-act=addLink]'))?.focus({preventScroll:true});
  }
  function drawSpace(){
    if(!$('arcSpace'))return;
    $('arcSpace').innerHTML='<span class="arcSpaceDot"></span><span>'+h(space().title)+'</span>'+ico('chevron-down');
  }
  const layouts=[
    ['classic','Обычный Glass','Привычный интерфейс с вкладками сверху'],
    ['arc','Пространство','Верхняя строка и папки вкладок слева'],
    ['arctic','Левая строка','Навигация, адрес и вкладки в одной боковой панели'],
    ['compact','Компактный','Узкая панель с иконками, больше места странице']
  ];
  function choices(tour=false,quick=false){
    return '<div class="arcLayoutChoices">'+layouts.map(([k,n,desc])=>
      '<button type="button" class="arcLayoutChoice '+k+'" '+(tour?'data-tour-layout="'+k+'"':'data-act="'+(quick?'arcQuickMode':'arcMode')+'" data-arg="'+k+'"')+' aria-pressed="'+(mode()===k)+'"><span class="arcLayoutMini" aria-hidden="true"><span class="arcMiniHead"><i></i><b></b><em></em><i></i></span><span class="arcMiniRail"><i></i><i></i><i></i></span><span class="arcMiniPage"><i></i><b></b><i></i></span></span><strong>'+n+'</strong><small>'+desc+'</small></button>').join('')+'</div>';
  }
  function quickPicker(){
    if(incognito)return;
    dialog('arcStylePicker','Стиль браузера','panels-top-left','<p class="arcIntro">Выберите расположение интерфейса. Тема, вкладки и данные сохранятся.</p>'+choices(false,true)+'<p class="arcIntro">Стиль также можно изменить в настройках внешнего вида.</p>');
  }
  function editor(){
    if(incognito)return;
    dialog('arcLayoutEditor','Оформление окна','panels-top-left',
      '<p class="arcIntro">GLASS / Выберите компоновку окна</p>'+choices()+
      '<h3>Закреплённые ссылки</h3><div class="settings"><label class="setting"><span>Показывать панель слева</span><input id="arcServicesToggle" type="checkbox" '+(pc().arcServiceRail?'checked':'')+'></label>'+
      row('quickList','layout-grid','Управлять закреплёнными ссылками')+row('addLink','plus','Закрепить ссылку')+
      '</div><p>Здесь и на главной странице показываются одни и те же ссылки текущего пространства.</p><h3>Панель инструментов</h3><div class="line"><button class="primary" data-act="arcEditTools">Перетаскивать кнопки</button><button class="secondary" data-act="arcResetTools">Сбросить порядок</button></div><p>Сначала включите настройку, затем перетащите расширения, переводчик, загрузки, профиль или ИИ прямо в верхней панели.</p>');
    $('arcServicesToggle').onchange=e=>{pc().arcServiceRail=e.target.checked;pc().arcServiceRailChoice=true;save();applyLayout();fitWorkspace()};

  }
  function editTools(value){
    editing=value&&!incognito;
    document.body.classList.toggle('arcToolEditing',editing);
    $('arcEditFinish').hidden=!editing;
    for(const id of Object.keys(toolsOnBar)){
      const node=$(id);if(!node)continue;
      node.draggable=editing;
      if(editing)node.setAttribute('aria-grabbed','false');else node.removeAttribute('aria-grabbed');
    }
    if(!editing){moved='';$('bar').querySelectorAll('.arcDropTarget').forEach(x=>x.classList.remove('arcDropTarget'))}
  }
  function reorder(from,to,after=false){
    const order=toolOrder(),i=order.indexOf(from),j=order.indexOf(to);
    if(i<0||j<0||i===j)return false;
    order.splice(i,1);const target=order.indexOf(to)+(after?1:0);order.splice(target,0,from);
    pc().tools=order;save();arrangeTools();position();return true;
  }
  function initialize(){
    if(!isDesktop||$('arcRail'))return;
    barAnchor=document.createComment('Glass toolbar home');$('bar').before(barAnchor);bookAnchor=document.createComment('Glass shelf home');$('bookShelf').before(bookAnchor);
    const wall=document.createElement('div');wall.id='arcWallpaper';wall.setAttribute('aria-hidden','true');$('left').prepend(wall);
    const rail=document.createElement('aside');rail.id='arcRail';rail.setAttribute('aria-label','Боковая панель и закреплённые ссылки');
    rail.innerHTML='<div class="arcRailTop">'+button('home','house','Главная')+button('favorites','bookmark','Закладки')+button('overview','layout-grid','Обзор вкладок')+'</div><div id="arcServicePins"></div><div class="arcRailBottom">'+button('translateNow','languages','Перевести страницу')+(!incognito?'<button type="button" data-act="addons" title="Расширения" aria-label="Расширения">'+puzzle+'</button>':'')+button('history','history','История')+button('recentFiles','download','Загрузки и история')+button('settings','settings','Настройки')+button('gScreenshot','camera','Снимок страницы')+button('arcClipboard','copy','Буфер обмена')+(!incognito?button('arcCustomize','ellipsis','Настроить панель'):'')+'</div>';
    $('main').prepend(rail);
    rail.addEventListener('contextmenu',e=>{if(e.target.closest('#arcServicePins [data-act=bookLink]'))markMenu(e)});
    rail.addEventListener('keydown',e=>{
      const target=e.target.closest('#arcServicePins :is([data-act=quick],[data-act=bookLink])');
      if(target&&(e.key==='ContextMenu'||(e.shiftKey&&e.key==='F10'))){
        e.preventDefault();e.stopPropagation();
        target.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,cancelable:true}));
        $('dialog').querySelector('[data-quick-choice],.markCmd')?.focus({preventScroll:true});
      }
    });
    const spaceButton=document.createElement('button');spaceButton.id='arcSpace';spaceButton.dataset.act='spaces';spaceButton.title='Рабочие пространства';spaceButton.setAttribute('aria-label','Рабочие пространства');
    $('rail').prepend(spaceButton);drawSpace();
    $('rail').querySelector('.railHead').insertAdjacentHTML('beforeend',button('arcCompact','panel-left','Свернуть или развернуть панель вкладок'));
    const resizer=document.createElement('div');resizer.id='arcRailResize';resizer.tabIndex=0;resizer.setAttribute('role','separator');resizer.setAttribute('aria-label','Ширина панели вкладок');resizer.setAttribute('aria-orientation','vertical');resizer.setAttribute('aria-valuemin',String(widths[0]));resizer.setAttribute('aria-valuemax',String(widths[1]));$('rail').append(resizer);
    function size(n,commit=false){
      pc().arcWidth=Math.max(widths[0],Math.min(widths[1],Math.round(n)));
      document.body.style.setProperty('--arcRailWidth',pc().arcWidth+'px');resizer.setAttribute('aria-valuenow',String(pc().arcWidth));position();if(commit)save();
    }
    resizer.onpointerdown=e=>{if(e.button!==0||incognito)return;widthDrag={x:e.clientX,w:$('rail').offsetWidth};resizer.setPointerCapture(e.pointerId);e.preventDefault()};
    resizer.onpointermove=e=>{if(widthDrag&&resizer.hasPointerCapture(e.pointerId))size(widthDrag.w+e.clientX-widthDrag.x)};
    resizer.onlostpointercapture=()=>{if(widthDrag){widthDrag=null;save();fitWorkspace()}};
    resizer.onkeydown=e=>{if(incognito||!['ArrowLeft','ArrowRight'].includes(e.key))return;e.preventDefault();size(pc().arcWidth+(e.key==='ArrowRight'?12:-12),true);fitWorkspace()};
    $('drag').insertAdjacentHTML('beforebegin','<button id="arcEditFinish" data-act="arcFinishTools" title="Закончить настройку" hidden>'+ico('check')+' Готово</button>');
    const bar=$('bar');
    const grip=document.createElement('div');grip.id='arcDragLeft';grip.setAttribute('aria-hidden','true');
    $('address').before(grip);
    const toolSize=new ResizeObserver(measure);
    for(const node of [$('strip'),$('address'),$('left')])toolSize.observe(node);
    const arcticTitle=document.createElement('div');arcticTitle.id='arcArcticTitle';
    arcticTitle.innerHTML='<span class="arcArcticSpace"></span><span class="arcArcticCount"></span><span class="arcArcticPage"></span>';
    $('drag').append(arcticTitle);
    const arcticObserver=new MutationObserver(queueArcticTitle);
    arcticObserver.observe($('railTabs'),{subtree:true,childList:true,characterData:true,attributes:true,attributeFilter:['aria-current']});
    arcticObserver.observe($('tabCount'),{childList:true,characterData:true,subtree:true});
    arcticObserver.observe($('space'),{childList:true,characterData:true,subtree:true});
    bar.addEventListener('click',e=>{if(editing&&Object.hasOwn(toolsOnBar,e.target.closest('button')?.id||'')){e.preventDefault();e.stopImmediatePropagation()}},true);
    bar.addEventListener('dragstart',e=>{const n=e.target.closest('button');if(!editing||!Object.hasOwn(toolsOnBar,n?.id||''))return;moved=n.id;n.setAttribute('aria-grabbed','true');e.dataTransfer.effectAllowed='move';e.dataTransfer.setData('application/x-glass-toolbar',moved)});
    bar.addEventListener('dragover',e=>{const n=e.target.closest('button');if(!editing||!moved||!Object.hasOwn(toolsOnBar,n?.id||'')||n.id===moved)return;e.preventDefault();bar.querySelectorAll('.arcDropTarget').forEach(x=>x.classList.remove('arcDropTarget'));n.classList.add('arcDropTarget')});
    bar.addEventListener('drop',e=>{const n=e.target.closest('button');if(!editing||!moved||!Object.hasOwn(toolsOnBar,n?.id||''))return;e.preventDefault();e.stopPropagation();const r=n.getBoundingClientRect();reorder(moved,n.id,e.clientX>r.left+r.width/2);n.classList.remove('arcDropTarget')});
    bar.addEventListener('dragend',()=>{if(moved)$(moved)?.setAttribute('aria-grabbed','false');moved='';bar.querySelectorAll('.arcDropTarget').forEach(x=>x.classList.remove('arcDropTarget'))});
    window.addEventListener('blur',()=>{if(editing)editTools(false)});window.addEventListener('resize',placement);
    new ResizeObserver(measure).observe(rail);new ResizeObserver(()=>{measure();if(railMotion){if($('rail').hidden)stopRailMotion(true);else position()}}).observe($('rail'));
    document.addEventListener('visibilitychange',()=>{if(document.hidden)stopRailMotion(true)});
    new MutationObserver(drawSpace).observe($('space'),{childList:true});
    renderPins();applyLayout();
  }
  function clipboardPanel(){
    if(modal==='arcClipboard'){dismiss();return}
    dialog('arcClipboard','Буфер обмена','copy',
      '<p class="muted" id="arcClipStatus">Текст остаётся в этом окне. При необходимости нажмите Ctrl+V.</p>'+
      '<textarea id="arcClipText" rows="5" aria-label="Текст буфера обмена" placeholder="Вставьте или отредактируйте текст" maxlength="65536"></textarea>'+
      '<div class="line"><button type="button" class="secondary" id="arcClipRead">Прочитать буфер</button><button type="button" class="primary" id="arcClipCopy">Копировать</button></div>');
    if(modal!=='arcClipboard'||!$('arcClipText'))return;
    const field=$('arcClipText'),status=$('arcClipStatus');
    const alive=()=>modal==='arcClipboard'&&$('arcClipText')===field;
    async function read(){
      if(!alive())return;
      try{
        const value=await navigator.clipboard.readText();
        if(!alive())return;
        field.value=value.slice(0,65536);
        status.textContent=value.length>65536?'Показаны первые 65 536 символов; исходный буфер не изменён.':value?'Текст из буфера обмена.':'В буфере нет текста.';
      }catch{if(alive()){status.textContent='Вставьте текст сочетанием Ctrl+V.';field.focus()}}
    }
    $('arcClipRead').onclick=read;
    $('arcClipCopy').onclick=async()=>{
      try{await navigator.clipboard.writeText(field.value);if(alive())status.textContent='Скопировано в буфер обмена.'}
      catch{if(alive()){field.focus();field.select();status.textContent='Нажмите Ctrl+C для копирования.'}}
    };
    read();
  }
  function action(act,arg){
    if(!isDesktop)return false;
    switch(act){
      case 'orientation':if(incognito)return false;quickPicker();return true;
      case 'arcQuickMode':if(!incognito){setMode(arg);dismiss()}return true;
      case 'arcClipboard':clipboardPanel();return true;
      case 'arcCustomize':editor();return true;
      case 'arcMode':setMode(arg);editor();return true;
      case 'arcCompact':if(!incognito){setMode(mode()==='compact'?(['arc','arctic'].includes(pc().arcExpandedMode)?pc().arcExpandedMode:'arc'):'compact')}return true;
      case 'arcEditTools':dismiss();editTools(true);toast('Перетащите кнопки. Нажмите «Готово» для завершения.');return true;
      case 'arcFinishTools':editTools(false);toast('Порядок инструментов сохранён');return true;
      case 'arcResetTools':if(!incognito){delete pc().tools;save();arrangeTools();position();editor()}return true;
      default:return false;
    }
  }
  const settings=()=>'<h3>Компоновка Glass</h3><div class="settings">'+row('arcCustomize','panels-top-left','Оформление окна и панели', '',mode()==='arc'?'Пространство':mode()==='arctic'?'Левая строка':mode()==='compact'?'Компактная':'Классическая')+'</div>';
  function matchLayout(style){
    if(!incognito||!modes.includes(style))return;
    pc().arcMode=style;pc().vertical=style!=='classic';pc().arcServiceRail=pc().vertical;
    stopRailMotion();applyLayout();railLayout();fitWorkspace();renderPins();
  }
  return Object.freeze({matchLayout,prepare,initialize,settings,action,reorder,measure,drawSpace,placement,choices,chooseStyle:setMode,renderPins,queueTitle:queueArcticTitle,currentStyle:mode,currentLabel:()=>layouts.find(x=>x[0]===mode())[1]});
})();