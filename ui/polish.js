'use strict';
function appearanceControls(t){
    const toggle=(key,name,icon)=>`<label class="setting">${ico(icon)}<span>${name}</span><input type="checkbox" data-key="${key}" ${t[key]?'checked':''}></label>`;
    return `<h3>Материал панелей</h3><div class="settings"><label class="setting">${ico('layers')}<span>Поверхность</span><select data-key="surface">${[['clear','Прозрачное стекло'],['frost','Матовое стекло'],['solid','Плотный фон']].map(([key,title])=>'<option value="'+key+'" '+((t.surface||'frost')===key?'selected':'')+'>'+title+'</option>').join('')}</select></label></div><h3>Режим оформления</h3><div class="settings">
        <label class="setting">${ico('sun')}<span>Интерфейс</span><select data-key="mode">${['Тёмный','Светлый','По времени'].map((name,i)=>{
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
    clearTimeout(appearanceTimer);
    if(t.mode==='auto')appearanceTimer=setTimeout(()=>paintAppearance(pref.theme),60000-Date.now()%60000);
    const time=new Date(),now=[time.getHours(),time.getMinutes()].map(n=>String(n).padStart(2,'0')).join(':');
    document.documentElement.classList.toggle('daylight',daytime(t,now));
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
let matchSource,matchItems=[],highlight=-1,matchGeneration=0,matchTimer;
function clearMatches(){
    ++matchGeneration;clearTimeout(matchTimer);
    matchSource?.setAttribute('aria-expanded','false');
    matchSource?.removeAttribute('aria-activedescendant');
    matchSource=null;highlight=-1;matchItems=[];
    const box=$('addressMatches');
    if(box&&!box.hidden){box.hidden=true;box.replaceChildren();position()}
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
    if(!item)return;
    clearMatches();input.blur();
    if(input===$('query'))input.value='';
    if(item.id&&tabs.has(item.id))act('switch',item.id);else navigate(item.uri);
}
async function suggestLocal(input,token){
    const text=input.value.trim().toLowerCase();
    if(!text||text.length>512||modal||document.activeElement!==input)return;
    const list=[],seen=new Set();
    function offer(entry,label,icon,id){
        if(seen.has(entry.uri)||!web(entry.uri))return;
        const title=String(entry.title||'').toLowerCase(),uri=entry.uri.toLowerCase(),hostName=domain(uri);
        if(!text.split(/\s+/).every(word=>(title+' '+uri).includes(word)))return;
        const score=(hostName===text?100:hostName.startsWith(text)?60:title.startsWith(text)?45:0)+(id?20:label==='Закладка'?12:0);
        seen.add(entry.uri);list.push({...entry,label,icon,id,score});
    }
    for(const [id,t] of roomTabs())if(id!==activeTabId&&!t.home)offer(t,'Вкладка','panels-top-left',id);
    for(const x of space().quick)offer(x,'Быстрый доступ','globe');
    if(!incognito){
        try{
            const db=await database,tx=db.transaction(['favorites','history'],'readonly');
            const read=req=>new Promise((resolve,reject)=>{req.onsuccess=()=>resolve(req.result);req.onerror=reject});
            const fav=bookmarkLinks.length?Promise.resolve(bookmarkLinks):read(tx.objectStore('favorites').getAll(null,2000));
            const recent=new Promise((resolve,reject)=>{
                const req=tx.objectStore('history').index('timestamp').openCursor(null,'prev'),results=[];
                req.onerror=reject;
                req.onsuccess=()=>{const cursor=req.result;if(!cursor||results.length>=80)return resolve(results);results.push(cursor.value);cursor.continue()};
            });
            const [bookmarks,visits]=await Promise.all([fav,recent]);
            for(const x of bookmarks)offer(x,'Закладка','bookmark');
            for(const x of visits)offer(x,'История','history');
        }catch{}
    }
    if(token!==matchGeneration||modal||document.activeElement!==input)return;
    if(!incognito&&text.length>=1&&text.length<100&&/^[\p{L}\p{M}\d -]+$/u.test(text)&&/\p{L}/u.test(text)){
        setTimeout(()=>{if(token===matchGeneration&&document.activeElement===input)host('webHints',{text,token,engine:pref.engine})},200);
    }
    if(!list.length&&/^[\p{L}\p{M}\d -]+$/u.test(text))list.push({title:input.value.trim(),uri:engines[pref.engine]+encodeURIComponent(input.value.trim()),label:'Поиск',icon:'search'});
    if(!list.length)return;
    drawMatches(input,list.sort((a,b)=>b.score-a.score).slice(0,6));
}
function drawMatches(input,list){
    matchItems=list;matchSource=input;
    const box=$('addressMatches');
    box.innerHTML=list.map((x,i)=>`<button role="option" aria-selected="false" tabindex="-1" id="match-${i}">${ico(x.icon)}<span>${h(x.title||domain(x.uri))}</span><em>${h(x.label)}</em></button>`).join('');
    [...box.children].forEach((el,i)=>el.onclick=()=>chooseMatch(i));
    box.hidden=false;box.scrollTop=0;input.setAttribute('aria-expanded','true');placeMatches();
}
function startPolish(){
    document.body.insertAdjacentHTML('beforeend','<div id="addressMatches" role="listbox" aria-label="Подсказки" hidden></div>');
    $('addressMatches').onmousedown=e=>e.preventDefault();
    for(const input of [$('url'),$('query')]){
        input.setAttribute('role','combobox');input.setAttribute('aria-expanded','false');
        input.setAttribute('aria-controls','addressMatches');input.setAttribute('aria-autocomplete','list');
        input.addEventListener('input',()=>{
            clearMatches();const gen=matchGeneration;
            matchTimer=setTimeout(()=>suggestLocal(input,gen),105);
        });
        input.addEventListener('blur',clearMatches);
        input.addEventListener('keydown',e=>{
            if(matchSource!==input||e.isComposing)return;
            if(e.key==='Enter'&&highlight>=0&&!e.ctrlKey){e.preventDefault();chooseMatch(highlight);return}
            if(!['ArrowDown','ArrowUp'].includes(e.key))return;
            e.preventDefault();
            highlight=(highlight<0&&e.key==='ArrowUp')?matchItems.length-1:(highlight+(e.key==='ArrowDown'?1:-1)+matchItems.length)%matchItems.length;
            [...$('addressMatches').children].forEach((el,i)=>el.setAttribute('aria-selected',String(i===highlight)));
            input.setAttribute('aria-activedescendant','match-'+highlight);
            $('match-'+highlight).scrollIntoView({block:'nearest'});
        });
    }
    window.addEventListener('resize',placeMatches);
    $('home').addEventListener('scroll',placeMatches);
    document.addEventListener('pointerdown',e=>{if(matchSource&&!$('addressMatches').contains(e.target)&&e.target!==matchSource)clearMatches()},true);

}
