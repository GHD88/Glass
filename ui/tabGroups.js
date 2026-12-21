'use strict';
const groupChips=new WeakMap();
const liveGroup=t=>t?.group?.live===true?t.group:null;
const groupColors=['var(--accent)','#42bfff','#32cf99','#ff9860','#fb70ad','#bf90ff'];
function restoreTabGroup(groups,v){
    const g=v.cluster;
    if(v.pinned||!g||typeof g.key!=='string'||typeof g.title!=='string')return;
    const k=(v.room||0)+'/'+g.key;
    if(!groups.has(k))groups.set(k,{live:true,key:g.key,title:g.title.slice(0,32),color:Number.isInteger(g.color)&&groupColors[g.color]?g.color:0,folded:!!g.folded});
    return groups.get(k);
}
// Keep members together without changing the order of the other workspaces.
function arrangeGroups(){
    const items=roomTabs(),buckets=new Map();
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
    tabs=new Map([...tabs].map(entry=>inRoom(entry[1])?ordered[i++]:entry));
}
function groupHeader(g,members){
    let chip=groupChips.get(g);
    if(!chip){
        chip=document.createElement('button');chip.className='groupChip';
        chip.innerHTML='<span></span><b></b>'+ico('chevron-down');
        chip.onclick=()=>{animateTabLayout();g.folded=!g.folded;drawTabs();chip.scrollIntoView({block:'nearest',inline:'nearest'})};
        chip.oncontextmenu=e=>{e.preventDefault();e.stopPropagation();editTabGroup(+chip.dataset.member)};
        groupChips.set(g,chip);
    }
    chip.dataset.member=members[0];
    chip.style.setProperty('--gc',groupColors[g.color]);
    chip.firstElementChild.textContent=g.title;
    chip.querySelector('b').textContent=members.length;
    chip.title=g.title+' · '+(g.folded?'Развернуть':'Свернуть')+' · ПКМ для настройки';
    chip.setAttribute('aria-expanded',String(!g.folded));
    chip.classList.toggle('hasCurrent',g.folded&&members.includes(activeTabId));
    return chip;
}
function editTabGroup(id,create=false){
    const t=tabs.get(id);if(!t||!inRoom(t)||t.pinned)return;
    const items=roomTabs().filter(([,v])=>!v.pinned);
    const groups=[...new Set(items.map(([,v])=>liveGroup(v)).filter(Boolean))];
    const g=create?null:liveGroup(t);
    const name=g?.title||'Группа '+(groups.length+1);
    const choices=groups.map((v,i)=>v===g?'':row('joinCluster','folder',v.title,id+'-'+i,'Добавить')).join('');
    dialog('cluster',g?'Настроить группу':'Сгруппировать вкладки','folder',
        (choices?'<div id="clusterChoices">'+choices+'</div>':'')+
        '<form id="clusterForm"><label>Название группы<input id="clusterTitle" type="text" maxlength="32" required value="'+h(name)+'"></label>'+
        '<div class="clusterColors">'+groupColors.map((c,i)=>'<button type="button" aria-label="'+['В цвет темы','Голубой','Зелёный','Оранжевый','Розовый','Сиреневый'][i]+'" style="--gc:'+c+'" aria-pressed="'+(i===(g?.color??0))+'">'+ico('check')+'</button>').join('')+'</div>'+
        '<div class="clusterList">'+items.map(([k,v])=>'<label><input type="checkbox" value="'+k+'" '+((g?v.group===g:k===id)?'checked':'')+'><span>'+h(v.home?'Новая вкладка':v.title)+'</span><small>'+h(liveGroup(v)?.title||'')+'</small></label>').join('')+'</div>'+
        '<button class="primary" type="submit">'+(g?'Сохранить':'Создать группу')+'</button></form>'+
        (g?row('splitCluster','layers','Разгруппировать без закрытия',id):''));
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
        const selected=new Set($$('.clusterList input:checked').map(el=>+el.value));
        if(!title||!selected.size)return toast('Укажите название и выберите вкладки');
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
    switch(action){
    case 'editCluster':editTabGroup(id);break;
    case 'newCluster':editTabGroup(id,true);break;
    case 'leaveCluster':case 'splitCluster':
        if(g)for(const [,v] of roomTabs())if(v.group===g&&(action==='splitCluster'||v===t))delete v.group;
        dismiss();arrangeGroups();drawTabs();break;
    default:return false;
    }
    return true;
}
