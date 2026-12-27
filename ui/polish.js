'use strict';
function appearanceControls(t){
    const toggle=(key,name,icon)=>`<label class="setting">${ico(icon)}<span>${name}</span><input type="checkbox" data-key="${key}" ${t[key]?'checked':''}></label>`;
    return `${!incognito&&typeof glassArc!=='undefined'?glassArc.settings():''}<h3>Материал панелей</h3><div class="settings"><label class="setting">${ico('layers')}<span>Поверхность</span><select data-key="surface">${[['clear','Прозрачное стекло'],['frost','Матовое стекло'],['solid','Плотный фон']].map(([key,title])=>'<option value="'+key+'" '+((t.surface||'frost')===key?'selected':'')+'>'+title+'</option>').join('')}</select></label></div><h3>Режим оформления</h3><div class="settings">
        <label hidden><select data-key="mode">${['Тёмный','Светлый','По времени'].map((name,i)=>{
            const k=['dark','light','auto'][i];return `<option value="${k}" ${t.mode===k?'selected':''}>${name}</option>`
        }).join('')}</select></label>
        <div class="setting" id="schedule"><label>Светлый <input type="time" data-key="day" value="${h(t.day)}"></label><label>Тёмный <input type="time" data-key="night" value="${h(t.night)}"></label></div>
        ${toggle('live','Живые обои','image')}${toggle('liquid','Жидкое стекло','sparkles')}</div>`;
}
function daytime(t,now){
    if(t.mode!=='auto')return t.mode==='light';
    return t.day<t.night?now>=t.day&&now<t.night:now>=t.day||now<t.night;
}
let appearanceTimer;
function paintAppearance(t){
    if(typeof arcCustom!=="undefined")t=arcCustom.effectiveTheme(t);
    clearTimeout(appearanceTimer);
    if(t.mode==='auto')appearanceTimer=setTimeout(()=>paintAppearance(pref.theme),60000-Date.now()%60000);
    const time=new Date(),now=[time.getHours(),time.getMinutes()].map(n=>String(n).padStart(2,'0')).join(':');
    const light=(!isDesktop||!incognito)&&daytime(t,now);
    document.documentElement.classList.toggle('daylight',light);
    // Do not dim the light paper image to muddy grey. Match the bundled Clay
    // wallpaper to the effective theme (including scheduled light/dark mode).
    // Custom images and all other wallpaper choices remain untouched.
    const darkClay=!incognito&&!t.image&&t.bg==='Clay'&&!light;
    document.body.classList.toggle('darkClayWall',darkClay);
    if(!incognito&&!t.image)document.documentElement.style.setProperty('--wall','url('+wallpaperForMode(t.bg,light)+')');
    for(const button of document.querySelectorAll('.schemeBar button'))
        button.setAttribute('aria-pressed',String(t.mode===button.dataset.arg));
    for(const button of document.querySelectorAll('.presets [data-act=preset]')){
        button.firstElementChild.style.backgroundImage='url('+wallpaperForMode(button.dataset.arg,light)+')';
        button.setAttribute('aria-pressed',String(button.classList.contains('chosen')));
    }
    if(isDesktop){
        const appearance={accent:incognito?'#aeb4c2':t.color,light,theme:incognito?'Obsidian':t.name};
        const payload=JSON.stringify(appearance);
        if(paintAppearance.contextAppearance!==payload){paintAppearance.contextAppearance=payload;host('contextAppearance',appearance)}
    }
    document.body.classList.toggle('liquid',t.liquid!==false);
    document.body.classList.toggle('living',!!t.live&&!!t.motion);
    if($('schedule'))$('schedule').hidden=t.mode!=='auto';
}
function arrangeWidgets(){
    const area=$('widgets'),cards=[...area.children];
    if(cards.length!==2)return;
    const swap=()=>{
        area.prepend(area.lastElementChild);
        pref.timerFirst=!!area.firstElementChild.querySelector('#countdown');
        save();
    };
    if(pref.timerFirst)area.prepend(cards[1]);
    let moving;
    for(const card of cards){
        const grip=document.createElement('button');
        grip.type='button';grip.className='grip';grip.draggable=true;
        grip.title='Перетащить или поменять виджеты местами';
        grip.setAttribute('aria-label',grip.title);
        grip.innerHTML='<svg width="20" height="20" viewBox="0 0 20 20" fill="currentColor">'+[5,10,15].map(y=>`<circle cx="7" cy="${y}" r="1.5"/><circle cx="13" cy="${y}" r="1.5"/>`).join('')+'</svg>';
        grip.onclick=swap;
        grip.ondragstart=e=>{moving=card;e.dataTransfer.setData('text/plain','Glass widget');e.dataTransfer.effectAllowed='move';area.classList.add('sorting')};
        grip.ondragend=()=>{moving=null;area.classList.remove('sorting')};
        card.ondragover=e=>{if(moving&&moving!==card)e.preventDefault()};
        card.ondrop=e=>{if(moving&&moving!==card){e.preventDefault();swap()}grip.ondragend()};
        card.prepend(grip);
    }
}
let matchSource,matchItems=[],highlight=-1,matchGeneration=0,matchTimer,matchResults,matchHistory,matchBookmarks,matchCloseTimer;
function matchMotionAllowed(){
    return !document.body.classList.contains('still')&&!document.body.classList.contains('eco')&&
        !matchMedia('(prefers-reduced-motion: reduce)').matches;
}
function finishMatchClose(box){
    clearTimeout(matchCloseTimer);
    box.hidden=true;box.replaceChildren();box.classList.remove('match-closing','match-opening');
    position();
}
function clearMatches(){
    if(matchResults?.nativePending)host('cancelWebHints',{token:matchResults.token});
    hideGhost();
    ++matchGeneration;clearTimeout(matchTimer);matchResults=null;
    matchSource?.setAttribute('aria-expanded','false');
    matchSource?.removeAttribute('aria-activedescendant');
    matchSource=null;highlight=-1;matchItems=[];
    const box=$('addressMatches');
    if(!box||box.hidden)return;
    // Keep a fading visual only. It stops being a listbox and accepting input immediately.
    box.inert=true;box.setAttribute('aria-hidden','true');
    if(!matchMotionAllowed()){finishMatchClose(box);return}
    if(box.classList.contains('match-closing'))return;
    box.classList.remove('match-opening');box.classList.add('match-closing');
    clearTimeout(matchCloseTimer);
    matchCloseTimer=setTimeout(()=>{if(!matchSource&&box.classList.contains('match-closing'))finishMatchClose(box)},160);
}
function placeMatches(){
    if(!matchSource||$('addressMatches').hidden)return;
    const rect=matchSource.form.getBoundingClientRect(),width=Math.min(innerWidth-16,Math.max(345,rect.width));
    const box=$('addressMatches'),above=innerHeight-rect.bottom<165&&rect.top>innerHeight-rect.bottom;
    Object.assign(box.style,{left:Math.max(8,Math.min(innerWidth-width-8,rect.left))+'px',width:width+'px',
        maxHeight:Math.max(70,(above?rect.top:innerHeight-rect.bottom)-18)+'px',
        top:above?'auto':rect.bottom+6+'px',bottom:above?innerHeight-rect.top+6+'px':'auto'});
    position();
}
function chooseMatch(i){
    const item=matchItems[i],input=matchSource;
    if(!item||!matchResults||!currentMatches(matchResults)||input!==matchResults.input)return;
    if(item.id&&tabs.has(item.id)){
        clearMatches();input.blur();act('switch',item.id);
    }else{
        navigate(item.uri);
        if(item.searchCommit||item.localSearch)submittedSearch(item.title,item.uri);
    }
    if(input===$('query'))input.value='';
}
function publicHintText(input,text,typed){
    return typed&&text.length<=64&&/^[\p{L}\p{M}]+(?: +[\p{L}\p{M}]+)*$/u.test(text)&&
        !/^(?:https?|www|localhost|file|ftp|glass|mailto)(?: +|$)/i.test(text)&&
        !/^(?:password|passwd|passphrase|api +key|secret +key|access +token|пароль|пин +код|код +доступа|секретный +ключ)(?: +|$)/iu.test(text)&&
        (input===$('query')||!address(text,false));
}
// This is permission to send typed, eligible prefixes, not a source
// selector. Once granted, network suggestions are always automatic in
// ordinary mode. Existing false and unset permissions remain local.
function setNetworkHintsConsent(allowed){
    if(incognito||typeof allowed!=='boolean')return false;
    clearMatches();hintCache.clear();pref.networkHints=allowed;save();
    return true;
}
function networkHintsStatus(){
    return pref.networkHints===true?'Включены автоматически':pref.networkHints===false?'Согласие не дано':'Ожидают разрешения';
}
function networkHintsDisclosure(){
    return 'Glass передаёт выбранной поисковой системе набираемые слова до Enter, чтобы получать подсказки. Вставленный текст, адреса и ввод в инкогнито не отправляются. Согласие можно отозвать в настройках приватности.';
}
// Bounded in-memory cache only. Never persist search prefixes, share them across
// providers, or consult cached remote items without live consent and eligibility.
const hintCache=new Map(),hintCacheLimit=120,hintCacheTTL=120000;
function hintsKey(state){return state.engine+':'+state.raw.normalize('NFC').toLowerCase()}
function cachedHints(state){
    if(incognito||pref.networkHints!==true||!state.hintsEligible)return null;
    const key=hintsKey(state),entry=hintCache.get(key);
    if(!entry)return null;
    hintCache.delete(key);
    if(Date.now()-entry.at>=hintCacheTTL)return null;
    hintCache.set(key,entry);
    return entry.terms;
}
function storeHints(state,terms){
    if(incognito||pref.networkHints!==true||!state.hintsEligible)return;
    const key=hintsKey(state);
    hintCache.delete(key);hintCache.set(key,{at:Date.now(),terms:terms.slice(0,5)});
    while(hintCache.size>hintCacheLimit)hintCache.delete(hintCache.keys().next().value);
}
function scheduleHints(state){
    if(incognito||pref.networkHints!==true||!state.hintsEligible)return;
    const cached=cachedHints(state);
    if(cached!==null){applyHints(state,cached);return}
    clearTimeout(matchTimer);
    matchTimer=setTimeout(()=>{
        if(matchResults===state&&state.token===matchGeneration&&pref.networkHints===true&&
            state.engine===pref.engine&&document.activeElement===state.input&&state.input.value.trim()===state.raw&&!modal)
            {state.nativePending=true;host('webHints',{text:state.raw,token:state.token,engine:state.engine});}
    },175);
}
function historyMatches(text,uri){
    // Avoid parsing arbitrary history URLs for a non-VK prefix.
    if(!['вк','вконтакте','vk','vkontakte'].some(alias=>alias.startsWith(text)))return false;
    try{
        const url=new URL(uri);
        return (url.protocol==='https:'||url.protocol==='http:')&&!url.username&&!url.password&&!url.port&&
            ['vk.com','www.vk.com','m.vk.com'].includes(url.hostname);
    }catch{return false}
}
function addressHistory(){
    if(!matchHistory)matchHistory=database.then(db=>new Promise((resolve,reject)=>{
        const tx=db.transaction('history','readonly');
        const req=tx.objectStore('history').index('timestamp').openCursor(null,'prev'),results=[];
        req.onerror=reject;tx.onabort=reject;
        req.onsuccess=()=>{const cursor=req.result;if(!cursor||results.length>=240)return resolve(results);results.push(cursor.value);cursor.continue()};
    })).catch(()=>[]);
    return matchHistory;
}
function resetMatchHistory(){matchHistory=null}
function addressBookmarks(){
    if(bookmarkLinks.length)return Promise.resolve(bookmarkLinks);
    if(!matchBookmarks)matchBookmarks=database.then(db=>new Promise((resolve,reject)=>{
        const tx=db.transaction('favorites','readonly'),req=tx.objectStore('favorites').getAll(null,2000);
        req.onsuccess=()=>resolve(req.result);req.onerror=reject;tx.onabort=reject;
    })).catch(()=>[]);
    return matchBookmarks;
}
function currentMatches(state){
    return matchResults===state&&state.token===matchGeneration&&!modal&&
        document.activeElement===state.input&&state.engine===pref.engine&&state.input.value.trim()===state.raw;
}
async function scanMatches(state,rows,visit){
    if(!rows.length||!currentMatches(state))return;
    const time=()=>typeof performance==='undefined'?Date.now():performance.now();
    const yieldInput=()=>new Promise(ok=>setTimeout(ok,0));
    // Large caches must not consume the input event which can be followed by Enter.
    if(rows.length>=128)await yieldInput();
    let slice=time();
    for(let i=0;i<rows.length;i++){
        if((i&31)===0){
            if(!currentMatches(state))return;
            if(time()-slice>=3){
                await yieldInput();
                if(!currentMatches(state))return;
                slice=time();
            }
        }
        visit(rows[i]);
    }
    refreshMatches(state);
}
function matchKey(item){
    return item?.uri?'uri:'+item.uri:null;
}
function historySuggestion(item){
    return !!item.localSearch||item.label==='Посещённое';
}
function orderedMatches(state,selectedKey){
    const rank=(a,b)=>b.score-a.score;
    const ordinary=[],history=[];
    let selected;
    // Maintain bounded top-six lists, rather than sorting the entire history
    // and bookmark caches on every keystroke.
    for(const item of state.locals){
        if(matchKey(item)===selectedKey)selected=item;
        const group=historySuggestion(item)?history:ordinary;
        const ahead=group.findIndex(other=>rank(item,other)<0);
        if(ahead>=0)group.splice(ahead,0,item);
        else if(group.length<6)group.push(item);
        if(group.length>6)group.pop();
    }
    // Reserve room for up to three real matched visits/searches, even if a
    // large collection of saved/open tabs arrives before history reads finish.
    const top=ordinary.slice(0,6-Math.min(3,history.length));
    const bottom=history.slice(0,6-top.length);
    // Keep an explicitly selected URI stable across asynchronously added rows.
    if(selected&&!top.includes(selected)&&!bottom.includes(selected)){
        const group=historySuggestion(selected)?bottom:top,other=group===bottom?top:bottom;
        if(group.length)group[group.length-1]=selected;
        else{other.pop();group.push(selected)}
        group.sort(rank);
    }
    const locals=[...top,...bottom],localUris=new Set(locals.map(x=>x.uri));
    const hints=state.hints.filter(x=>!localUris.has(x.uri)&&x.uri!==state.search?.uri).slice(0,4);
    return [...(state.search&&!localUris.has(state.search.uri)?[state.search]:[]),...hints,...locals];
}
function refreshMatches(state){
    if(!currentMatches(state))return;
    const list=orderedMatches(state,matchSource===state.input?matchKey(matchItems[highlight]):null);
    if(list.length)drawMatches(state.input,list);
    updateGhost();
}
function receiveHints(a){
    const state=matchResults;
    if(!state||pref.networkHints!==true||incognito||!state.hintsEligible||!currentMatches(state)||
        a.token!==state.token||a.engine!==state.engine||a.text!==state.raw||!Array.isArray(a.items))return;
    state.nativePending=false;
    const seen=new Set();
    const terms=a.items.filter(title=>typeof title==='string'&&title.length<=160&&
        !/[\p{Cc}\p{Cf}\u2028\u2029]/u.test(title)).map(title=>title.trim())
        .filter(title=>title&&!seen.has(title)&&seen.add(title))
        .slice(0,5);
    storeHints(state,terms);applyHints(state,terms);
}
function applyHints(state,terms){
    if(!currentMatches(state)||incognito||pref.networkHints!==true||!state.hintsEligible)return;
    state.hints=terms.map(title=>({title,uri:engines[state.engine]+encodeURIComponent(title),label:'Из сети · '+state.engine,icon:'search',searchCommit:true}));
    refreshMatches(state);updateGhost(); 
}
// Inline completion is only a passive visual. Never mutate the actual input
// value until a deliberate Tab / Right-arrow at its end accepts the suffix.
let ghostCandidate='',ghostMeasure=null;
function hideGhost(){
    ghostCandidate='';const ghost=$('addressGhost');if(ghost){ghost.hidden=true;ghost.textContent=''}
}
function updateGhost(){
    hideGhost();
    const state=matchResults,input=state?.input,ghost=$('addressGhost');
    if(!ghost||!state||!currentMatches(state)||incognito||pref.networkHints!==true||!state.hintsEligible||
        highlight!==-1||input.value!==state.raw||input.selectionStart!==input.value.length||input.selectionEnd!==input.value.length||
        input.scrollLeft>0||matchMedia('(forced-colors: active)').matches||!state.raw)return;
    const raw=state.raw;
    if(!/^[\p{Script=Latin}\p{Script=Cyrillic}\p{M} ]+$/u.test(raw))return;
    const candidate=state.hints.find(item=>item.title.length>raw.length&&
        item.title.slice(0,raw.length).toLowerCase()===raw.toLowerCase()&&
        /^[\p{Script=Latin}\p{Script=Cyrillic}\p{M}]+(?: +[\p{Script=Latin}\p{Script=Cyrillic}\p{M}]+)*$/u.test(item.title));
    if(!candidate)return;
    const css=getComputedStyle(input),rect=input.getBoundingClientRect();
    if(rect.width<=0||rect.height<=0||css.direction!=='ltr'||css.textAlign!=='start'&&css.textAlign!=='left')return;
    if(!ghostMeasure)ghostMeasure=document.createElement('canvas').getContext('2d');
    if(!ghostMeasure)return;
    ghostMeasure.font=css.fontWeight+' '+css.fontSize+' '+css.fontFamily;
    const start=rect.left+(parseFloat(css.borderLeftWidth)||0)+(parseFloat(css.paddingLeft)||0)+
        ghostMeasure.measureText(raw).width+(parseFloat(css.letterSpacing)||0)*raw.length;
    const width=rect.right-(parseFloat(css.paddingRight)||0)-start;
    if(width<14)return;
    ghostCandidate=raw+candidate.title.slice(raw.length);
    ghost.textContent=ghostCandidate.slice(raw.length);
    Object.assign(ghost.style,{left:start+'px',top:rect.top+'px',height:rect.height+'px',maxWidth:width+'px',
        fontFamily:css.fontFamily,fontSize:css.fontSize,fontWeight:css.fontWeight,letterSpacing:css.letterSpacing,lineHeight:rect.height+'px'});
    ghost.hidden=false;
}
async function suggestLocal(input,token,typed){
    const raw=input.value.trim(),text=raw.toLowerCase(),engine=pref.engine;
    if(!text||text.length>512||modal||document.activeElement!==input)return;
    const search=Object.hasOwn(engines,engine)&&!address(raw,false)?
        {title:raw,uri:engines[engine]+encodeURIComponent(raw),label:'Поиск',icon:'search',searchCommit:true}:null;
    const state=matchResults={input,token,raw,engine,search,locals:[],hints:[],hintsEligible:!!search&&publicHintText(input,raw,typed)};
    const list=state.locals,index=new Map(),words=text.split(/\s+/);
    function offer(entry,label,icon,id){
        if(typeof entry?.uri!=='string')return;
        const title=String(entry.title||'').toLowerCase(),uri=entry.uri.toLowerCase(),content=entry.localSearch?title:title+' '+uri;
        const visited=label==='Посещённое',alias=visited&&historyMatches(text,entry.uri);
        if((!alias&&!words.every(word=>content.includes(word)))||!web(entry.uri))return;
        const hostName=domain(uri);
        const score=Math.max(hostName===text?100:hostName.startsWith(text)?60:title.startsWith(text)?45:0,
            alias?(new URL(entry.uri).pathname==='/'?94:77):0)+(id?20:visited?18:label==='Закладка'?12:0)+
            (visited&&Number.isFinite(+new Date(entry.timestamp))?Math.max(0,Math.min(12,12-(Date.now()-new Date(entry.timestamp).getTime())/86400000)):0);
        const existing=index.get(entry.uri);
        if(existing!==undefined){
            if((visited||entry.localSearch)&&list[existing].label!=='Посещённое'&&!list[existing].localSearch&&!list[existing].id)
                list[existing]={...entry,title:entry.title||compactUrl(entry.uri),hostName:compactUrl(entry.uri),label,icon,score};
            return;
        }
        index.set(entry.uri,list.length);list.push({...entry,label,icon,id,score,hostName:compactUrl(entry.uri)});
    }
    refreshMatches(state);
    scheduleHints(state);
    const sources=[
        scanMatches(state,roomTabs(),([id,t])=>{if(id!==activeTabId&&!t.home)offer(t,'Вкладка','panels-top-left',id)}),
        scanMatches(state,space().quick,x=>offer(x,'Быстрый доступ','globe'))
    ];
    if(!incognito){
        sources.push(addressHistory().then(visits=>scanMatches(state,visits,x=>offer(x,x.localSearch?'Недавний поиск':'Посещённое','history'))));
        sources.push(addressBookmarks().then(bookmarks=>scanMatches(state,bookmarks,x=>offer(x,'Закладка','bookmark'))));
    }
    await Promise.all(sources);
}
function drawMatches(input,list){
    const sameInput=matchSource===input,selected=sameInput?matchKey(matchItems[highlight]):null;
    const box=$('addressMatches'),scroll=sameInput?box.scrollTop:0;
    const renderFields=['uri','title','hostName','label','icon'];
    if(sameInput&&!box.hidden&&list.length===matchItems.length&&
        list.every((row,i)=>renderFields.every(key=>row[key]===matchItems[i][key]))){
        matchItems=list;return;
    }
    matchItems=list;matchSource=input;
    highlight=selected===null?-1:list.findIndex(item=>matchKey(item)===selected);
    box.innerHTML=list.map((x,i)=>{
        const past=historySuggestion(x),divider=past&&i>0&&!historySuggestion(list[i-1]);
        return `<button role="option" aria-selected="${i===highlight}" tabindex="-1" id="match-${i}" title="${h(x.uri)}"${past?' data-match-kind="history"':''}${divider?' class="match-history-start"':''}>${ico(x.icon)}<span>${h(x.searchCommit||x.localSearch?x.title:compactLinkTitle(x.title,x.uri))}${x.hostName?`<small>${h(x.hostName)}</small>`:''}</span><em>${h(x.label)}</em></button>`;
    }).join('');
    [...box.children].forEach((el,i)=>el.onclick=()=>{if(el.isConnected&&matchItems[i]&&matchKey(matchItems[i])===matchKey(list[i]))chooseMatch(i)});
    const wasHidden=box.hidden;
    clearTimeout(matchCloseTimer);
    box.classList.remove('match-closing');box.inert=false;box.removeAttribute('aria-hidden');
    if(wasHidden&&matchMotionAllowed())box.classList.add('match-opening');
    box.hidden=false;input.setAttribute('aria-expanded','true');placeMatches();box.scrollTop=scroll;
    if(highlight>=0){
        input.setAttribute('aria-activedescendant','match-'+highlight);
        $('match-'+highlight)?.scrollIntoView({block:'nearest'});
    }else input.removeAttribute('aria-activedescendant');
}
function startPolish(){
    document.body.insertAdjacentHTML('beforeend','<div id="addressMatches" role="listbox" aria-label="Подсказки" hidden></div><span id="addressGhost" aria-hidden="true" hidden></span>');
    const box=$('addressMatches');
    box.onmousedown=e=>e.preventDefault();
    box.addEventListener('animationend',e=>{
        if(e.target!==box)return;
        if(e.animationName==='glassAddressEnter')box.classList.remove('match-opening');
        if(e.animationName==='glassAddressExit'&&!matchSource&&box.classList.contains('match-closing'))finishMatchClose(box);
    });
    const checkMotion=()=>{if(!matchMotionAllowed()){
        if(box.classList.contains('match-closing')&&!matchSource)finishMatchClose(box);
        box.classList.remove('match-opening');
    }};
    matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change',checkMotion);
    new MutationObserver(checkMotion).observe(document.body,{attributes:true,attributeFilter:['class']});

    for(const input of [$('url'),$('query')]){
        input.setAttribute('role','combobox');input.setAttribute('aria-expanded','false');
        input.setAttribute('aria-controls','addressMatches');input.setAttribute('aria-autocomplete','list');
        // Remain local after paste/drop/autofill, until the field is cleared.
        let localOnly=false,composing=false;
        input.addEventListener('compositionstart',()=>{composing=true;clearMatches()});
        input.addEventListener('compositionend',()=>{composing=false});
        input.addEventListener('input',e=>{
            clearMatches();
            if(!input.value.trim())localOnly=false;
            else if(!['insertText','deleteContentBackward','deleteContentForward'].includes(e.inputType)&&!e.isComposing) localOnly=true;
            if(!composing&&!e.isComposing)suggestLocal(input,matchGeneration,e.isTrusted&&!localOnly);
        });
        input.addEventListener('focus',()=>{if(!incognito)addressHistory()});
        input.addEventListener('blur',()=>{resetMatchHistory();matchBookmarks=null;clearMatches()});
        input.addEventListener('keydown',e=>{
            if(e.isComposing||composing)return;
            if(matchResults?.input===input&&e.key==='Escape'){
                e.preventDefault();e.stopPropagation();clearMatches();return;
            }
            if(matchSource!==input||!matchResults||!currentMatches(matchResults))return;
            if(ghostCandidate&&(e.key==='Tab'||e.key==='ArrowRight')&&!e.ctrlKey&&!e.altKey&&!e.shiftKey&&!e.metaKey&&
                input.selectionStart===input.value.length&&input.selectionEnd===input.value.length){
                e.preventDefault();e.stopPropagation();
                const accepted=ghostCandidate;clearMatches();input.value=accepted;input.setSelectionRange(accepted.length,accepted.length);
                localOnly=true; // completion was programmatic, not a fresh typed prefix
                suggestLocal(input,matchGeneration,false);return;
            }
            if(e.key==='Enter'&&highlight>=0&&!e.ctrlKey&&!e.altKey&&!e.shiftKey&&!e.metaKey){e.preventDefault();chooseMatch(highlight);return}
            if(!['ArrowDown','ArrowUp'].includes(e.key)||e.ctrlKey||e.altKey||e.shiftKey||e.metaKey||!matchItems.length)return;
            e.preventDefault();
            highlight=(highlight<0&&e.key==='ArrowUp')?matchItems.length-1:(highlight+(e.key==='ArrowDown'?1:-1)+matchItems.length)%matchItems.length;
            [...$('addressMatches').children].forEach((el,i)=>el.setAttribute('aria-selected',String(i===highlight)));
            input.setAttribute('aria-activedescendant','match-'+highlight);
            $('match-'+highlight)?.scrollIntoView({block:'nearest'});hideGhost();
        });
        input.addEventListener('select',updateGhost);
        input.addEventListener('click',updateGhost);
        input.addEventListener('keyup',updateGhost);
    }
    window.addEventListener('resize',()=>{placeMatches();updateGhost()});
    $('home').addEventListener('scroll',()=>{placeMatches();updateGhost()});
    document.addEventListener('pointerdown',e=>{const input=matchResults?.input;if(input&&!$('addressMatches').contains(e.target)&&e.target!==input)clearMatches()},true);
    if(typeof startGestures==='function')startGestures();
    if(typeof startDomainProtection==='function')startDomainProtection();

}
