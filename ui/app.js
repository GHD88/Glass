'use strict';

const $=id=>document.getElementById(id);
const $$=s=>Array.from(document.querySelectorAll(s));
const h=s=>String(s??'').replace(/[<>"'&]/g,c=>({'<':'&lt;','>':'&gt;','&':'&amp;','"':'&quot;',"'":'&#39;'}[c]));
const ico=name=>`<span class="ic ${name}">${icons[name]||icons.globe}</span>`;
const button=(act,icon,label,arg='',cl='')=>`<button title="${h(label)}" aria-label="${h(label)}" class="${cl}" data-act="${act}" data-arg="${arg}">${ico(icon)}</button>`;
const row=(act,icon,title,arg='',desc='',extra='')=>`<button class="row" data-act="${act}" data-arg="${arg}">${ico(icon)}<span>${h(title)}</span><small>${h(desc)}</small>${extra}</button>`;
const c=commands;
const themes={Violet:['#a458ff','Основная тема'],Ocean:['#439eff','Холодная тема'],Emerald:['#27d999','Зелёная тема'],Rose:['#ff58a6','Розовая тема'],Orange:['#ff852b','Янтарная тема']};
if(isDesktop)Object.assign(themes,{Lagoon:['#18d3da','Бирюзовая тема'],Ruby:['#ff475e','Рубиновая тема']});
const wallpaper=name=>'wall/'+name+(['Lagoon','Ruby'].includes(name)?'.svg':'.webp');
const defaults={surface:'frost',mode:'dark',day:'08:00',night:'20:00',live:false,liquid:true,name:'Violet',color:'#a458ff',trans:70,blur:80,radius:20,motion:true,searchTint:true,mono:false,bg:'Violet'};
const links={
    YouTube:['youtube','www.youtube.com'],Discord:['discord','discord.com/app'],Google:['google','www.google.com'],Notion:['notion','www.notion.so'],GitHub:['github','github.com'],Steam:['steam','store.steampowered.com'],Twitch:['twitch','www.twitch.tv'],'Epic Games':['epicgames','store.epicgames.com'],Gmail:['gmail','mail.google.com'],'Google Календарь':['googlecalendar','calendar.google.com'],'Google Диск':['googledrive','drive.google.com'],Amazon:['amazon','www.amazon.com'],Nike:['nike','www.nike.com'],AliExpress:['aliexpress','www.aliexpress.com']
};
const sites=(...names)=>names.map(title=>({title,uri:'https://'+links[title][1]+'/'}));
const initial={title:'Личное',quick:[],groups:[]};
const engines={Google:'https://www.google.com/search?q=',Яндекс:'https://ya.ru/search/?text=',DuckDuckGo:'https://duckduckgo.com/?q=',Bing:'https://www.bing.com/search?q='};
const pref=recoverSettings();
const space=()=>pref.spaces[pref.space],provider=()=>pref.ai;
const aiPages=new Map(),aiURL=id=>id===-1?'https://chatgpt.com/':'https://gemini.google.com/app';
const aiName=id=>id===-1?'ChatGPT':'Gemini',aiIcon=id=>id===-1?'openai':'gemini';
let expanded=false,toastTimer,themeEdit,modal='',draft='',frame,items=[],groupId=0,editId,editType,lastRects='',navAction;
function save(){
    try{const {notes,...settings}=pref;const data=JSON.stringify({...settings,schema:1});localStorage.setItem('glass.v1',data);try{localStorage.setItem('glass.good',data)}catch{}}
    catch{toast('Не удалось сохранить. Выберите фон меньшего размера.')}
}
function host(message,args={}){
    const packet={message,args};
    if(window.chrome?.webview)window.chrome.webview.postMessage(packet);
    else if(window.webkit?.messageHandlers?.glass)window.webkit.messageHandlers.glass.postMessage(packet);
    else if(window.GlassAndroid)window.GlassAndroid.postMessage(JSON.stringify(packet));
}
function receive({message,args}){
    if(message==='accountRestore'&&!incognito){glassLogin=args.login;glassOrigin=args.server;updateProfileButton();glassCloud.restore(args.key);return}
    if(message==='feedbackResult'){feedbackReply(args);return}
    if(message==='accountResult'){accountReply(args);return}
    if(isDesktop&&(dailyEvent(message,args)||surfaceEvent(message,args)))return;
    if(handleDesktopEvent(message,args))return;
    if(typeof message==='number')return navigationEvent(message,args);
    if(message==='shortcut'){keyOrigin=args.origin||0;act(args.action);keyOrigin=0}
    if(message==='contentFocus'&&isDesktop){closeFlyout(false);selectLeaf(args.tabId)}
    if(message==='popup'){createNewTab(true,args.uri);if($('left').hidden)closeAI()}
    if(message==='error')toast(args.detail);
    if(message==='resize'){
        $('edges').hidden=args.max;
        const win=$('win').querySelector('[data-act=maximize]');
        const state=args.max?'restore':'square';
        if(win.dataset.i!==state){
            win.dataset.i=state;
            win.title=args.max?'Восстановить':'Развернуть';
            win.setAttribute('aria-label',win.title);
            win.innerHTML=args.max?'<span class="ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"><path d="M8 8V4h12v12h-4"/><rect x="4" y="8" width="12" height="12" rx="1"/></svg></span>':ico('square');
        }
        document.body.style.setProperty('--dockInset',(args.bottom||0)/devicePixelRatio+'px');
        position();
    }
    if(message==='systemBack'){
        if(modal)dismiss();
        else if(!$('side').hidden)closeAI();
        else if(!active().home)act('back');
        else if(tabs.size>1)closeTab(activeTabId);
        else host(14);
    }
}
window.chrome?.webview?.addEventListener('message',e=>receive(e.data));
window.receive=receive;
function position(){
    cancelAnimationFrame(frame);
    frame=requestAnimationFrame(()=>{
        const rects=[];
        const r=(el,id)=>{
            const node=$(el);if(!node)return;const b=node.getBoundingClientRect(),d=devicePixelRatio,px=x=>Math.round(x*d);
            if(b.width<=0||b.height<=0)return;
            const rect={id,x:px(b.x),y:px(b.y),w:px(b.right)-px(b.x),h:px(b.bottom)-px(b.y)};
            if(el==='side'||el==='library')rect.pagesOnly=true;
            if(el==='dialog'||el==='sideMenu'||rect.pagesOnly)rect.diameter=px(2*parseFloat(getComputedStyle(node).borderTopLeftRadius));
            rects.push(rect);
        };
        const dual=isDesktop&&showDuo();
        if(isDesktop)syncPeer(dual);
        if(isDesktop){r('googleVerify',0);r('googleCheckBody',-3);r('library',0);r('side',0);r('outgoingPopup',0)}
        if(isDesktop&&(dragTab?.edge||dragTab?.direct))r('edgePreview',0);
        else if(isDesktop&&!modal&&!libraryType&&$('videoOffer')&&!$('videoOffer').hidden)r('videoOffer',0);
        if(!modal||isFlyout()){if(isFlyout()){r('dialog',0);r('sideMenu',0)} else if(isDesktop&&!$('addressMatches').hidden)r('addressMatches',0);if(dual)pair.forEach((id,i)=>r('view'+i,id));else if(!active()?.failure)r('page',activeTabId);r('chat',paired?-1:provider());if(paired)r('chat2',-2)}
        const escape=isDesktop&&(focusMode||!$('side').hidden||libraryType!==''||!!modal);
        const keep=isDesktop?(dual?pair:[activeTabId]):[];
        const shape=JSON.stringify([rects,escape,keep]);
        if(shape!==lastRects){host('layout',{rects,escape,keep});lastRects=shape}
    });
}
function web(uri){try{let u=new URL(uri);return /^https?:$/.test(u.protocol)&&!u.username&&!u.password}catch{return false}}
function domain(uri){try{return new URL(uri).hostname.replace(/^www\./,'')}catch{return ''}}
function compactUrl(uri){
    try{
        const u=new URL(uri);
        if(u.protocol!=='https:'||u.username||u.password)return uri;
        return u.host+(u.pathname==='/'?'':u.pathname)+u.search+u.hash;
    }catch{return uri}
}
function address(text,search=true){
    text=text.trim();
    if(!text)return '';
    if(!/\s/.test(text)){
        if(web(text))return new URL(text).href;
        const u=(/^(localhost|127\.0\.0\.1|\[::1\])[:/]/i.test(text+'/')?'http://':'https://')+text;
        if(web(u)&&(/^localhost$/.test(domain(u))||domain(u).includes('.')||domain(u).startsWith('[')))return new URL(u).href;
    }
    return search?engines[pref.engine]+encodeURIComponent(text):'';
}
function toast(text){
    clearTimeout(toastTimer);
    $('toast').textContent=text;$('toast').hidden=false;
    toastTimer=setTimeout(()=>$('toast').hidden=true,3200);
}
function apply(t){
    if(isDesktop&&incognito)t={...t,color:'#aeb4c2',mode:'dark',live:false};
    if(isDesktop)document.body.dataset.surface=t.surface||'frost';
    if(isDesktop&&document.body.dataset.theme!==t.name)host('themeIcon',{name:t.name});
    document.body.dataset.theme=t.name;
    if(isDesktop){
        const tint=t.searchTint===false?'':t.color;
        document.body.classList.toggle('plainSearch',!tint);
        if(apply.lastTint!==tint){apply.lastTint=tint;host('searchTint',{color:tint})}
    }
    const st=document.documentElement.style;
    for(const [k,v] of Object.entries({accent:t.color,alpha:1-t.trans/100,blur:t.blur*.32+'px',radius:t.radius+'px',wall:t.image?`url("${t.image}")`:`url(${wallpaper(t.bg)})`}))st.setProperty('--'+k,v);
    document.body.classList.toggle('customWall',!!t.image);
    document.body.classList.toggle('mono',t.mono);
    document.body.classList.toggle('still',!t.motion);
    if(isDesktop)paintAppearance(t);
}
function site(l){
    const key=Object.keys(links).find(k=>domain(l.uri)===domain('https://'+links[k][1]));
    if(!key)return `<span class="logo generic">${h(Array.from(l.title)[0]?.toUpperCase())}</span>`;
    const n=links[key][0];
    const special={
        gmail:`<svg viewBox="0 0 32 24"><path fill="#4285f4" d="M0 5h6v19H2q-2 0-2-2Z"/><path fill="#34a853" d="M26 5h6v17q0 2-2 2h-4Z"/><path fill="#ea4335" d="M0 3Q0-2 5 1L16 9 27 1Q32-2 32 3v5L16 19 0 8Z"/><path fill="#fbbc04" d="M26 2Q32-2 32 3v5l-6 4Z"/></svg>`,
        googlecalendar:'<b class="calendar">31</b>',amazon:'<b class="amazonText">amazon</b>',aliexpress:'<b class="ali">Ali</b>'
    };
    return `<span class="logo b-${n}">${special[n]||ico(n)}</span>`;
}
function drawHome(){
    if(isDesktop)roomLook();
    if(isDesktop)renderWidgets();
    $('space').innerHTML=`<i></i><span>${h(space().title)}</span>${ico('chevron-down')}`;
    $('quick').innerHTML=space().quick.map((l,i)=>`<button class="quick" title="${h(l.title)} · Правой кнопкой для изменения" data-act="quick" data-arg="${i}"><span class="tile glass">${site(l)}</span><span>${h(l.title)}</span></button>`).join('')+`<button data-act="addLink" class="quick"><span class="tile glass">${ico('plus')}</span><span>Добавить</span></button>`;
    $('cards').innerHTML=space().groups.slice(0,3).map((g,i)=>`<article class="card glass">
    <button data-act="group" data-arg="${i}" class="cardHead">${ico(g.icon)}<b>${h(g.title)}</b><small>${g.links.length}</small>${ico('chevron-right')}</button>
    <div class="previews">${g.links.slice(0,g.links.length>4?3:4).map((l,j)=>`<button class="preview" aria-label="${h(l.title)}" title="${h(l.title)}" data-act="preview" data-arg="${i}-${j}">${site(l)}</button>`).join('')}${g.links.length>4?`<button data-act="group" data-arg="${i}" class="more" aria-label="Ещё ${g.links.length-3} сайта">+${g.links.length-3}</button>`:''}${!g.links.length?row('addTo','plus','Добавить',i):''}</div></article>`).join('')+(space().groups.length?'':row('addGroup','plus','Добавить группу'));
}
let sessionTimer;
function drawTabs(){
    renderStrip();
    if(isDesktop&&!restoring){
        clearTimeout(sessionTimer);
        if(active()?.isLoading)sessionTimer=setTimeout(saveSession,180);
        else saveSession();
    }
}
function updateStar(){$('address').querySelector('button').innerHTML=ico('bookmark');$('address').classList.toggle('marked',active().isFavorite)}
function updateNavigationUI(){
    const t=active();
    if(isDesktop)renderFailure(t);
    $('page').hidden=t.home;
    $('bar').hidden=!isDesktop&&t.home;
    if(isDesktop)updateToolbar(t);
    $('home').hidden=!t.home;
    if(document.activeElement!==$('url'))$('url').value=t.home?'':compactUrl(t.pending||t.uri);
    const https=(t.pending||t.uri).startsWith('https:');
    $('protocol').innerHTML=ico(https?'lock-keyhole':'lock-keyhole-open');
    $('protocol').title=https?'Адрес HTTPS':'Адрес HTTP';
    if(t.home){$('protocol').innerHTML=ico('search');$('protocol').title='Поиск или адрес'}
    $('bar').querySelector('[data-act=reload]').innerHTML=ico(t.isLoading?'x':'refresh-cw');
    $$('[data-act=back]').forEach(b=>b.disabled=t.home?!t.uri:false);
    $$('[data-act=forward]').forEach(b=>b.disabled=t.home?!t.uri:!t.canGoForward);
    if(isDesktop)syncWorkspace(t);
    updateStar();railLayout();position();
}
function bookmark(){
    const t=active(),id=activeTabId;
    if(t.home)return listSaved('favorites');
    const uri=t.uri,adding=!t.isFavorite;
    const changed=()=>{
        for(const tab of tabs.values())if(tab.uri===uri)tab.isFavorite=adding;
        updateStar();
        if(isDesktop){
            if(!adding)removeMarkPlacement(uri);
            refreshBookmarks();
            if(libraryType==='favorites')library('favorites');
        }
        toast(adding?'Закладка добавлена':'Закладка удалена');
    };
    if(t.isFavorite)removeFavorite(t.uri,changed);else addFavorite(favoriteFromTab(id),changed);
}
function showDomain(){
    if(isDesktop)$('hostName').textContent=domain(aiPages.get(provider())||aiURL(provider()));
    if(paired){
        const info=[-1,-2].map(n=>domain(aiPages.get(n)||aiURL(n))).join('   ·   ');
        $('domain').textContent=info;$('domain').title=info;return;
    }
    $('domain').textContent=domain(aiPages.get(provider())||aiURL(provider()));
    $('domain').title=aiPages.get(provider())||aiURL(provider());
}
function openAI(id=provider(),question=''){
    if(isDesktop)return assistantView('chat',id);
    dismiss();
    pref.ai=id;save();
    paired=false;
    if(question)draft=question;
    if(!aiPages.has(id)){aiPages.set(id,aiURL(id));host(10,{tabId:id,uri:aiURL(id)})}
    $('side').hidden=false;
    $('side').classList.toggle('loading',document.body.dataset['loading'+Math.abs(id)]==='1');
    $('providers').innerHTML=[-1,-2].map(n=>`<button data-act="provider" class="${n===id?'selected':''}" data-arg="${n}">${ico(aiIcon(n))}${aiName(n)}</button>`).join('');
    $('draft').hidden=!draft;
    $('draft').querySelector('span').textContent=draft;
    $('draft').title='Редактировать черновик';
    showDomain();pane();
}
function pane(){
    if(isDesktop)return fitWorkspace();
    if(innerWidth<760&&paired){paired=false;showDomain()}
    $('side').classList.toggle('paired',paired);
    $('chat2').hidden=!paired;
    $('pairLabel').textContent=paired?'Один чат':'Оба чата';
    const wide=!$('side').hidden&&(paired||expanded||innerWidth<880);
    $('left').hidden=wide;
    $('main').classList.toggle('wide',wide);
    $('side').querySelector('[data-act=expandAI]').innerHTML=ico(expanded?'minimize-2':'maximize-2');
    railLayout();position();
}
function closeAI(){if(isDesktop)return hideAssistant();$('side').hidden=true;expanded=false;paired=false;pane()}
function dismiss(){
    if(isDesktop&&modal)exitPopup();
    closeBranch();
    if(isDesktop&&modal==='article')leaveArticle();
    if(isDesktop&&modal==='shelf')host('shelfDrop',{on:false});
    if(isDesktop&&modal==='themes')document.querySelector('[data-act=themeDrawer]')?.focus();
    if(isDesktop)clearMatches();
    if(themeEdit&&!$('config')?.contains($('wallfile'))){themeEdit=null;apply(pref.theme)}
    $('overlay').classList.remove('floating');
    $('overlay').hidden=true;
    $('dialog').innerHTML='';modal='';position();
}
function dialog(type,title,icon,body,back='dismiss'){
    closeBranch();
    if(isDesktop&&modal==='shelf'&&type!=='shelf')host('shelfDrop',{on:false});
    if(isDesktop&&embedded(type,title,body))return;
    hidePeek();modal=type;
    $('overlay').hidden=false;
    $('dialog').className='glass '+type;
    $('dialog').innerHTML=`<div class="dialogHead">${back!=='dismiss'?button(back,'chevron-left','Назад'):ico(icon)}<strong id="modalName">${h(title)}</strong>${button('dismiss','x','Закрыть')}</div><div class="content">${body}</div>`;
    $('dialog').setAttribute('aria-modal',String(!isFlyout()));
    if(isFlyout()){$('overlay').classList.add('floating');anchorFlyout()}
    if(isDesktop)enterPopup();
    $('dialog').scrollTop=0;host('focus');position();
    $('dialog').querySelector('input[type=text]')?.focus();
}
function listSaved(type){
    if(isDesktop)return library(type);
    const fav=type==='favorites';
    dialog(type,fav?'Закладки':'История',fav?'bookmark':'history',`<input type="text" placeholder="Найти по названию или адресу" id="filter"><div id="items"></div>${fav?'':'<button data-act="clearHistory" class="muted">Очистить историю</button>'}`);
    if(fav&&isDesktop&&!incognito)$('filter').insertAdjacentHTML('beforebegin',importButtons());
    const update=records=>{
        if(modal!==type)return;
        items=records;
        const show=()=>{
            const term=$('filter').value.toLowerCase();
            $('items').innerHTML=items.map((l,i)=>(l.title+l.uri).toLowerCase().includes(term)?linkRow(l,i,'removeSaved'):'').join('')||'<p>Здесь пока пусто</p>';
        };
        $('filter').oninput=show;show();
    };
    if(fav)getFavoritesAsJson(a=>update(a.reverse()));else getHistoryItems(0,1500,a=>update(a.map(v=>({...v.item,id:v.id}))));
}
function linkRow(l,i,remove='removeLink'){
    return `<div class="line"><button class="row" data-act="openLink" data-arg="${i}">${site(l)}<span>${h(l.title)}<small>${h(domain(l.uri))} ${l.timestamp?' · '+new Date(l.timestamp).toLocaleString('ru-RU'):''}</small></span></button>${remove==='removeLink'?button('editLink','pencil','Изменить',i):''}${button(remove,'x','Удалить',i)}</div>`;
}
function groups(){
    dialog('groups','Группы вкладок','folder-open',space().groups.map((g,i)=>row('group',g.icon,g.title,i,g.links.length,ico('chevron-right'))).join('')+row('addGroup','folder-plus','Новая группа'));
}
function group(i){
    groupId=i;
    const g=space().groups[i];items=g.links;
    dialog('group',g.title,g.icon,`<div class="line">${button('rename','pencil','Переименовать')}${button('removeGroup','trash-2','Удалить группу')}<div class="grow"></div>${items.length?`<button class="primary" data-act="openAll">Открыть все (${items.length})</button>`:''}</div>`+items.map((l,i)=>linkRow(l,i)).join('')+row('addTo','plus','Добавить сайт',i)+(!active().home?row('addCurrent','list-plus','Добавить текущую вкладку') : ''),'groups');
}
function quickList(){
    items=space().quick;
    dialog('quickList','Быстрый доступ','layout-grid',items.map((l,i)=>linkRow(l,i)).join('')+row('addLink','plus','Добавить сайт'),'menu');
}
function edit(type,i=-1){
    editType=type;editId=i;
    const value=(type==='site'?items[i]:type==='group'?space().groups[i]:pref.spaces[i])||{};
    dialog('edit',({site:'Сайт',group:'Группа вкладок',space:'Пространство'})[type],'pencil',`<form id="editForm"><label>Название<input name="title" type="text" autocomplete="off" maxlength="70" required value="${h(value.title)}"></label>${type==='site'?`<label>Адрес<input name="uri" type="text" placeholder="example.com" autocomplete="off" required value="${h(value.uri)}"></label>`:''}${type==='space'&&isDesktop?'<label>Цвет пространства<input type="color" name="roomColor" value="'+h(value.color||pref.theme.color)+'"></label>':''}<button type="submit" class="primary">Сохранить</button></form>`);
    $('editForm').onsubmit=e=>{
        e.preventDefault();
        let data=Object.fromEntries(new FormData(e.target)),title=data.title.trim();
        if(!title)return toast('Введите название');
        if(type==='site'){
            const uri=address(data.uri,false);
            if(!uri)return toast('Введите адрес сайта HTTP или HTTPS');
            items[i<0?items.length:i]={title,uri};
        }else if(type==='group'){
            if(i<0){groupId=space().groups.length;space().groups.push({title,icon:'folder',links:[]})}
            else space().groups[i].title=title;
        }else{
            if(isDesktop&&i<0){pref.spaces.push({title,quick:[],groups:[],color:data.roomColor});switchRoom(pref.spaces.length-1);return}
            if(isDesktop)pref.spaces[i].color=data.roomColor;
            if(i<0){pref.space=pref.spaces.length;pref.spaces.push({title,quick:[],groups:[]})}
            else pref.spaces[i].title=title;
        }
        changed();
        if(type==='group'||(type==='site'&&items!==space().quick))group(groupId);
    };
}
function changed(){save();drawHome();dismiss()}
function confirmAction(title,text,callback){
    dialog('confirmation',title,'info',`<p>${h(text)}</p><div class="line"><button class="primary" data-act="confirm">Удалить</button><button class="secondary" data-act="dismiss">Отмена</button></div>`);
    navAction=callback;
}

function showThemes(){
    themeEdit={...defaults,...pref.theme};
    const t=themeEdit;
    const setting=(icon,label,control)=>`<label class="setting">${ico(icon)}<span>${label}</span>${control}</label>`;
    const range=(key,max=100,suffix='%')=>`<input type="range" min="0" max="${max}" data-key="${key}" value="${t[key]}"><small data-value="${key}">${t[key]+suffix}</small>`;
    dialog('themes','Темы','sparkles',`${isDesktop&&!active().config?'':'<h3>Темы</h3>'}<div class="presets">${Object.entries(themes).map(([name,[color,desc]])=>`<button data-act="preset" data-arg="${name}" style="--preset:${color}"><div style="background-image:url(${wallpaper(name)})">${ico('check')}</div><b>${name}</b><small>${desc}</small></button>`).join('')}</div>
    ${isDesktop?appearanceControls(t):''}<h3>Оформление</h3>
    <div class="settings">
    ${isDesktop?setting('search','Цвет темы в поиске',`<input type="checkbox" data-key="searchTint" ${t.searchTint!==false?'checked':''}>`):''}
    ${setting('palette','Цвет свечения',`<input type="color" data-key="color" value="${t.color}">`)}
    ${setting('panels-top-left','Прозрачность панелей',range('trans',95))}
    ${setting('sun','Интенсивность размытия',range('blur'))}
    ${setting('image','Фон',`<select data-key="bg">${Object.keys(themes).map(name=>`<option ${t.bg===name?'selected':''}>${name}</option>`).join('')}${t.image?'<option selected value="user">Мой фон</option>':''}</select><input id="wallfile" type="file" accept="image/png,image/jpeg,image/webp" hidden>${button('wallfile','images','Выбрать свой фон')}`)}
    ${setting('square-round-corner','Скругление карточек',range('radius',32,'px'))}
    ${setting('paintbrush','Стиль иконок',`<select data-key="mono"><option value="false">Цветные</option><option value="true" ${t.mono?'selected':''}>Монохром</option></select>`)}
    ${setting('zap','Анимации',`<input type="checkbox" data-key="motion" ${t.motion?'checked':''}>`)}
    </div><div class="line actions">${button('resetTheme','rotate-ccw','Сбросить')}<button class="primary" data-act="apply">${ico('check')}Применить</button></div>`);
    if(isDesktop){
        const panel=active().config?$('config'):$('dialog');
        panel.querySelector('[data-act=apply]').remove();
        panel.querySelector('.presets').insertAdjacentHTML('beforeend','<button type="button" class="customPreset" data-act="wallfile" title="Выбрать изображение с компьютера"><div>'+ico('images')+'</div><b>Свой фон</b><small>Выбрать файл</small></button>');
        panel.querySelector('[data-act=resetTheme]').append('Сбросить оформление');
        if(!active().config){
            const content=panel.querySelector('.content');
            const more=document.createElement('details');
            more.innerHTML='<summary>Тонкая настройка'+ico('chevron-down')+'</summary>';
            const grid=content.querySelector('.presets');
            while(grid.nextSibling)more.append(grid.nextSibling);
            grid.after(more);
            content.insertAdjacentHTML('beforeend',row('configPage','house','Настроить главную','Главная')+row('configPage','settings','Все настройки','Внешний вид'));
        }
    }
    $$('[data-key]').forEach(el=>el.oninput=()=>{
        let k=el.dataset.key;
        t[k]=el.type==='range'?+el.value:k==='mono'?el.value==='true':el.type==='checkbox'?el.checked:el.value;
        if((k==='day'||k==='night')&&!el.value){t[k]=defaults[k];el.value=t[k]}
        if(k==='bg'){delete t.image;el.querySelector('[value=user]')?.remove()}
        previewTheme();
    });
    $('wallfile').onchange=()=>{
        const f=$('wallfile').files[0];
        if(!f)return;
        if(f.size>2600000||!['image/jpeg','image/webp','image/png'].includes(f.type))return toast('Выберите PNG, JPG или WebP до 2,6 МБ');
        const reader=new FileReader();
        reader.onload=()=>{if(themeEdit!==t)return;t.image=reader.result;t.bg='user';const sel=document.querySelector('[data-key=bg]');if(!sel.querySelector('[value=user]'))sel.add(new Option('Мой фон','user'));previewTheme()};
        reader.readAsDataURL(f);
    };
    previewTheme();
}
function previewTheme(){
    const t=themeEdit;
    $$('[data-act=preset]').forEach(b=>b.classList.toggle('chosen',!t.image&&b.dataset.arg===t.name));
    const own=document.querySelector('.customPreset');
    if(own){
        own.classList.toggle('chosen',!!t.image);
        own.querySelector('div').style.backgroundImage=t.image?'var(--wall)':'';
    }
    $$('[data-key]').forEach(el=>{const key=el.dataset.key;if(el.type==='checkbox')el.checked=t[key]??true;else el.value=t[key]});
    $$('[data-value]').forEach(el=>el.textContent=t[el.dataset.value]+(el.dataset.value==='radius'?'px':'%'));
    apply(t);
    if(isDesktop&&JSON.stringify(t)!==JSON.stringify(pref.theme)){pref.theme={...t};save()}
}
function act(action,arg=''){
    const n=Number(arg),id=activeTabId,t=active(),ids=isDesktop?roomTabs().map(([i])=>i):[...tabs.keys()];
    const command=(cmd,tabId=id)=>host(cmd,{tabId});
    if(isDesktop&&workspaceAction(action,arg))return;
    if(desktopAction(action,arg))return;
    switch(action){
    case 'new':dismiss();if($('left').hidden)closeAI();createNewTab();act('address');break;
    case 'close':closeTab(id);break;
    case 'closeOne':closeTab(n);if(modal==='tablist')act('tablist');break;
    case 'switch':switchToTab(n);if($('left').hidden)closeAI();break;
    case 'next':case 'previous':switchToTab(ids[(ids.indexOf(id)+ids.length+(action==='next'?1:-1))%ids.length]);break;
    case 'restore':restoreClosed();break;
    case 'home':delete t.failure;dismiss();if($('left').hidden)closeAI();t.home=true;drawTabs();updateNavigationUI();break;
    case 'reload':if(!t.home)command(t.isLoading?c.MG_CANCEL:c.MG_RELOAD);break;
    case 'back':case 'forward':
        if(t.home){if(t.uri){t.home=false;wakeTab(id);drawTabs();updateNavigationUI()}}
        else if(action==='back'&&!t.canGoBack)act('home');
        else command(action==='back'?c.MG_GO_BACK:c.MG_GO_FORWARD);
        break;
    case 'address':dismiss();if($('left').hidden)closeAI();host('focus');$(t.home?'query':'url').focus();$(t.home?'query':'url').select();break;
    case 'bookmark':bookmark();break;
    case 'favorites':case 'history':listSaved(action);break;
    case 'clearHistory':confirmAction('Очистить историю?',isDesktop&&glassCloud.historyOn()?'Удалить историю здесь и синхронизированные записи на других устройствах?':'История будет удалена с устройства. При следующем обмене удалятся и ранее синхронизированные записи.',()=>{if(isDesktop){delete pref.readingMarks;save()}clearHistory(()=>listSaved('history'))});break;
    case 'removeSaved':{
        const type=modal;
        if(type==='favorites')removeFavorite(items[n].uri,()=>{if(t.uri===items[n].uri)t.isFavorite=false;updateStar();listSaved(type)});
        else removeHistoryItem(items[n].id,()=>listSaved(type));break;
    }
    case 'tablist':dialog('tablist','Все вкладки','panels-top-left',[...tabs].map(([key,v])=>`<div class="line">${row('switch',v.home?'house':'globe',v.home?'Новая вкладка':v.title,key,key===id?'Текущая':'')}${button('closeOne','x','Закрыть',key)}</div>`).join('')+row('new','plus','Новая вкладка','','Ctrl+T')+(recentlyClosed.length?row('restore','rotate-ccw','Открыть закрытую вкладку','','Ctrl+Shift+T'):''));break;
    case 'glassAccount':if(isDesktop&&!incognito)accountPanel();break;
    case 'feedback':if(isDesktop)feedbackDialog();break;
    case 'spaces':dialog('spaces','Пространства','layers',(isDesktop&&!incognito?row('glassAccount','user-round',glassLogin||'Аккаунт Glass'):'')+pref.spaces.map((s,i)=>`<div class="line">${row('space','folder',s.title,i,i===pref.space?'Выбрано':'')}${button('renameSpace','pencil','Изменить',i)}${pref.spaces.length>1?button('removeSpace','trash-2','Удалить',i):''}</div>`).join('')+row('newSpace','plus','Создать пространство')+'<p>У каждого пространства свои ярлыки и группы. '+(isDesktop?'Вкладки разделены по пространствам.':'')+' История, закладки и входы на сайты общие.</p>');break;
    case 'space':pref.space=n;changed();break;
    case 'newSpace':edit('space');break;
    case 'renameSpace':edit('space',n);break;
    case 'removeSpace':confirmAction('Удалить пространство?',pref.spaces[n].title+' и все его ярлыки и группы будут удалены.',()=>{pref.spaces.splice(n,1);if(isDesktop){for(const t of tabs.values()){if(t.room===n)t.room=0;else if(t.room>n)t.room--}pref.space=0;switchRoom(0)}else{pref.space=0;changed()}});break;
    case 'quick':navigate(space().quick[n].uri);break;
    case 'preview':{const [i,j]=arg.split('-');navigate(space().groups[i].links[j].uri);if(isDesktop)active().group=space().groups[i];break}
    case 'groups':groups();break;
    case 'group':group(n);break;
    case 'openLink':navigate(items[n].uri);break;
    case 'openAll':items.forEach((v,i)=>{const key=createNewTab(i===0,v.uri);if(isDesktop)tabs.get(key).group=space().groups[groupId]});break;
    case 'addGroup':edit('group');break;
    case 'rename':edit('group',groupId);break;
    case 'removeGroup':confirmAction('Удалить группу?',space().groups[groupId].title+' и все ссылки этой группы будут удалены.',()=>{space().groups.splice(groupId,1);changed()});break;
    case 'addCurrent':items.push({title:t.title,uri:t.uri});changed();group(groupId);break;
    case 'addTo':groupId=n;items=space().groups[n].links;edit('site');break;
    case 'addLink':items=space().quick;edit('site');break;
    case 'quickList':quickList();break;
    case 'editLink':edit('site',n);break;
    case 'removeLink':items.splice(n,1);changed();if(items===space().quick)quickList();else group(groupId);break;
    case 'menu':dialog('menu','Меню','ellipsis',[
        ['new','plus','Новая вкладка','','Ctrl+T'],...(isDesktop?[['incognito','hat-glasses',incognito?'Обычный режим':'Инкогнито','','Ctrl+Shift+N'],['overview','layout-grid','Обзор вкладок','',tabs.size],['settings','settings','Настройки браузера']]:[['tablist','panels-top-left','Все вкладки','',tabs.size]]),
        ...(isDesktop?[['prompt','file-text-sparkles','Обсудить с ИИ','','Ctrl+Shift+S']]:[]),['providers','sparkles','Ассистент','',aiName(provider())],['themes','palette','Темы','',pref.theme.name],
        ['quickList','layout-grid','Быстрый доступ'],['groups','folder-open','Группы вкладок'],['favorites','bookmark','Закладки','','Ctrl+B'],['history','history','История','','Ctrl+H'],
        ...(!document.body.classList.contains('mobile')?[['downloads','download','Загрузки','','Ctrl+J']]:[]),
        ['engine','search','Поисковая система','',pref.engine],['about','info','О браузере']
    ].map(a=>row(...a)).join(''));break;
    case 'engine':dialog('engine','Поисковая система','search',Object.keys(engines).map(v=>row('chooseEngine','globe',v,v,v===pref.engine?'Выбрано':'')).join(''),'menu');break;
    case 'chooseEngine':pref.engine=arg;changed();break;
    case 'about':dialog('about',isDesktop?'GLASS 1.0':'GLASS 0.1','info','<p>Браузер на основе MicrosoftEdge/WebView2Browser. Лицензии компонентов включены в папку licenses.</p><p>Для ИИ используются сайты ChatGPT и Gemini. Доступность, вход и ограничения зависят от сервиса. Вы можете подготовить черновик с фрагментом страницы. Вы сами решаете, что отправить.</p>','menu');break;
    case 'themes':showThemes();break;
    case 'preset':Object.assign(themeEdit,{name:arg,color:themes[arg][0],bg:arg});delete themeEdit.image;document.querySelector('[data-key=bg] [value=user]')?.remove();previewTheme();break;
    case 'wallfile':$('wallfile').click();break;
    case 'resetTheme':delete themeEdit.image;Object.assign(themeEdit,defaults);previewTheme();break;
    case 'apply':pref.theme=themeEdit;themeEdit=null;changed();break;
    case 'providers':dialog('providers','Выберите ИИ','sparkles',[-1,-2].map(v=>row('provider',aiIcon(v),aiName(v),v,provider()===v?'Выбрано':'')).join('')+'<p>Откроется официальный сайт в боковой панели. У каждого сервиса свой чат.</p>');break;
    case 'provider':openAI(n,$('side').hidden&&t.home?$('query').value.trim():'');break;
    case 'ai':if($('side').hidden)openAI();else closeAI();break;
    case 'ask':openAI(provider(),$('query').value.trim());break;
    case 'expandAI':expanded=!expanded;pane();break;
    case 'hideAI':closeAI();break;
    case 'external':host('external',{tabId:provider()});break;
    case 'aiHome':host(1,{tabId:provider(),uri:aiURL(provider())});break;
    case 'aiReload':command(c.MG_RELOAD,provider());break;
    case 'clearDraft':draft='';$('draft').hidden=true;position();break;
    case 'copy':
        if(window.GlassAndroid||window.webkit?.messageHandlers?.glass){host('copy',{text:draft});toast('Вставьте вопрос в поле чата')}
        else navigator.clipboard.writeText(draft).then(()=>toast('Вставьте вопрос в поле чата'),()=>toast('Выделите и скопируйте вопрос'));break;
    case 'confirm':dismiss();navAction();break;
    case 'dismiss':dismiss();break;
    case 'downloads':dismiss();setTimeout(()=>command('downloads',t.home?0:id),80);break;
    case 'exit':host(14);break;
    case 'minimize':case 'maximize':host(action);break;
    }
}
function setup(){
    document.body.classList.toggle('mobile',!!(window.GlassAndroid||window.webkit?.messageHandlers?.glass));
    if(document.body.classList.contains('mobile'))$('query').placeholder='Поиск или вопрос ИИ';
    $$('[data-i]').forEach(el=>{el.innerHTML=ico(el.dataset.i);if(el.title)el.setAttribute('aria-label',el.title)});
    $('edges').innerHTML=['w','e','n','nw','ne','s','sw','se'].map((name,i)=>`<div class="${name}" data-edge="${i+1}"></div>`).join('');
    document.addEventListener('click',e=>{
        if(e.target===$('overlay'))return dismiss();
        if(ignoreClick){e.preventDefault();return}
        const b=e.target.closest('[data-act]');
        if(b)act(b.dataset.act,b.dataset.arg);
    });
    document.addEventListener('auxclick',e=>{
        if(e.button!==1)return;
        const b=e.target.closest('[data-act]');if(!b)return;
        if(b.dataset.act==='switch')closeTab(+b.dataset.arg);
        if(b.dataset.act==='quick')createNewTab(false,space().quick[+b.dataset.arg].uri);
    });
    document.addEventListener('contextmenu',e=>{
        const b=e.target.closest('[data-act=quick]');
        if(b){e.preventDefault();items=space().quick;edit('site',+b.dataset.arg)}
    });
    document.addEventListener('mousedown',e=>{
        if(e.button!==0)return;
        if(e.target.dataset.edge)host('size',{edge:+e.target.dataset.edge});
        if(e.target.id==='drag'||e.target.id==='strip')host(e.detail===2?'maximize':'drag');
    });
    document.addEventListener('keydown',e=>{
        if(e.key==='Escape'){
            if(isDesktop)return act('escape');
            if(modal)dismiss();
            else if(document.activeElement===$('url')){$('url').value=active().uri;$('url').blur()}
            else if(!$('side').hidden)closeAI();
        }
        if(e.key==='Enter'&&e.target===$('query')&&e.ctrlKey){e.preventDefault();act('ask')}
    });
    if(!isDesktop)$('tabs').onwheel=e=>{$('tabs').scrollLeft+=e.deltaY};
    for(const [form,input] of [['address','url'],['search','query']]){
        $(form).onsubmit=e=>{e.preventDefault();const uri=address($(input).value);if(uri){navigate(uri);$('query').value=''}else $(input).focus()};
    }
    $('url').onfocus=()=>{const t=active();if(!t?.config&&!t?.home)$('url').value=t?.pending||t?.uri||'';$('url').select()};
    $('url').onblur=()=>{$('url').value=active()?.config?'glass://settings':active()?.home?'':compactUrl(active()?.pending||active()?.uri||'')};
    window.addEventListener('resize',pane);
    const observer=new ResizeObserver(position);
    ['page','chat'].forEach(id=>observer.observe($(id)));
    if(isDesktop){initWorkspace();startPolish()}
    apply(pref.theme);drawHome();initDesktop();pane();
}
setup();
