'use strict';
const groupChips=new WeakMap();
const liveGroup=t=>t?.group?.live===true?t.group:null;
const groupColors=['var(--accent)','#42bfff','#32cf99','#ff9860','#fb70ad','#bf90ff','#ff5e65','#ffd45a','#b5dd50','#26c3c6','#598dff','#9984ff','#f2a76e','#d1b07b','#8bcf74','#a0afc4','#d77e7e','#e7e4f0'];
const groupColorNames=['В цвет темы','Голубой','Зелёный','Оранжевый','Розовый','Сиреневый','Красный','Золотистый','Лаймовый','Бирюзовый','Синий','Индиго','Персиковый','Песочный','Фисташковый','Серо-синий','Коралловый','Светло-серый'];
// Prefer a color not already used in this workspace; repeat only when needed.
function nextGroupColor(room=pref.space){
    const used=new Set([...tabs.values()].filter(t=>(t.room??0)===room).map(t=>liveGroup(t)?.color));
    const i=groupColors.findIndex((_,index)=>!used.has(index));
    return i<0?new Set([...tabs.values()].filter(t=>(t.room??0)===room).map(liveGroup).filter(Boolean)).size%groupColors.length:i;
}
function restoreTabGroup(groups,v){
    const g=v.cluster;
    if(v.pinned||!g||typeof g.key!=='string'||typeof g.title!=='string')return;
    const k=(v.room||0)+'/'+g.key;
    if(!groups.has(k))groups.set(k,{live:true,key:g.key,title:g.title.slice(0,32),color:Number.isInteger(g.color)&&groupColors[g.color]?g.color:0,folded:!!g.folded,autoChild:g.autoChild===true});
    return groups.get(k);
}
// Keep members together without changing the order of the other workspaces.
function arrangeGroups(room=pref.space){
    const here=t=>(t.room??0)===room;
    const items=[...tabs].filter(([,t])=>here(t)),buckets=new Map();
    for(const entry of items){
        const g=liveGroup(entry[1]);
        if(g){if(!buckets.has(g))buckets.set(g,[]);buckets.get(g).push(entry)}
    }
    const ordered=items.flatMap(entry=>{
        const g=liveGroup(entry[1]);
        if(!g)return [entry];
        const members=buckets.get(g);buckets.set(g,[]);return members;
    });
    let i=0;
    tabs=new Map([...tabs].map(entry=>here(entry[1])?ordered[i++]:entry));
}
function groupHeader(g,members){
    let chip=groupChips.get(g);
    if(!chip){
        chip=document.createElement('button');chip.type='button';chip.className='groupChip';
        chip.innerHTML='<span class="groupTitleText" hidden></span><b class="groupCount" aria-hidden="true"></b>';
        chip.onclick=e=>{
            // Folding is presentation only: preserve the visible active page even
            // when it is a member of this group (including a group of one).
            if(e.shiftKey){
                for(const other of new Set(roomTabs().map(([,v])=>liveGroup(v)).filter(Boolean)))featureFold(other,other!==g);
            }else featureFold(g,!g.folded);
            drawTabs(true);
            chip.focus({preventScroll:true});
            chip.scrollIntoView({block:'nearest',inline:'nearest'});
        };
        chip.onkeydown=e=>{
            if(e.key==="ArrowLeft"||e.key==="ArrowRight"){
                e.preventDefault();
                if(g.folded!==(e.key==="ArrowLeft"))chip.click();
                return
            }
            if(e.key==='F2'){e.preventDefault();editTabGroup(+chip.dataset.member)}};
        chip.oncontextmenu=e=>{e.preventDefault();e.stopPropagation();editTabGroup(+chip.dataset.member)};
        groupChips.set(g,chip);
    }
    chip.dataset.member=members[0];
    chip.style.setProperty('--gc',groupColors[g.color]);
    chip.firstElementChild.textContent=g.title;
    chip.querySelector('b').textContent=members.length;
    chip.dataset.count=members.length;
    chip.title=g.title+' · '+(g.folded?'Развернуть':'Свернуть')+' · Shift + щелчок — свернуть остальные · ПКМ или F2 — настройки';
    chip.setAttribute('aria-label',g.title+' · вкладок '+members.length+' · '+(g.folded?'Развернуть группу':'Свернуть группу'));
    chip.setAttribute('aria-expanded',String(!g.folded));
    chip.classList.toggle('hasCurrent',members.includes(activeTabId));
    return chip;
}
function editTabGroup(id,create=false){
    const t=tabs.get(id);if(!t||!inRoom(t)||t.pinned)return;
    const items=roomTabs().filter(([,v])=>!v.pinned&&!v.config&&!v.popupIntent);
    if(!items.some(([k])=>k===id))return toast('Выберите обычную вкладку');
    const groups=[...new Set(items.map(([,v])=>liveGroup(v)).filter(Boolean))];
    const g=create?null:liveGroup(t);
    const name=g?.title||'Группа '+(groups.length+1);
    const choices=groups.map((v,i)=>v===g?'':row('joinCluster','folder',v.title,id+'-'+i,'Добавить')).join('');
    dialog('cluster',g?'Настроить группу':'Сгруппировать вкладки','folder',
        (!g&&choices?'<div id="clusterChoices">'+choices+'</div>':'')+
        '<form id="clusterForm"><label>Название группы<input id="clusterTitle" type="text" maxlength="32" required value="'+h(name)+'"></label>'+
        '<div class="clusterColors">'+groupColors.map((c,i)=>'<button type="button" aria-label="'+groupColorNames[i]+'" style="--gc:'+c+'" aria-pressed="'+(i===(g?.color??0))+'">'+ico('check')+'</button>').join('')+'</div>'+
        (g?'':'<input id="clusterFilter" type="search" aria-label="Поиск вкладок" placeholder="Название или адрес">'+
        '<div class="clusterTools"><button type="button" id="clusterAll">Выбрать видимые</button><button type="button" id="clusterSite">С этого сайта</button><small id="clusterTotal" aria-live="polite"></small></div>'+
        '<div class="clusterList">'+items.map(([k,v])=>'<label><input type="checkbox" value="'+k+'" '+((g?v.group===g:k===id)?'checked':'')+'><span>'+h(v.home?'Новая вкладка':v.title||domain(v.uri))+'<small>'+h(!v.home&&web(v.uri)?domain(v.uri):'')+'</small></span><small>'+h(liveGroup(v)?.title||'')+'</small></label>').join('')+'</div>'+
        (!incognito?'<label class="clusterSave"><input id="clusterSaveHome" type="checkbox"> Сохранить ссылки на главной</label>':''))+
        '<button class="primary" type="submit">'+(g?'Сохранить':'Создать группу')+'</button></form>'+
        (g?row('clusterNewTab','plus','Новая вкладка в группе',id)+row('closeClusterTabs','x','Закрыть группу с вкладками',id)+row('splitCluster','layers','Разгруппировать без закрытия',id):''));
    const boxes=$$('.clusterList input');
    if(!g){
    const site=v=>!v.home&&web(v.uri)?new URL(v.uri).hostname.replace(/^www\./,''):'';
    const count=()=>{
        $('clusterTotal').textContent='Выбрано '+boxes.filter(b=>b.checked).length;
        const visible=boxes.filter(b=>!b.parentElement.hidden);
        $('clusterAll').disabled=!visible.length;
        $('clusterAll').textContent=visible.every(b=>b.checked)?'Снять выбор':'Выбрать видимые';
    };
    $('clusterFilter').oninput=e=>{
        const q=e.target.value.toLowerCase().trim();
        boxes.forEach((b,i)=>{const v=items[i][1];b.parentElement.hidden=!(v.title+' '+v.uri).toLowerCase().includes(q)});
        count();
    };
    $('clusterAll').onclick=()=>{
        const visible=boxes.filter(b=>!b.parentElement.hidden),on=visible.some(b=>!b.checked);
        visible.forEach(b=>b.checked=on);count();
    };
    $('clusterSite').hidden=!site(t);
    $('clusterSite').onclick=()=>{
        boxes.forEach((b,i)=>{if(site(t)&&site(items[i][1])===site(t))b.checked=true});count();
    };
    for(const box of boxes)box.onchange=count;
    count();
    }
    const finish=()=>{dismiss();arrangeGroups();drawTabs();$('tab-'+id)?.scrollIntoView({block:'nearest',inline:'nearest'})};
    for(const button of $$('#clusterChoices button'))button.onclick=e=>{
        e.stopPropagation();
        const dest=groups[+button.dataset.arg.split('-')[1]];
        dest.folded=false;t.group=dest;finish();
    };
    let color=g?.color??0;
    const colors=$$('.clusterColors button');
    colors.forEach((b,i)=>b.onclick=()=>{color=i;colors.forEach(el=>el.setAttribute('aria-pressed',String(el===b)))});
    $('clusterForm').onsubmit=e=>{
        e.preventDefault();
        const title=$('clusterTitle').value.trim();
        if(g){
            if(!title)return toast('Укажите название группы');
            if(!tabs.has(id)||liveGroup(tabs.get(id))!==g)return toast('Группа изменилась. Откройте настройки заново');
            Object.assign(g,{title,color});finish();return;
        }
        const selected=new Set(boxes.filter(b=>b.checked).map(el=>+el.value));
        if(items.some(([k,v])=>tabs.get(k)!==v||!inRoom(v)||v.pinned))return toast('Вкладки изменились. Откройте группу заново');
        if(!title||!selected.size)return toast('Укажите название и выберите вкладки');
        if($('clusterSaveHome')?.checked){
            const links=items.filter(([k,v])=>selected.has(k)&&!v.home&&web(v.uri)).map(([,v])=>({title:v.title||domain(v.uri),uri:v.uri}));
            if(!links.length)return toast('Выберите хотя бы одну открытую страницу');
            space().groups.push({title,icon:'folder',links});save();drawHome();
        }
        const dest=g||{key:crypto.randomUUID(),live:true};
        Object.assign(dest,{title,color,folded:false});
        for(const [k,v] of items){
            if(selected.has(k))v.group=dest;
            else if(v.group===dest)delete v.group;
        }
        finish();
    };
    $('clusterTitle').select();
}
function clusterAction(action,arg){
    const id=+arg,t=tabs.get(id),g=liveGroup(t);
    if(action==="closeClusterTabs"&&g){
        const ids=roomTabs().filter(([,v])=>liveGroup(v)===g).map(([key])=>key);
        dialog("closeClusterTabs","Закрыть группу?","layers",
            "<p>"+h(g.title)+" · Вкладок к закрытию "+ids.length+"</p><div class=\"line\"><button id=\"keepCluster\">Отмена</button><button id=\"confirmClusterClose\">Закрыть вкладки</button></div>");
        $("keepCluster").onclick=dismiss;
        $("keepCluster").focus();
        $("confirmClusterClose").onclick=()=>{
            dismiss();
            for(const key of ids)if(liveGroup(tabs.get(key))===g)closeTab(key);
        };
        return true;
    }
    switch(action){
    case 'editCluster':editTabGroup(id);break;
    case 'newCluster':editTabGroup(id,true);break;
    case 'clusterNewTab':
        if(g&&inRoom(t)){
            dismiss();g.folded=false;const key=createNewTab(true);
            tabs.get(key).group=g;arrangeGroups();drawTabs(true);$('query').focus();
        }
        break;
    case 'leaveCluster':case 'splitCluster':
        if(g)for(const [,v] of roomTabs())if(v.group===g&&(action==='splitCluster'||v===t))delete v.group;
        dismiss();arrangeGroups();drawTabs();break;
    default:return false;
    }
    return true;
}
