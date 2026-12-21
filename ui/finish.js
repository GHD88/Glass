'use strict';
function commandMenu(entries){
    const quick=['history','favorites','downloads','settings'];
    const sections=[
        ['Страница','file',['pageFind','copyAddress','access','snippet','article','translateNow','phoneQR','floatVideo']],
        ['Вкладки и окна','panels-top-left',['new','restore','undoSet','incognito','endPrivate','tablist','overview','findWords','orientation','edgeChoice','editCluster']],
        ['Рабочее пространство','layers',['profileMenu','spaces','split','sets','shelf','notes','groups','quickList','connect']],
        ['Инструменты','sliders-horizontal',['focusMode','guard','tasks','pipToggle','voiceBox','extensionsPage','extras','diagnostics','about','feedback']]
    ];
    let current=null;
    const pool=new Map(entries.map(a=>[a[0],a]));
    const actions=keys=>keys.map(k=>pool.get(k)).filter(Boolean);
    const render=items=>items.map(a=>row(...a)).join('');
    dialog('menu','Меню','ellipsis',`<div class="actionSearch"><input type="text" id="findAction" autocomplete="off" aria-label="Найти действие" placeholder="Найти действие"><kbd>Ctrl K</kbd></div><div id="actions"></div>`);
    const input=$('findAction'),list=$('actions');
    let index=0,results=[];
    function highlight(){
        results.forEach((b,i)=>b.classList.toggle('picked',i===index));
        results[index]?.scrollIntoView({block:'nearest'});
    }
    function update(){
        closeBranch();
        const q=input.value.trim().toLowerCase();
        if(q){
            const hits=entries.filter(a=>wordsMatch(a[2]+' '+(a[4]||''),q));
            for(const [name,title,selector,tags] of settingTargets)if(wordsMatch(title+' '+tags,q))
                hits.unshift(['locateSetting','settings',name+' → '+title,settingTargets.findIndex(t=>t[2]===selector)]);
            list.innerHTML=render(hits)||'<p role="status">Такого действия нет</p>';
        }else if(current){
            list.innerHTML='<button id="menuReturn" class="row">'+ico('arrow-left')+'<span>'+current[0]+'</span></button>'+render(actions(current[2]));
            $('menuReturn').onclick=()=>{current=null;update();input.focus()};
        }else{
            list.innerHTML='<div class="actionTiles">'+render(actions(quick))+'</div>'+
                render(actions(['new',active().home?'incognito':'home','endPrivate']))+
                '<div class="menuSections">'+sections.map(([title,icon,keys],i)=>actions(keys).length?
                '<button class="row" data-category="'+i+'">'+ico(icon)+'<span>'+title+'</span>'+ico('chevron-right')+'</button>':'').join('')+'</div>';
            for(const b of list.querySelectorAll('[data-category]')){
                const section=sections[+b.dataset.category];
                bindBranch(b,()=>render(actions(section[2])),()=>{current=section;update();input.focus()});
            }
        }
        results=[...list.querySelectorAll('button')];index=q?0:-1;list.scrollTop=0;highlight();
        anchorFlyout();
    }
    input.oninput=()=>{current=null;update()};
    input.onkeydown=e=>{
        if(e.isComposing||!results.length)return;
        if(e.key==='Enter'||(e.key==='ArrowRight'&&results[index]?.hasAttribute('data-category'))){
            e.preventDefault();results[Math.max(0,index)].click();return;
        }
        if(!['ArrowDown','ArrowUp'].includes(e.key))return;
        e.preventDefault();
        index=e.key==='ArrowDown'?(index+1)%results.length:index<=0?results.length-1:index-1;
        highlight();
    };
    update();
}

function overview(){
    const prev=modal==='overview'&&$('findTab');
    const query=prev?prev.value:'',scroll=prev?$('gridTabs').scrollTop:0;
    let selected=prev?Number($('tabFilters').dataset.index):0;
    const filters=[
        ['Все',()=>true],[space().title,inRoom],['Закреплены',t=>t.pinned],
        ['Со звуком',t=>t.audio&&!t.muted],['Спящие',t=>t.sleeping||t.lazy]
    ];
    dialog('overview','Обзор вкладок','layout-grid',`<div class="line"><input id="findTab" type="text" aria-label="Поиск по вкладкам" placeholder="Название или адрес">${button('new','plus','Новая вкладка')}${button('orientation','panel-left','Вид вкладок')}</div><div id="tabFilters"></div><div id="gridTabs"></div>`);
    const input=$('findTab'),bar=$('tabFilters'),grid=$('gridTabs');
    input.value=query;
    function show(){
        const q=input.value.trim().toLowerCase();
        const matches=[...tabs].filter(([,t])=>((t.home?'Новая вкладка':t.title)+' '+t.uri).toLowerCase().includes(q));
        bar.dataset.index=selected;
        filters.forEach(([label,test],i)=>{
            const b=bar.children[i];
            b.setAttribute('aria-pressed',String(i===selected));
            b.lastChild.textContent=matches.filter(([,t])=>test(t)).length;
        });
        grid.innerHTML=matches.filter(([,t])=>filters[selected][1](t)).map(([id,t])=>{
            const status=id===activeTabId?'Открыта':t.muted?'Без звука':t.audio?'Со звуком':t.sleeping||t.lazy?'Спит':t.pinned?'Закреплена':'';
            const title=h(t.home?'Новая вкладка':t.title);
            return `<div class="mini ${activeTabId===id?'here':''}">
                <button data-act="switch" data-arg="${id}" title="${title}">${tabImage(id,t)}${status?'<em>'+status+'</em>':''}<b>${tabIcon(t)}<span>${title}</span></b><small>${h(pref.spaces[t.room??0]?.title||'')} · ${h(t.home?'GLASS':domain(t.uri))}</small></button>
                <div>${button('pin',t.pinned?'pin-off':'pin',t.pinned?'Открепить':'Закрепить',id)}${button('closeOne','x','Закрыть',id)}</div></div>`;
        }).join('')||'<p role="status">Нет подходящих вкладок</p>';
        grid.scrollTop=0;
    }
    filters.forEach(([label],i)=>{
        const b=document.createElement('button');
        b.innerHTML=h(label)+'<small></small>';
        b.onclick=()=>{selected=i;show()};
        bar.append(b);
    });
    input.oninput=show;
    input.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing){e.preventDefault();grid.querySelector('[data-act=switch]')?.click()}};
    show();grid.scrollTop=scroll;
}
