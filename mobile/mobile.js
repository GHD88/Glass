'use strict';
const $=id=>document.getElementById(id);
const esc=value=>String(value??'').replace(/[<>"'&]/g,c=>({'<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;','&':'&amp;'}[c]));
const btn=(action,icon,label,id='',cls='')=>'<button type="button" class="'+cls+'" data-do="'+action+'" data-id="'+id+'" aria-label="'+esc(label)+'">'+icons[icon]+'</button>';
const row=(action,icon,title,id='',note='')=>'<button class="row" data-do="'+action+'" data-id="'+id+'">'+icons[icon]+'<span class="label"><strong>'+esc(title)+'</strong>'+(note?'<small>'+esc(note)+'</small>':'')+'</span>'+icons['chevron-right']+'</button>';
function host(message,args={}){
    const packet={message,args};
    if(window.GlassAndroid)window.GlassAndroid.postMessage(JSON.stringify(packet));
    else window.webkit?.messageHandlers?.glass?.postMessage(packet);
}
const themes={Violet:'#ba83ff',Ocean:'#64baff',Emerald:'#49e3ae',Rose:'#ff78b6',Orange:'#ff943d',Clay:'#e9956e',Lagoon:'#46dce0',Ruby:'#ff687a'};
const providers={Google:'https://www.google.com/search?q=',Яндекс:'https://ya.ru/search/?text=',DuckDuckGo:'https://duckduckgo.com/?q=',Bing:'https://www.bing.com/search?q='};
function web(value){
    try{
        const u=new URL(value);
        return ['http:','https:'].includes(u.protocol)&&u.hostname&&!u.username&&!u.password?u.href:'';
    }catch{return ''}
}
function address(text,search=true){
    text=text.trim();
    if(!text)return '';
    if(/^https?:\/\//i.test(text))return web(text);
    if(!/\s/.test(text)&&/^(?:[^/:?#]+\.[^/:?#]+|localhost|\[[\da-f:]+\])(?::\d+)?(?:[/?#]|$)/i.test(text))return web('https://'+text);
    if(!search||/^(?:data|javascript|file|intent|blob|about|content):/i.test(text))return '';
    return providers[state.engine]+encodeURIComponent(text);
}
const domain=uri=>web(uri)?new URL(uri).host:'';
function read(key){
    try{return JSON.parse(localStorage.getItem(key))||{}}catch{return {}}
}
const key='glass.mobile.39';
const previous=read('glass.v1');
const state=read(key);
const list=v=>Array.isArray(v)?v:[];
const link=v=>({title:String(v.title||domain(v.uri)),uri:web(v.uri)});
const freshRoom=title=>({title,quick:[],groups:[]});
state.theme=state.theme||previous.theme?.name;
if(!['dark','light','auto'].includes(state.mode))state.mode='dark';
const dayMode=()=>state.mode==='light'||(state.mode==='auto'&&new Date().getHours()>=8&&new Date().getHours()<20);
let schemeTimer;
if(!Object.prototype.hasOwnProperty.call(themes,state.theme))state.theme='Violet';
state.engine=state.engine||previous.engine;
if(!Object.prototype.hasOwnProperty.call(providers,state.engine))state.engine='Google';
state.ai=state.ai===-2?-2:-1;
state.rooms=list(state.rooms||previous.spaces).filter(r=>r?.title).map(r=>({
    title:String(r.title),quick:list(r.quick).filter(x=>web(x?.uri)).map(link),
    groups:list(r.groups).filter(g=>g?.title).map(g=>({title:String(g.title),links:list(g.links).filter(x=>web(x?.uri)).map(link)}))
}));
if(!state.rooms.length)state.rooms.push(freshRoom('Личное'));
if(!Number.isInteger(state.room)||!state.rooms[state.room])state.room=0;
const room=()=>state.rooms[state.room];
let seq=0,active,chat=false,sheet='',renderNumber=0,anchor,closed=[],layoutFrame,lastLayout,toastTimer;
const make=(item={})=>({id:++seq,card:/^[a-f0-9]{32}$/.test(item.card)?item.card:cards.key(),title:item.title||'',uri:web(item.uri),live:false,
    group:typeof item.group==='string'?item.group.slice(0,40):''});
let access=false,readToken=0,pendingRead=null;
const folded=new Set(list(state.folded));
const tabs=list(state.tabs).filter(t=>t&&(!t.uri||web(t.uri))).map(make);
delete state.tabs;
if(!tabs.length)tabs.push(make());
active=tabs[state.index]||tabs[0];
const chats=[{id:-1},{id:-2}];
const current=()=>chat?chats[-state.ai-1]:active;
function toast(message){
    clearTimeout(toastTimer);
    $('toast').textContent=message;$('toast').hidden=false;
    toastTimer=setTimeout(()=>$('toast').hidden=true,2400);
}
function save(notify=true){
    if(notify&&window.glassSyncReady)cloud.changed();
    try{localStorage.setItem(key,JSON.stringify({...state,folded:[...folded].filter(g=>tabs.some(t=>t.group===g)),index:tabs.indexOf(active),tabs:tabs.map(t=>({title:t.title,uri:t.uri,group:t.group,card:t.card}))}))}
    catch{toast('Не удалось сохранить изменения на устройстве')}
}
function wall(name){if(dayMode())return 'url("wall/'+name+'Day.svg")';return 'url("wall/'+(name==='Clay'?'ClayDark':name)+(['Clay','Lagoon','Ruby'].includes(name)?'.svg':'.webp')+'")'}
function paint(){
    const light=dayMode(),root=document.documentElement;
    root.classList.toggle('daylight',light);
    const style=root.style,accent=themes[state.theme];
    root.dataset.theme=state.theme;
    const darkInk={Violet:'#6737b0',Ocean:'#155695',Rose:'#963364',Emerald:'#11664c',Orange:'#904007',Clay:'#88432d',Lagoon:'#00616b',Ruby:'#a11b41'}[state.theme];
    style.setProperty('--dayInk',darkInk);
    clearTimeout(schemeTimer);
    if(state.mode==='auto')schemeTimer=setTimeout(paint,60000-Date.now()%60000);
    host('scheme',{light});
    for(const b of document.querySelectorAll('[data-do=scheme]'))b.setAttribute('aria-pressed',String(['dark','light','auto'][+b.dataset.id]===state.mode));
    for(const [i,b] of [...document.querySelectorAll('.theme')].entries())b.querySelector('i').style.backgroundImage=wall(Object.keys(themes)[i]);
    style.setProperty('--wall',wall(state.theme));
    style.setProperty('--accent',accent);style.setProperty('--tint',accent+'33');
    style.setProperty('--light',light?darkInk:'color-mix(in srgb, '+accent+' 56%, white)');
}
function drawHome(){
    const r=room();
    $('room').textContent=r.title;
    $('quick').innerHTML=r.quick.map((q,i)=>'<button data-do="quick" class="shortcut" data-id="'+i+'"><b class="tile">'+esc(Array.from(q.title)[0].toUpperCase())+'</b><span>'+esc(q.title)+'</span></button>').join('')+
        '<button class="shortcut" data-do="add"><b class="tile">'+icons.plus+'</b><span>Добавить</span></button>';
    $('collections').innerHTML='<div class="collection">'+row('favorites','bookmark','Закладки')+row('history','history','История')+
        r.groups.map((g,i)=>row('group','folder',g.title,i,g.links.length+' стр.')).join('')+row('saveGroup','folder-plus','Создать группу')+'</div>';
}
function place(force=false){
    if(force)lastLayout=null;
    cancelAnimationFrame(layoutFrame);
    layoutFrame=requestAnimationFrame(()=>{
        const t=current(),rects=[];
        if(!sheet&&t.live&&!t.error&&(chat||t.uri)){
            const r=$(chat?'chat':'page').getBoundingClientRect(),px=n=>Math.round(n*devicePixelRatio);
            if(r.width>0&&r.height>0)rects.push({id:t.id,x:px(r.left),y:px(r.top),w:px(r.width),h:px(r.height)});
        }
        const next=JSON.stringify(rects);
        if(next!==lastLayout){lastLayout=next;host('layout',{rects})}
    });
}
function display(){
    const t=current(),home=!chat&&!t.uri;
    $('home').hidden=!home;$('web').hidden=chat||home;$('ai').hidden=!chat;$('dock').hidden=chat;
    $('failure').hidden=!t.error;$('outside').hidden=!chat;
    $('count').textContent=tabs.length;
    $('attach').disabled=!access||!active.live||!active.uri||active.isLoading||active.error||!!pendingRead;
    $('prev').disabled=!t.uri&&!t.canGoBack;$('next').disabled=!t.canGoForward;
    if(document.activeElement!==$('url'))$('url').value=domain(active.uri);
    $('protocol').innerHTML=icons[active.uri.startsWith('https:')?'lock-keyhole':'globe'];
    $('reload').innerHTML=icons[t.isLoading?'x':'refresh-cw'];
    $('reload').classList.toggle('loading',!!t.isLoading);
    $('reload').setAttribute('aria-label',t.isLoading?'Остановить':'Обновить');
    for(const b of document.querySelectorAll('.switch button'))b.setAttribute('aria-pressed',+b.dataset.id===state.ai);
    if(!home&&!sheet&&!t.live&&!t.error){
        t.live=true;t.isLoading=true;lastLayout=null;
        host(1,{tabId:t.id,uri:t.uri||''});
    }
    place();
}
function dismiss(){
    if(sheet==='editPassword'||sheet==='account')$('content').replaceChildren();
    ++renderNumber;sheet='';$('shade').hidden=true;$('shell').inert=false;
    if(anchor?.isConnected&&!anchor.closest('[hidden]')&&anchor.tagName==='BUTTON')anchor.focus({preventScroll:true});
    anchor=null;display();
}
function show(type,title,html){
    if(!sheet)anchor=document.activeElement;
    sheet=type;++renderNumber;$('panel').dataset.type=type;
    $('heading').textContent=title;$('content').innerHTML=html;$('content').scrollTop=0;
    $('shell').inert=true;$('shade').hidden=false;
    if(lastLayout!=='[]'){host('layout',{rects:[]});lastLayout='[]'}
    $('panel').querySelector('[data-do=close]').focus({preventScroll:true});
}
function focusTab(t){
    if(t.group)folded.delete(t.group);
    cancelRead();
    active=t;chat=false;$('query').value='';dismiss();save();
}
function openTab(uri='',title=''){
    const t=make({uri,title});tabs.push(t);focusTab(t);
}
function navigate(uri){
    if(!web(uri)){toast('Проверьте адрес сайта');return}
    if(uri!==active.uri)cards.forget(active);
    Object.assign(active,{uri,title:domain(uri),error:false,isLoading:true});
    if(active.live)host(10,{tabId:active.id,uri});
    focusTab(active);
}
function closeTab(t){
    if(!t)return;
    const i=tabs.indexOf(t);
    if(t.uri){closed.unshift({...link(t),group:t.group});closed.length=Math.min(20,closed.length)}
    cards.forget(t);tabs.splice(i,1);if(t.live)host(13,{tabId:t.id});
    if(!tabs.length)tabs.push(make());
    if(active===t)active=tabs[Math.min(i,tabs.length-1)];
    save();display();
    if(sheet==='tabs')overview();
}
function back(system=false){
    if(sheet)return dismiss();
    if(chat){cancelRead();chat=false;display();return}
    if(active.canGoBack&&!active.error){host(4,{tabId:active.id});return}
    if(active.uri){
        if(tabs.length>1&&system){closeTab(active);return}
        if(active.live)host(13,{tabId:active.id});
        const i=tabs.indexOf(active);cards.forget(active);tabs[i]=make();focusTab(tabs[i]);return;
    }
    if(system){if(tabs.length>1)closeTab(active);else host(14)}
}
function overview(){
    const offset=sheet==='tabs'?$('content').scrollTop:null;
    const groups=new Map();
    for(const t of tabs){
        if(!groups.has(t.group))groups.set(t.group,[]);
        groups.get(t.group).push(t);
    }
    let html='<div class="tabTools">'+row('organize','folder-plus','Сгруппировать')+btn('new','plus','Новая вкладка')+'</div>';
    for(const [name,items] of groups){
        if(name)html+='<div class="item">'+row('fold',folded.has(name)?'chevron-right':'chevron-down',name,items[0].id,items.length+' вкл.')+btn('organize','pencil','Настроить группу',items[0].id)+'</div>';
        else if(groups.size>1)html+='<h3>Без группы</h3>';
        if(name&&folded.has(name))continue;
        html+='<div class="tabs">'+items.map(t=>{
            const title=t.title||domain(t.uri)||'Новая вкладка';
            const fallback=t.uri?'<b>'+esc(domain(t.uri)[0]?.toUpperCase())+'</b>':icons.house;
            const preview=t.preview?'<img loading="lazy" alt="" src="'+esc(t.preview)+'">':fallback;
            return '<div class="tab '+(t===active?'current':'')+'"><button data-do="switch" aria-pressed="'+(t===active)+'" data-id="'+t.id+'"><span class="tabTitle">'+esc(title)+'</span><small>'+esc(domain(t.uri)||'Glass')+'</small><span class="snap" id="preview-'+t.id+'">'+preview+'</span></button>'+btn('removeTab','x','Закрыть '+title,t.id)+'</div>';
        }).join('')+'</div>';
    }
    show('tabs','Вкладки · '+tabs.length,html+(closed.length?row('restore','rotate-ccw','Вернуть закрытую вкладку',0,closed[0].title):''));
    if(offset!==null)$('content').scrollTop=offset;
    else document.querySelector('.tab.current')?.scrollIntoView({block:'nearest'});
}
function organize(id){
    const seed=tabs.find(t=>t.id===id),name=seed?.group||'';
    const checks=tabs.map(t=>'<label class="row"><input type="checkbox" value="'+t.id+'" '+((name?name===t.group:t===active)?'checked':'')+'><span class="label"><strong>'+esc(t.title||domain(t.uri)||'Новая вкладка')+'</strong><small>'+esc([domain(t.uri),t.group].filter(Boolean).join(' · '))+'</small></span></label>').join('');
    show('organize',name?'Изменить группу':'Сгруппировать вкладки','<form id="organize"><input name="name" required maxlength="40" aria-label="Название группы" placeholder="Название группы" value="'+esc(name)+'">'+
        '<div id="members">'+checks+'</div><button class="primary">Сохранить группу</button></form>'+(name?row('ungroup','layers','Разгруппировать без закрытия',id):''));
    $('organize').onsubmit=e=>{
        e.preventDefault();
        const title=e.target.elements.namedItem('name').value.trim();
        const selected=new Set([...document.querySelectorAll('#members input:checked')].map(b=>+b.value));
        if(!title||!selected.size)return toast('Укажите название и выберите вкладки');
        for(const t of tabs){
            if(selected.has(t.id))t.group=title;
            else if(name&&t.group===name)t.group='';
        }
        folded.delete(title);save();overview();
    };
}
function cancelRead(){
    clearTimeout(pendingRead?.timer);pendingRead=null;$('attach').textContent='В черновик';
}
$('allowRead').onchange=e=>{
    access=e.target.checked;cancelRead();
    host('aiAccess',{enabled:access});
    display();
};
function attach(){
    if(!chat||!access||$('attach').disabled)return;
    const token=++readToken;
    pendingRead={token,id:active.id,uri:active.uri,timer:setTimeout(()=>{cancelRead();display();$('attach').textContent='Повторить'},7000)};
    $('attach').textContent='Читаю…';display();
    host('readPage',{token,tabId:active.id,uri:active.uri});
}
function settings(){
    show('themes','Оформление','<div class="schemeBar" role="group" aria-label="Режим оформления">'+['Тёмная','Светлая','По времени'].map((title,i)=>'<button data-do="scheme" data-id="'+i+'" aria-pressed="'+(state.mode===['dark','light','auto'][i])+'">'+icons[['moon','sun','clock-3'][i]]+title+'</button>').join('')+'</div><div class="themes">'+Object.keys(themes).map((name,i)=>'<button class="theme" data-do="theme" data-id="'+i+'" aria-pressed="'+(state.theme===name)+'"><i style="background-image:'+wall(name).replaceAll('"','&quot;')+'">'+(state.theme===name?icons.check:'')+'</i><span>'+name+'</span></button>').join('')+'</div><h3>Поисковая система</h3><select id="engine" aria-label="Поисковая система">'+Object.keys(providers).map(n=>'<option '+(state.engine===n?'selected':'')+'>'+n+'</option>').join('')+'</select><p>Glass · 1.0.0.40</p>');
    $('engine').onchange=e=>{state.engine=e.target.value;save()};
}
function editor(type,title,fields,commit){
    show(type,title,'<form id="edit">'+fields.map(([name,label,value])=>'<label>'+label+'<input autocomplete="off" name="'+name+'" value="'+esc(value)+'" maxlength="'+(name==='uri'?4096:72)+'" required></label>').join('')+'<button class="primary">Сохранить</button></form>');
    $('edit').onsubmit=e=>{
        e.preventDefault();
        const data=Object.fromEntries(new FormData(e.target));
        data.title=data.title.trim();
        if(!data.title)return toast('Введите название');
        if('uri' in data&&!(data.uri=address(data.uri,false)))return toast('Введите адрес сайта');
        commit(data);drawHome();save();dismiss();
    };
}
function shortcuts(){
    show('shortcuts','Быстрый доступ',room().quick.map((q,i)=>'<div class="item">'+row('edit','pencil',q.title,i,domain(q.uri))+btn('removeQuick','trash-2','Удалить ярлык',i)+'</div>').join('')+row('add','plus','Добавить сайт'));
}
function group(i){
    const g=room().groups[i];
    show('group',g.title,row('openGroup','layers','Открыть все',i)+g.links.map((q,j)=>row('visitGroup','globe',q.title,j,domain(q.uri))).join('')+
        (active.uri&&!g.links.some(x=>x.uri===active.uri)?row('append','plus','Добавить текущую страницу',i):'')+row('removeGroup','trash-2','Удалить группу',i));
    $('content').dataset.group=i;
}
async function write(store,fn,notify=true){
    const db=await database;
    await new Promise((ok,fail)=>{
        const tx=db.transaction(store,'readwrite');
        tx.oncomplete=()=>{if(notify&&window.glassSyncReady)cloud.changed();ok()};tx.onabort=()=>fail(tx.error);fn(tx.objectStore(store));
    });
}
function storageFailure(){toast('Хранилище недоступно. Проверьте свободное место')}
async function remember(t){
    if(!web(t.uri)||t.last===t.uri)return;
    const item={...link(t),timestamp:new Date()},uri=t.uri;
    t.last=uri;
    try{await write('history',s=>s.add(item))}catch{t.last='';storageFailure()}
}
async function bookmark(){
    const t=link(active);
    if(!t.uri)return;
    await write('favorites',s=>s.put(t));library('favorites');
}
let results=[],shown=60,searchTimer;
function library(type){
    const fav=type==='favorites';shown=60;
    show(type,fav?'Закладки':'История','<input id="filter" type="search" placeholder="Название или адрес" aria-label="Поиск"><div id="results"></div>'+
        (fav?'':row('clearAsk','trash-2','Очистить историю')));
    $('filter').oninput=()=>{
        ++renderNumber;shown=60;clearTimeout(searchTimer);
        searchTimer=setTimeout(()=>{if(sheet===type)fill().catch(storageFailure)},130);
    };
    fill().catch(storageFailure);
}
async function fill(){
    const ticket=++renderNumber,type=sheet,query=$('filter').value.toLowerCase().trim(),db=await database;
    if(ticket!==renderNumber)return;
    const items=[];
    const store=db.transaction(type).objectStore(type);
    const cursor=(type==='history'?store.index('timestamp'):store).openCursor(null,'prev');
    cursor.onerror=storageFailure;
    cursor.onsuccess=()=>{
        if(ticket!==renderNumber)return;
        const c=cursor.result;
        if(c&&items.length<=shown){
            const v=c.value;
            if((String(v.title)+' '+v.uri).toLowerCase().includes(query)&&web(v.uri))items.push({...v,key:c.primaryKey});
            c.continue();return;
        }
        let day='',html='';
        results=items.slice(0,shown);
        results.forEach((v,i)=>{
            const date=type==='history'?new Date(v.timestamp).toLocaleDateString('ru-RU',{day:'numeric',month:'long',year:'numeric'}):'';
            if(day!==date){day=date;html+='<h3>'+esc(day)+'</h3>'}
            html+='<div class="item">'+row('visit','globe',v.title||domain(v.uri),i,domain(v.uri))+btn('delete','trash-2','Удалить запись',i)+'</div>';
        });
        $('results').innerHTML=(html||'<p>'+(query?'Ничего не найдено':type==='history'?'Здесь появятся посещённые страницы.':'Добавляйте страницы через меню сайта.')+'</p>')+(items.length>shown?row('more','chevron-down','Показать ещё'):'');
    };
}
async function act(action,id){
    switch(action){
    case 'close':case 'dismiss':back(true);break;
    case 'home':if(!active.uri)dismiss();else openTab();break;
    case 'new':openTab();break;
    case 'tabs':overview();break;
    case 'organize':organize(id);break;
    case 'fold':case 'ungroup':{
        const name=tabs.find(t=>t.id===id)?.group;
        if(!name)return;
        if(action==='ungroup'){for(const t of tabs)if(t.group===name)t.group='';folded.delete(name)}
        else if(folded.has(name))folded.delete(name);else folded.add(name);
        save();overview();break;
    }
    case 'attach':attach();break;
    case 'switch':focusTab(tabs.find(t=>t.id===id));break;
    case 'removeTab':closeTab(tabs.find(t=>t.id===id));break;
    case 'restore':{const item=closed.shift();if(item){const t=make(item);tabs.push(t);focusTab(t)}break}
    case 'back':back();break;
    case 'forward':host(3,{tabId:active.id});break;
    case 'reload':case 'retry':{
        const t=current();t.error=false;
        if(t.live){const stop=action==='reload'&&t.isLoading;host(stop?8:7,{tabId:t.id});t.isLoading=!stop}
        display();break;
    }
    case 'assistant':case 'chat':
        if(action==='chat')state.ai=id;
        chat=true;dismiss();save();break;
    case 'external':host('external',{tabId:state.ai});break;
    case 'copyDraft':
        if($('draft').value.trim()){
            host('copy',{text:$('draft').value});$('draft').blur();
            const copy=$('prompt').querySelector('button');copy.innerHTML=icons.check;
            setTimeout(()=>copy.innerHTML=icons.copy,1400);
        }
        else $('draft').focus();
        break;
    case 'menu':
        show('menu','Glass',row('account','user-round',cloud.loginName()||'Войти в Glass',0,'Аккаунт и синхронизация')+(active.uri?row('bookmark','bookmark','В закладки')+row('share','share-2','Поделиться')+row('add','circle-plus','На главный экран'):'')+
            row('favorites','book-marked','Закладки')+row('history','history','История')+row('shortcuts','layout-grid','Быстрый доступ')+
            row('saveGroup','folder-plus','Сохранить открытые страницы')+
            room().groups.map((g,i)=>row('group','folder',g.title,i)).join('')+
            row('rooms','layers','Пространства')+row('themes','palette','Темы и поиск',0,state.theme));break;
    case 'themes':settings();break;
    case 'scheme':state.mode=['dark','light','auto'][id];paint();save();break;
    case 'theme':
        state.theme=Object.keys(themes)[id];if(state.theme==='Clay')state.mode='dark';paint();save();
        for(const [i,b] of [...document.querySelectorAll('.theme')].entries()){
            b.setAttribute('aria-pressed',i===id);b.querySelector('i').innerHTML=i===id?icons.check:'';
        }break;
    case 'rooms':
        show('rooms','Пространства',state.rooms.map((r,i)=>row('room',i===state.room?'check':'layers',r.title,i)).join('')+row('newRoom','plus','Создать пространство')+'<p>У каждого пространства свои ярлыки и группы. История и закладки общие.</p>');break;
    case 'room':state.room=id;save();drawHome();dismiss();break;
    case 'newRoom':editor('newRoom','Новое пространство',[['title','Название','']],v=>{state.room=state.rooms.push(freshRoom(v.title))-1});break;
    case 'add':case 'edit':{
        const v=action==='edit'?room().quick[id]:active;
        editor('edit',action==='edit'?'Изменить ярлык':'Новый ярлык',[['title','Название',v.title],['uri','Адрес сайта',v.uri]],item=>{
            if(action==='edit')room().quick[id]=item;
            else room().quick.push(item);
        });break;
    }
    case 'shortcuts':shortcuts();break;
    case 'removeQuick':room().quick.splice(id,1);save();drawHome();shortcuts();break;
    case 'quick':navigate(room().quick[id].uri);break;
    case 'saveGroup':{
        const links=tabs.filter(t=>t.uri).map(link);
        editor('saveGroup','Новая группа',[['title','Название','']],v=>room().groups.push({title:v.title,links}));
        $('edit').insertAdjacentHTML('beforeend','<p>В группу войдут открытые страницы ('+links.length+').</p>');break;
    }
    case 'group':group(id);break;
    case 'append':room().groups[id].links.push(link(active));save();drawHome();group(id);break;
    case 'visitGroup':navigate(room().groups[+$('content').dataset.group].links[id].uri);break;
    case 'openGroup':{
        const links=room().groups[id].links;
        if(!links.length){toast('Откройте сайты и сохраните их в группе');break}
        const added=links.map(v=>make({...v,group:room().groups[id].title}));tabs.push(...added);focusTab(added[0]);break;
    }
    case 'removeGroup':room().groups.splice(id,1);drawHome();save();dismiss();break;
    case 'share':host('share',{tabId:active.id});dismiss();break;
    case 'bookmark':await bookmark();break;
    case 'favorites':case 'history':library(action);break;
    case 'delete':{
        const type=sheet,k=results[id].key;
        await write(type,s=>s.delete(k));if(sheet===type)await fill();break;
    }
    case 'visit':navigate(results[id].uri);break;
    case 'more':shown+=60;await fill();break;
    case 'clearAsk':show('clear','Очистить историю?','<p>История будет удалена. При включённой синхронизации это затронет и другие устройства. Закладки и вкладки сохранятся.</p><button class="primary danger" data-do="clear">Удалить историю</button>'+row('history','chevron-left','Отмена'));break;
    case 'clear':await write('history',s=>s.clear());library('history');break;
    }
}
window.receive=({message,args:a={}})=>{
    if(message==='accountResult'){cloud.receive(a);return}
    if(message==='pageText'){
        const request=pendingRead;
        if(!chat||!access||!request||request.token!==a.token||request.id!==a.tabId||request.uri!==a.uri||active.id!==a.tabId||active.uri!==a.uri)return;
        cancelRead();
        const text=String(a.text||'').trim().slice(0,12000);
        if(text){
            $('draft').value+=($('draft').value?'\n\n':'')+'Источник · '+domain(a.uri)+'\n'+text;
            $('draft').focus();
        }
        $('attach').textContent=text?'Добавлено':'Нет текста';
        setTimeout(()=>$('attach').textContent='В черновик',1600);
        display();return;
    }
    if(message==='systemBack')return back(true);
    if(message==='popup'){if(web(a.uri))openTab(web(a.uri));return}
    const t=[...tabs,...chats].find(t=>t.id===a.tabId);
    if(!t||!t.live)return;
    if(message==='preview')return cards.accept(t,a);
    if(message==='error'||message==='discard'){
        t.error=true;t.isLoading=false;
        if(message==='discard')t.live=false;
    }else if([2,5,6,11].includes(message)){
        if(message===5)t.error=false;
        t.isLoading=!!a.isLoading;t.canGoBack=!!a.canGoBack;t.canGoForward=!!a.canGoForward;
        if(t.id>0&&web(a.uri)&&!t.error){
            const uri=web(a.uri),title=String(a.title||domain(uri)).slice(0,350);
            if(t.uri!==uri)cards.forget(t);
            if(t.uri!==uri||t.title!==title){t.uri=uri;t.title=title;save()}
            if(message===6&&a.status>=200&&a.status<400)remember(t);
        }
    }
    if(t===current()||chat&&t===active)display();
};
for(const el of document.querySelectorAll('[data-icon]'))el.innerHTML=icons[el.dataset.icon];
document.addEventListener('click',e=>{
    if(e.target===$('shade'))return dismiss();
    const b=e.target.closest('button[data-do]');
    if(b&&cloud.action(b.dataset.do,Number(b.dataset.id)))return;
    if(b)act(b.dataset.do,Number(b.dataset.id)).catch(err=>{console.error(err);storageFailure()});
});
$('url').onfocus=()=>{$('url').value=active.uri;$('url').select()};
$('url').onblur=()=>{$('url').value=domain(active.uri)};
for(const [form,input] of [['urlbar','url'],['search','query']])$(form).onsubmit=e=>{
    e.preventDefault();const uri=address($(input).value);if(!uri){toast('Проверьте адрес сайта');return}
    $(input).blur();navigate(uri);
};
document.addEventListener('keydown',e=>{if(e.key==='Escape'){if(chat||sheet)back(true);else document.activeElement.blur()}});
document.addEventListener('keydown',e=>{
    if(!(e.ctrlKey||e.metaKey)||e.altKey||sheet||chat)return;
    const k=e.key.toLowerCase(),i=tabs.indexOf(active);
    if(k==='t'&&e.shiftKey&&closed.length)act('restore');
    else if(k==='t')openTab();
    else if(k==='w')closeTab(active);
    else if(k==='l')$(active.uri?'url':'query').focus();
    else if(k==='tab'||e.code==='BracketRight'||e.code==='BracketLeft'){
        const delta=e.code==='BracketLeft'||k==='tab'&&e.shiftKey?-1:1;
        focusTab(tabs[(i+tabs.length+delta)%tabs.length]);
    }else return;
    e.preventDefault();
});
document.addEventListener('visibilitychange',()=>{if(!document.hidden)paint()});
window.addEventListener('resize',()=>{place()});
window.visualViewport?.addEventListener('resize',()=>place());
if(window.ResizeObserver){const watcher=new ResizeObserver(()=>place());for(const id of ['page','chat'])watcher.observe($(id))}
paint();drawHome();cards.load(tabs);save();display();host('ready');

