'use strict';
function commandMenu(entries,fromGlass=false){
    if(fromGlass)entries=[...glassCommand.actions(),...entries];
    const quick=['history','downloads','favorites','settings'];
    const quickNames={history:'История',downloads:'Загрузки',favorites:'Закладки',settings:'Настройки'};
    const sections=fromGlass?[
        ['Вкладки и окна','panels-top-left',['new','restore','undoSet','incognito','endPrivate','tablist','overview','findWords','gDuplicates','gNoise','edgeChoice','editCluster','split','sets','groups','quickList','spaces']],
        ['Организация','calendar',['gNotes','arcBoard','arcCalendar','arcWeather','arcNotifications','arcConvert','arcQr','shelf','gSendDevice']],
        ['ИИ, страница и изображения','sparkles',['bumperOpen','gScreenshot','gFullShot','arcAI','pageFind','copyAddress','access','snippet','article','translateNow','phoneQR']],
        ['Мультимедиа и PDF','monitor',['gVideoTranslate','gMediaCenter','gPiP','gPdfViewer','voiceBox']],
        ['Внешний вид и защита','palette',['arcCustomize','arcThemes','orientation','focusMode','guard','tasks','pipToggle','extensionsPage','extras','diagnostics']],
        ['Профиль и помощь','user-round',['gProfile','gServices','gSearchHistory','connect','gTour','about','feedback']]
    ]:[
        ['Страница','file',['pageFind','copyAddress','access','snippet','article','translateNow','phoneQR','floatVideo']],
        ['Вкладки и окна','panels-top-left',['new','restore','undoSet','incognito','endPrivate','tablist','overview','findWords','orientation','edgeChoice','editCluster']],
        ['Рабочее пространство','layers',['profileMenu','spaces','split','sets','shelf','notes','groups','quickList','connect']],
        ['Инструменты','sliders-horizontal',['focusMode','guard','tasks','pipToggle','voiceBox','extensionsPage','extras','diagnostics','settings','about','feedback']]
    ];
    let current=null;
    const pool=new Map(entries.map(a=>[a[0],a]));
    const actions=keys=>keys.map(k=>pool.get(k)).filter(Boolean);
    const render=items=>fromGlass?glassCommand.render(items):items.map(a=>row(...a.slice(0,5))).join('');
    const placeholder=fromGlass?"Профиль, история, вкладки…":"Найти действие";
    dialog(fromGlass?"gMenu":"menu",fromGlass?"Меню G":"Меню","ellipsis",
        '<div class="actionSearch"><input type="text" id="findAction" autocomplete="off" aria-label="Найти действие" placeholder="'+placeholder+'"><kbd>'+(fromGlass?"Enter":"Ctrl K")+'</kbd></div><div id="actions"></div>');
    const input=$('findAction'),list=$('actions');
    if(!input||!list)return;
    if(fromGlass)glassCommand.attachWheel($('dialog'));
    let index=0,results=[];
    function highlight(){
        results.forEach((b,i)=>b.classList.toggle('picked',i===index));
        results[index]?.scrollIntoView({block:'nearest'});
    }
    function update(){
        closeBranch();
        const q=input.value.trim().toLowerCase().replaceAll('ё','е');
        if(q){
            const hits=entries.filter(a=>wordsMatch(a[2]+' '+(a[4]||'')+' '+(a[5]||''),q));
            for(const [name,title,selector,tags] of settingTargets)if((!incognito||configPages.slice(0,6).some(p=>p[0]===name))&&wordsMatch(title+' '+tags,q))
                hits.push(['locateSetting','settings',name+' → '+title,settingTargets.findIndex(t=>t[2]===selector)]);
            if(fromGlass)hits.push(...glassCommand.search(q));
            const weight=x=>{const title=x[2].toLowerCase().replaceAll('ё','е');return title===q?0:title.startsWith(q)?1:2};
            hits.sort((x,y)=>weight(x)-weight(y));
            list.innerHTML=render(hits.slice(0,28))||'<p role="status">Ничего не найдено</p>';
        }else if(current){
            list.innerHTML='<button id="menuReturn" class="row">'+ico('arrow-left')+'<span>'+current[0]+'</span></button>'+(fromGlass?'<div class="glassGTools glassGCategoryItems">'+render(actions(current[2]))+'</div>':render(actions(current[2])));
            $('menuReturn').onclick=()=>{current=null;update();input.focus()};
        }else{
            const tiles='<div class="actionTiles">'+render(actions(quick).map(a=>[a[0],a[1],quickNames[a[0]],a[3]]))+'</div>';
            if(fromGlass){
                const primary=actions(['gNotes','arcCalendar','arcBoard','gScreenshot']);
                list.innerHTML='<div class="glassGLabel">БЫСТРЫЙ ДОСТУП</div>'+tiles+
                    '<div class="glassGLabel">МОИ ИНСТРУМЕНТЫ</div><div class="glassGTools">'+render(primary)+'</div>'+
                    '<div class="glassGLabel">ВСЕ ВОЗМОЖНОСТИ</div><div class="glassGCategories">'+sections.map(([title,icon,keys],i)=>actions(keys).length?
                    '<button class="row glassGCategory" data-category="'+i+'">'+ico(icon)+'<span class="glassGTitle">'+h(title)+'</span>'+ico('chevron-right')+'</button>':'').join('')+'</div>';
            }else{
                list.innerHTML=tiles+render(actions(['new',active().home?'incognito':'home','endPrivate']))+
                    '<div class="menuSections">'+sections.map(([title,icon,keys],i)=>actions(keys).length?
                    '<button class="row" data-category="'+i+'">'+ico(icon)+'<span>'+title+'</span>'+ico('chevron-right')+'</button>':'').join('')+'</div>';
            }
            for(const b of list.querySelectorAll('.actionTiles [data-act]')){const a=pool.get(b.dataset.act);if(a){b.title=a[2];b.setAttribute('aria-label',a[2])}}
            for(const b of list.querySelectorAll('[data-category]')){
                const section=sections[+b.dataset.category];
                if(fromGlass)b.onclick=()=>{current=section;update();input.focus({preventScroll:true})};
                else bindBranch(b,()=>render(actions(section[2])),()=>{current=section;update();input.focus()});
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
    if(fromGlass){input.focus({preventScroll:true});glassCommand.tip('gMenu',$('dialog').querySelector('.dialogHead'))}
}

function overview(){
    const prev=modal==='overview'&&$('findTab');
    const query=prev?prev.value:'',scroll=prev?$('gridTabs').scrollTop:0;
    let selected=prev?Number($('tabFilters').dataset.index):0;
    const filters=[
        ['Все',()=>true],[space().title,inRoom],['Закреплены',t=>t.pinned],
        ['Со звуком',t=>t.audio&&!t.muted],['Спящие',t=>t.sleeping||t.lazy]
    ];
    dialog('overview','Обзор вкладок','layout-grid',`<div class="line"><input id="findTab" type="text" aria-label="Поиск по вкладкам" placeholder="Название или адрес">${button('new','plus','Новая вкладка')}${button('orientation','panels-top-left',incognito?'Вид вкладок':'Стиль браузера')}</div><div id="tabFilters"></div><div id="gridTabs"></div>${incognito?'':row('closedWindows','history','История закрытых окон')}`);
    const input=$('findTab'),bar=$('tabFilters'),grid=$('gridTabs');
    input.value=query;
    function show(){
        const q=input.value.trim().toLowerCase();
        const matches=userTabEntries().filter(([,t])=>((t.home?'Новая вкладка':t.title)+' '+t.uri).toLowerCase().includes(q));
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
