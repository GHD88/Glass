
'use strict';
window.glassTour=(()=>{
    const prefix='glass.guide.v1.';
    const seen=new Set();
    const pages=[
        {key:'welcome',label:'Первый запуск',title:'Спасибо, что установили Glass',text:'Выберите оформление первой вкладки. Потом можно пройти короткую экскурсию или сразу начать пользоваться браузером.',keys:[]},
        {key:'style',label:'Компоновка',title:'Выберите стиль браузера',text:'Обычный Glass уже выбран. Попробуйте боковые вкладки или компактную компоновку. Этот выбор можно изменить в настройках внешнего вида.',keys:[]},
        {key:'command',label:'Навигация',title:'Действия там, где они нужны',text:'Нажмите G и введите название действия. Частые инструменты уже в меню; их не нужно искать в настройках.',keys:['G в панели','Ctrl + L']},
        {key:'duo',label:'Дуэт и вкладки',title:'Две страницы перед глазами',text:'Откройте сайт и нажмите «Две страницы», затем выберите вторую вкладку. В обычном Glass можно переключить вкладки в список слева. Для новой компоновки выберите стиль в настройках.',keys:['Ctrl + Shift + D','Ctrl + Shift + U']},
        {key:'assistant',label:'ИИ',title:'Сначала черновик, потом отправка',text:'Откройте помощника или выберите «Обсудить страницу с ИИ». Проверьте текст черновика и уберите лишнее, прежде чем вставить его в выбранный сервис.',keys:['Ctrl + Shift + S']},
        {key:'settings',label:'Настройки',title:'Три настройки, которые стоит знать',text:'Настройте стекло, ресурсы и доступ отдельно для каждого сайта.',keys:[]},
        {key:'options',label:'Быстрая настройка',title:'Настройте Glass под себя',text:'Выберите движение интерфейса и паузу фоновых вкладок.',keys:[]},
        {key:'hints',label:'Приватность поиска',title:'Сетевые подсказки',text:'',keys:[]},
        {key:'private',label:'Инкогнито',title:'Отдельный сеанс для личных вкладок',text:'В Инкогнито Glass не добавляет посещения в обычную историю и не синхронизирует их. Скачанные файлы остаются на устройстве; сайты и сеть всё равно могут видеть подключения.',keys:['Ctrl + Shift + N']}
    ];
    const tips={
        gMenu:['Меню Glass','Введите действие по названию: например «вкладки» или «обучение».'],
        notes:['Мои заметки','Запишите мысль прямо здесь. Чтобы сохранить цитату со ссылкой, выделите текст на сайте и выберите «Выделение в заметки».'],
        noise:['Звучащие вкладки','Glass подсветит вкладки текущего окна, в которых сейчас играет звук.'],
        duplicates:['Повторяющиеся вкладки','Проверьте список дубликатов, прежде чем закрывать лишние.'],
        screenshot:['Снимок области','Выделите нужную область страницы и сохраните снимок на устройстве.'],
        duo:['Две страницы','Выберите открытую вкладку либо введите адрес второй страницы.'],
        ai:['Помощник','Выберите сервис. Перед отправкой проверьте, что попало в черновик.'],
        vertical:['Вкладки слева','Чтобы изменить расположение вкладок, откройте выбор стиля рядом с логотипом Glass.']
    };
    let card=null,currentAnchor=null,timer,frame;
    let autoQueued=false,interacted=false,tourPresented=false;
    const markInteraction=e=>{if(e.isTrusted)interacted=true};
    document.addEventListener("pointerdown",markInteraction,true);
    document.addEventListener("keydown",markInteraction,true);
    function store(id){
        seen.add(id);
        try{localStorage.setItem(prefix+id,'1')}catch{}
    }
    function has(id){
        if(seen.has(id))return true;
        try{return localStorage.getItem(prefix+id)==='1'}catch{return false}
    }
    function art(key){
        const top='<div class="tourMiniTop"><img src="glass.svg" alt=""><span></span><i></i><i></i><i></i></div>';
        const wire=(n=3)=>Array.from({length:n},()=>'<i></i>').join('');
        const inside={
            command:'<div class="tourMiniSearch"><b>G</b><span>Инструменты и действия</span></div><div class="tourMiniMenu">'+
                [['search','Найти действие'],['columns-2','Две страницы'],['pencil','Заметки']].map(([i,v])=>'<span>'+ico(i)+v+'</span>').join('')+'</div>',
            duo:'<div class="tourMiniDuo"><aside><b>Вкладки</b><span>Статья</span><span>Заметки</span><span>Справка</span></aside><section><b>Статья</b><em></em>'+wire()+'</section><section><b>Мои заметки</b><em></em>'+wire()+'</section></div>',
            assistant:'<div class="tourMiniAi"><section><b>Статья</b><em></em>'+wire()+'</section><section><b>'+ico('sparkles')+'Черновик</b><span>Объясни этот фрагмент…</span>'+wire(2)+'<strong>Проверить текст →</strong></section></div>',
            settings:'<div class="tourMiniSettings">'+
                [['palette','Оформление','<i class="tourMiniSlider"></i>'],['moon','Фоновые вкладки','<i class="tourMiniValue">5 мин</i>'],['shield-check','Разрешения сайта','<i class="tourMiniValue">По сайту</i>']].map(([icon,label,value])=>'<div>'+ico(icon)+'<span>'+label+'</span>'+value+'</div>').join('')+'</div>',
            private:'<div class="tourMiniPrivate">'+ico('hat-glasses')+'<b>Инкогнито</b><span>Поиск или адрес</span></div>'
        };
        return '<figure class="tourMini tourArt-'+key+'" aria-hidden="true">'+top+inside[key]+'</figure>';
    }
    const tools=[
        ['pencil','Заметки','Записывайте свои мысли или открывайте сохранённые цитаты со ссылками.'],
        ['volume-2','Звучащие вкладки','Подсвечивает вкладки текущего окна, где играет звук.'],
        ['layers','Дубликаты','Находит повторы; что закрыть, выбираете вы.'],
        ['camera','Снимок области','Сохраняет выделенную область страницы на устройстве.']
    ];
    function toolCards(){
        return '<div class="tourToolGrid" aria-label="Инструменты G">'+tools.map(([i,title,text])=>'<div class="tourTool"><span aria-hidden="true">'+ico(i)+'</span><div><strong>'+title+'</strong><p>'+text+'</p></div></div>').join('')+'</div>';
    }
    const settings=[
        ['palette','Настройки → Внешний вид → Оформление','«Прозрачность панелей» меняет плотность стекла. Если движения отвлекают, выключите «Анимации».'],
        ['moon','Настройки → Вкладки → Производительность','Настройте «Приостанавливать фоновые вкладки». «Энергосбережение» включает более раннюю паузу и убирает анимации.'],
        ['shield-check','Значок слева от адреса → Разрешения сайта','На открытом сайте можно сбросить его разрешения или очистить данные. Очистка может разлогинить на этом сайте.']
    ];
    function settingsCards(){
        return '<ul class="tourSettingsList" aria-label="Где найти настройки">'+settings.map(([i,route,text])=>'<li class="tourTool"><span aria-hidden="true">'+ico(i)+'</span><div><strong>'+route+'</strong><p>'+text+'</p></div></li>').join('')+'</ul>';
    }

    function selectedTourTheme(){
        return Object.hasOwn(themes,pref.theme.name)?pref.theme.name:'Violet';
    }
    function welcomeArt(){
        const word=$('home').querySelector('.word svg')?.outerHTML.replace('id="t"','id="glassTourTint"').replaceAll('#t)','#glassTourTint)')||'GLASS';
        const motion=pref.theme.motion&&!pref.pc?.eco?' tourWelcomeMotion':'';
        const name=selectedTourTheme();
        return '<figure class="tourWelcomeHero'+motion+'" id="tourWelcomeHero" style="--tour-wall:url('+wallpaper(name)+');--tour-accent:'+themes[name][0]+'" aria-hidden="true">'+
            '<div class="tourWelcomeTop"><img src="glass.svg" alt=""><i></i><i></i><i></i></div>'+
            '<div class="tourWelcomeWord">'+word+'</div><div class="tourWelcomeSearch">'+ico('search')+'<span>Поиск в интернете</span>'+ico('arrow-right')+'</div></figure>';
    }
    function welcomeThemes(){
        const name=selectedTourTheme();
        return '<section class="tourThemeChoices" aria-label="Цветовая тема"><h3>Выберите тему</h3><div>'+
            Object.keys(themes).map(key=>'<button type="button" class="secondary" data-tour-theme="'+key+'" aria-pressed="'+(key===name)+'" style="--tour-swatch:'+themes[key][0]+'"><span class="tourThemePreview" aria-hidden="true" style="background-image:url('+wallpaper(key)+')"></span><span class="tourThemeName">'+key+'</span></button>').join('')+
            '</div><p role="status" id="tourThemeStatus">Тему можно поменять позже в «Внешнем виде».</p></section>';
    }
    function selectTourTheme(btn){
        const name=btn.dataset.tourTheme;
        if(!Object.hasOwn(themes,name)||incognito)return;
        chooseTheme(pref.theme,name);
        apply(pref.theme);save();drawHome();
        $('tourWelcomeHero').style.setProperty('--tour-wall','url('+wallpaper(name)+')');
        $('tourWelcomeHero').style.setProperty('--tour-accent',themes[name][0]);
        for(const candidate of $('dialog').querySelectorAll('[data-tour-theme]'))candidate.setAttribute('aria-pressed',String(candidate===btn));
        $('tourThemeStatus').textContent='Выбрана тема '+name+'.';
        scheduleTourFit();
    }
    function tourHintsCard(){
        if(incognito)return '';
        const status=networkHintsStatus(),unset=typeof pref.networkHints!=='boolean';
        return '<section id="tourHintsConsent" class="networkHintsInfo" aria-label="Разрешение сетевых подсказок">'+
            '<strong class="networkHintsStatus" role="status">'+h(status)+'</strong><p>'+h(networkHintsDisclosure())+'</p>'+
            (unset?'<button type="button" class="primary" id="tourAllowHints">Разрешить сетевые подсказки</button><small>Без разрешения Glass показывает только локальные подсказки.</small>':'')+'</section>';
    }
    function bindTourHints(){
        const button=$('tourAllowHints');
        if(!button)return;
        button.onclick=()=>{
            if(incognito||typeof pref.networkHints==='boolean')return;
            if(setNetworkHintsConsent(true)){
                $('tourHintsConsent').querySelector('.networkHintsStatus').textContent=networkHintsStatus();
                button.remove();$('tourHintsConsent').querySelector('small')?.remove();
                scheduleTourFit();
            }
        };
    }
    function settingsChoices(){
        const rest=pref.pc.rest,motion=!!pref.theme.motion,disabled=pref.pc.eco?' disabled':'';
        return '<form id="tourOptionalSettings" class="tourOptionalSettings"><label><span><b>Анимации Glass</b><small>Переходы и движение элементов интерфейса</small></span><input id="tourMotion" type="checkbox"'+(motion?' checked':'')+'></label>'+
            '<label><span><b>Пауза фоновых вкладок</b><small>Освобождает память; вкладка проснётся при выборе</small></span><select id="tourRest"'+disabled+'>'+
            [0,5,15,30,60].map(n=>'<option value="'+n+'"'+(n===rest?' selected':'')+'>'+(n?n+' мин':'Никогда')+'</option>').join('')+'</select></label>'+
            (disabled?'<small>В энергосбережении Glass выбирает время автоматически.</small>':'')+
            '<button type="submit" class="secondary">Применить изменения</button><small id="tourSettingsStatus" role="status">Без нажатия «Применить» эти настройки не изменятся.</small></form>';
    }
    function bindSettingsChoices(){
        const form=$('tourOptionalSettings'),motion=$('tourMotion'),rest=$('tourRest');
        let motionDirty=false,restDirty=false;
        motion.onchange=()=>{motionDirty=true};
        rest.onchange=()=>{restDirty=true};
        form.onsubmit=e=>{
            e.preventDefault();
            const wanted=Number(rest.value);
            let changed=false;
            if(motionDirty&&motion.checked!==pref.theme.motion){pref.theme.motion=motion.checked;apply(pref.theme);changed=true;}
            if(restDirty&&!rest.disabled&&[0,5,15,30,60].includes(wanted)&&wanted!==pref.pc.rest){
                pref.pc.rest=wanted;syncOptions();changed=true;
            }
            if(changed)save();
            let durable=false;
            try{
                const stored=JSON.parse(localStorage.getItem('glass.v1'));
                durable=(!motionDirty||stored?.theme?.motion===pref.theme.motion)&&(!restDirty||stored?.pc?.rest===pref.pc.rest);
            }catch{}
            motionDirty=restDirty=false;
            $('tourSettingsStatus').textContent=changed?(durable?'Изменения сохранены.':'Применено сейчас, но не удалось сохранить на следующий запуск.'):'Нет изменений.';
            scheduleTourFit();
        };
    }

    // Compact the page only as much as the actual WebView area requires.
    // Never hide a scrolling surface unless every element fits: browser zoom,
    // a resized window or enlarged system fonts can make the viewport smaller.
    const tourFitClasses=['tourCompact','tourTight','tourTiny','tourMicro'];
    let tourFitFrame=0;
    function fitTour(){
        const dlg=$('dialog'),content=dlg?.querySelector('.content');
        if(modal!=='glassTour'||!dlg.classList.contains('glassTour')||!content)return;
        dlg.classList.remove('tourFits',...tourFitClasses);
        const fits=()=>content.scrollHeight<=content.clientHeight+1&&content.scrollWidth<=content.clientWidth+1;
        for(const level of tourFitClasses){if(fits())break;dlg.classList.add(level)}
        const complete=fits();dlg.classList.toggle('tourFits',complete);
        if(complete)content.scrollTop=0;
        position();
    }
    function scheduleTourFit(){
        cancelAnimationFrame(tourFitFrame);
        tourFitFrame=requestAnimationFrame(fitTour);
    }
    window.addEventListener('resize',scheduleTourFit);
    document.fonts?.ready.then(scheduleTourFit);
    function render(index,initial){
        const p=pages[index],last=index===pages.length-1,guestFinish=last&&!glassLogin;
        dialog('glassTour',initial?'Добро пожаловать в Glass':'Знакомство с Glass','sparkles',
            '<div class="tourContent" data-tour-page="'+p.key+'">'+(p.key==='welcome'?welcomeArt():['style','options','hints','settings'].includes(p.key)?'':art(p.key))+
            '<section class="tourText"><p class="tourLabel">GLASS / '+p.label+'</p><h2 tabindex="-1" id="glassTourTitle">'+p.title+'</h2>'+(p.text?'<p>'+p.text+'</p>':'')+
            (p.key==='welcome'?welcomeThemes():p.key==='style'?glassArc.choices(true)+'<p class="tourLayoutStatus" role="status" id="tourLayoutStatus">Стиль можно изменить в любой момент.</p>':p.key==='command'?toolCards():p.key==='settings'?settingsCards():p.key==='options'?settingsChoices():p.key==='hints'?tourHintsCard():'')+(p.keys.length?'<div class="tourKeys">'+p.keys.map(k=>'<kbd>'+k+'</kbd>').join('')+'</div>':'')+'</section>'+
            '<div class="tourFooter"><div class="tourSteps"><span aria-live="polite">Шаг '+(index+1)+' из '+pages.length+'</span><span class="tourDots" aria-hidden="true">'+
            pages.map((_,n)=>'<i'+(n===index?' class="now"':'')+'></i>').join('')+'</span></div>'+
            '<div class="tourButtons">'+(!last?'<button type="button" class="secondary" id="glassTourSkip">Пропустить</button>':'')+
            (index?'<button type="button" class="secondary" id="glassTourBack">Назад</button>':'')+
            (guestFinish?'<div class="tourFinishActions"><button type="button" class="primary" id="glassTourAccount">Войти или зарегистрироваться</button><button type="button" class="tourContinueGuest" id="glassTourNext">Продолжить без входа</button></div>':
                '<button type="button" class="primary" id="glassTourNext">'+(last?'Готово':p.key==='welcome'?'Выбрать стиль':'Далее')+'</button>')+'</div>'+
            (last?'<div class="tourLastChoices"><button type="button" class="secondary tourSetup" id="glassTourSetup">Тема, поиск и импорт</button></div>':'')+'</div></div>');
        $('glassTourTitle')?.focus({preventScroll:true});
        if(p.key==='welcome')for(const btn of $('dialog').querySelectorAll('[data-tour-theme]'))btn.onclick=()=>selectTourTheme(btn);
        if(p.key==='style')for(const btn of $('dialog').querySelectorAll('[data-tour-layout]'))btn.onclick=()=>{
            glassArc.chooseStyle(btn.dataset.tourLayout);
            for(const b of $('dialog').querySelectorAll('[data-tour-layout]'))b.setAttribute('aria-pressed',String(b===btn));
            $('tourLayoutStatus').textContent='Выбран стиль: '+btn.querySelector('strong').textContent+'.';
            scheduleTourFit();
        };
        if(p.key==='options')bindSettingsChoices();
        if(p.key==='hints')bindTourHints();
        const skip=$('glassTourSkip');
        if(skip){skip.textContent=initial?'Пропустить':'Закрыть';skip.onclick=dismiss;}
        if(index)$('glassTourBack').onclick=()=>render(index-1,initial);
        $('glassTourNext').onclick=()=>last?dismiss():render(index+1,initial);
        if(last){
            $('glassTourSetup').onclick=()=>welcome();
            const auth=$('glassTourAccount');
            if(auth)auth.onclick=()=>accountPanel(false,true);
        }
        fitTour();
        scheduleTourFit();
    }
    function replay(initial=false){
        if(incognito||!isDesktop||modal==='sessionRecovery')return false;
        hideTip();
        render(0,initial);
        if(!$('glassTourTitle'))return false;
        tourPresented=true;
        try{localStorage.setItem('glass.welcome','1')}catch{}
        host('welcomePresented');
        return true;
    }
    function autoStart(freshProfile=false){
        if(!isDesktop||incognito||additional||autoQueued||tourPresented)return;
        autoQueued=true;
        // A fresh profile is recorded natively before WebView2 starts. Require a real
        // presentation before acknowledging it; old shell storage cannot hide the tour.
        // Never interrupt an active session or a recovery dialog.
        const attempt=(tries)=>{
            if(tourPresented||interacted||tabs.size!==1||!active()?.home||active()?.config||modal==='sessionRecovery')return;
            if(modal){if(tries>0)setTimeout(()=>attempt(tries-1),150);return}
            try{if(!freshProfile&&localStorage.getItem('glass.welcome')==='1')return}catch{}
            replay(true);
        };
        queueMicrotask(()=>attempt(12));
    }
    function hideTip(){
        clearTimeout(timer);
        if(card){const inDialog=card.classList.contains('inDialog');card.remove();card=null;
            if(typeof position==='function')position();
        }
        currentAnchor=null;window.removeEventListener('resize',schedule);document.removeEventListener('scroll',schedule,true);
    }
    function schedule(){
        cancelAnimationFrame(frame);frame=requestAnimationFrame(place);
    }
    function place(){
        if(!card||!currentAnchor?.isConnected)return hideTip();
        if(card.classList.contains('inDialog'))return;
        let pos=currentAnchor.getBoundingClientRect();
        if(!pos.width||!pos.height)return hideTip();
        const width=card.offsetWidth,height=card.offsetHeight,center=pos.left+pos.width/2;
        const align=currentAnchor.closest('#rail')?pos.right-52:center-width/2;
        const x=Math.max(8,Math.min(innerWidth-width-8,align));
        let y=pos.bottom+8;
        if(y+height>innerHeight-8&&pos.top>height+8)y=pos.top-height-8;
        y=Math.max(8,Math.min(innerHeight-height-8,y));
        card.classList.toggle('above',y<pos.top);
        card.style.setProperty('--pin',Math.max(14,Math.min(width-14,center-x))+'px');
        card.style.left=x+'px';card.style.top=y+'px';
        if(typeof position==='function')position();
    }
    function tip(id,anchor){
        if(id==='sideTool')id='notes'; // Compatibility with already-installed command surfaces.
        if(!isDesktop||incognito||!Object.hasOwn(tips,id)||has(id))return false;
        if(typeof anchor==='string')anchor=document.querySelector(anchor);
        if(!anchor?.isConnected||!anchor.getClientRects().length)return false;
        const [title,text]=tips[id];
        hideTip();
        card=document.createElement('div');card.id='glassTourTip';card.className='glassTourTip';
        card.innerHTML='<div role="status"><strong></strong><span></span></div><button type="button" aria-label="Закрыть подсказку">×</button>';
        card.querySelector('strong').textContent=title;
        card.querySelector('span').textContent=text;
        card.querySelector('button').onclick=hideTip;
        const inDialog=anchor.closest('#dialog');
        if(inDialog){
            const content=inDialog.querySelector('.content');
            card.classList.add('inDialog');
            const row=anchor.closest('form')||anchor.closest('.row')||anchor;
            if(content?.contains(row))row.after(card);
            else (content||inDialog).prepend(card);
            if(typeof position==='function')position();
        }else document.body.append(card);
        currentAnchor=anchor;store(id);place();
        window.addEventListener('resize',schedule);document.addEventListener('scroll',schedule,true);
        timer=setTimeout(hideTip,9400);return true;
    }
    function mountPrivate(){
        if(!incognito||document.getElementById('glassPrivateNote'))return;
        const search=$('search');
        if(!search)return;
        const panel=document.createElement('section');
        panel.id='glassPrivateNote';panel.setAttribute('aria-labelledby','glassPrivateTitle');
        panel.innerHTML='<div aria-hidden="true">'+ico('hat-glasses')+'</div><div><h2 id="glassPrivateTitle">Вы в режиме инкогнито</h2>'+
            '<p>Посещения и поисковые запросы не сохраняются в обычной истории Glass. Данные этого сеанса не синхронизируются. Cookies и входы на сайтах в этом режиме отделены от обычного профиля.</p>'+
            '<p>Скачанные файлы останутся на устройстве. Инкогнито не скрывает подключения от сайтов, провайдера или администратора сети.</p></div>';
        search.after(panel);
    }
    document.addEventListener('DOMContentLoaded',()=>{
        if(incognito){mountPrivate();return;}
        document.addEventListener('click',e=>{
            if(!e.isTrusted)return;
            const target=e.target.closest?.('[data-act]');
            if(!target||target.closest('.glassTourTip,#glassPrivateNote,.glassTour'))return;
            const a=target.dataset.act;
            if(a==='arcMode'||a==='arcQuickMode'||a==='arcCompact')requestAnimationFrame(()=>{
                if(pref.pc?.vertical)tip('vertical',document.querySelector('#rail:not([hidden]) .railHead')||document.getElementById('orientation'));
            });
            if(['split','choosePair','beside'].includes(a))requestAnimationFrame(()=>{
                const anchor=$('pairForm')?.querySelector('button')||(modal==='splitPicker'?document.querySelector('#dialog .dialogHead'):null)||(!($('duo')?.hidden??true)?$('splitBtn'):null);
                if(anchor)tip('duo',anchor);
            });
            if(a==='notes'||a==='gNotes')requestAnimationFrame(()=>{
                if(libraryType==='notes')tip('notes',$('glassNotesHead'));
            });
            if(['ai','ask','prompt'].includes(a))requestAnimationFrame(()=>{
                const anchor=document.querySelector('#dialog:not(.glassTour) [data-prompt-copy], #dialog:not(.glassTour) button.primary')||
                    (!$('side').hidden?Array.from(document.querySelectorAll('#modes [data-act="prompt"],#assistantActions [data-act="prompt"],#bar [data-act="ai"]')).find(el=>el.getClientRects().length):null);
                if(anchor)tip('ai',anchor);
            });
        },true);
        document.addEventListener('keydown',e=>{if(e.key==='Escape')hideTip();});
        document.addEventListener('pointerdown',e=>{if(card&&!card.contains(e.target)&&!currentAnchor?.contains(e.target))hideTip();},true);
    });
    return Object.freeze({autoStart,replay,tip});
})();
