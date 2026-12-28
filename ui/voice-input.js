'use strict';
window.glassVoice=(()=>{
    let state={phase:'off',available:null,mode:'',wake:false,installing:false,request:0},serial=0,target=null,answer=null,dispatching=false,pendingMode=null;
    const activePhase=()=>!['off','installing'].includes(state.phase);
    const recording=()=>['wake','listen','command'].includes(state.phase);
    const description=()=>({starting:'Запуск голосового ввода',wake:'Фоновое ожидание · «Гоша, слушай»',waking:'Открываю чат Гоши',listen:'Микрофон · говорите',command:'Гоша слушает',paused:'Микрофон на паузе',stopping:'Микрофон выключается'})[state.phase]||'Микрофон выключен';
    const short=()=>({starting:'Запуск',wake:'Слушаю в фоне',waking:'Открываю чат',listen:'Говорите',command:'Гоша слушает',paused:'Пауза',stopping:'Стоп'})[state.phase]||'';
    const allowed=()=>typeof isDesktop!=='undefined'&&isDesktop&&!incognito;
    function render(){
        const ok=allowed();
        for(const node of document.querySelectorAll('.glassVoiceControl')){
            if(node.id==='glassVoiceIndicator')continue;
            node.hidden=!ok;
            const kind=node.dataset.voiceAction;
            const on=activePhase()&&(kind==='wake'?state.wake:state.mode===kind);
            node.classList.toggle('voiceActive',on);
            if(kind==='wake'){
                node.setAttribute('aria-checked',String(on));
                const label=node.querySelector('.voiceWakeLabel');if(label)label.textContent='Голосовая активация';
                const detail=node.querySelector('.voiceWakeStatus');if(detail)detail.textContent=on?({paused:'Пауза микрофона',command:'Слушаю команду',waking:'Открываю чат',starting:'Включаю',stopping:'Выключаю'}[state.phase]||'Ждёт «Гоша, слушай»'):'«Гоша, слушай»';
                node.title=on?(state.phase==='paused'?'Микрофон на паузе во время работы или озвучивания; автоматически возобновится.':'Микрофон ждёт фразу в фоне. Нажмите, чтобы выключить.'):'Микрофон ждёт только «Гоша, слушай» даже при свёрнутом браузере. Нажмите для включения.';
            }else node.setAttribute('aria-pressed',String(on));
        }
        const badge=$('glassVoiceIndicator');
        if(badge){
            badge.hidden=!ok||!activePhase();
            badge.classList.toggle('recording',recording());
            badge.setAttribute('aria-label',description()+(state.wake?'. Открыть чат и настройку голосовой активации.':'. Нажмите, чтобы остановить.'));
            badge.title=badge.getAttribute('aria-label');
            const label=$('glassVoiceLabel');if(label&&label.textContent!==short())label.textContent=short();
        }
        if($('voicePackStatus')){
            $('voicePackStatus').textContent=state.detail||(state.installing?'Подготавливаю локальную модель…':state.available===true?'Модель установлена. Запись включается отдельно.':state.available===false?'Модель не установлена.':'Проверяю установленную модель…');
            for(const b of document.querySelectorAll('[data-voice-action="install"],[data-voice-action="import"]'))b.disabled=state.installing;
            const cancel=document.querySelector('[data-voice-action="installCancel"]');if(cancel)cancel.hidden=!state.installing;
        }
    }
    function setup(){
        if(!allowed())return;
        dialog('voiceSetup','Голосовой ввод','mic',
            '<div class="glassVoiceSetup"><p id="voicePackStatus" role="status"></p><p>Бесплатное локальное распознавание Vosk, русский язык. Пакеты загружаются один раз (~70 МБ); записи и голос не отправляются на серверы. Для поиска спросите микрофон в строке, для Гоши — в чате.</p>'+
            '<p>Голосовая активация ждёт только фразу «Гоша, слушай», даже когда обычный браузер свёрнут. Затем откроется чат и Гоша ждёт команду до 12 секунд. Микрофон можно выключить переключателем в чате или значком в трее. При выходе, блокировке Windows и переходе в инкогнито режим отключается. Короткий ответ озвучивается локально. Для внешнего ИИ действуют выбранные настройки доступа.</p>'+
            '<div class="glassVoiceSetupActions"><button class="primary" data-voice-action="install">Загрузить локальную модель</button><button data-voice-action="import">Импортировать официальные архивы</button><button data-voice-action="installCancel" hidden>Отменить загрузку</button></div>'+
            '<details><summary>Архивы для ручного импорта</summary><p>Vosk 0.3.38 (.nupkg) и vosk-model-small-ru-0.22.zip. Glass проверяет SHA-256 обоих архивов.</p></details></div>');
        host('voiceInputStatus',{});render();
    }
    function begin(mode){
        if(!allowed())return;
        answer=null;if(activePhase()){host('voiceInputStop',{});return;}
        if(state.installing){pendingMode=null;setup();return;}
        if(state.available===null){
            pendingMode=pendingMode===mode?null:mode;
            host('voiceInputStatus',{});return;
        }
        if(state.available!==true){pendingMode=null;setup();return;}
        if(mode==='wake'&&modal==='voiceSetup')dismiss();
        const request=++serial;
        target={request,mode,tab:activeTabId};
        state={...state,phase:'starting',mode,wake:mode==='wake',request};
        render();host('voiceInputStart',{mode,request});
    }
    function click(e){
        const b=e.target.closest?.('[data-voice-action]');if(!b)return;
        e.preventDefault();e.stopPropagation();
        const kind=b.dataset.voiceAction;
        if(!allowed())return;
        if(kind==='indicator'){
            if(state.wake&&activePhase()){
                if(viewMode!=='bumper'||$('side').hidden)glassBumper.open();
                const toggle=$('voiceWakeSwitch');if(toggle){toggle.classList.remove('voiceAttention');void toggle.offsetWidth;toggle.classList.add('voiceAttention');toggle.focus({preventScroll:true});setTimeout(()=>toggle.classList.remove('voiceAttention'),1800);}
            }else {answer=null;host('voiceInputStop',{});}
            return;
        }
        if(kind==='stop'){answer=null;host('voiceInputStop',{});return;}
        if(kind==='setup'){pendingMode=null;setup();return;}
        if(kind==='install'||kind==='import'){pendingMode=null;state.detail='';host('voicePackInstall',{import:kind==='import'});return;}
        if(kind==='installCancel'){host('voicePackCancel',{});return;}
        if(['address','home','chat','wake'].includes(kind))begin(kind);
    }
    function event(message,a){
        if(message==='voiceInputState'){
            if(!allowed())return true;
            // A startup/pack-status reply (request 0) may arrive after an
            // explicit microphone start. It must not retire that live target.
            // Positive replies for already retired targets are equally stale.
            if(target?a.request!==target.request:!!a.request){
                if(!target&&a.request&&a.wake&&!['off','stopping'].includes(a.phase))host('voiceInputStop',{});
                return true;
            }
            const previous=state;state={...state,...a};
            if(!a.detail&&previous.installing&&a.installing)state.detail=previous.detail;
            if(!a.detail&&previous.phase==='off'&&a.phase==='off'&&previous.available===a.available)state.detail=previous.detail;
            if(a.phase==='stopping'||a.phase==='off')answer=null;
            if(a.phase==='wake'&&target)target.cycle=0;
            if(a.phase==='off'){target=null;if(a.detail)toast(a.detail);}
            render();
            if(pendingMode&&!target&&!a.installing&&typeof a.available==='boolean'){
                const requested=pendingMode;pendingMode=null;begin(requested);
            }
            return true;
        }
        if(message==='voiceInputWake'){
            if(!allowed()||!target||target.mode!=='wake'||a.request!==target.request||!Number.isInteger(a.cycle)||a.cycle<=0||a.cycle<= (target.lastCycle||0))return true;
            const wakeTarget=target;wakeTarget.cycle=a.cycle;wakeTarget.lastCycle=a.cycle;answer=null;
            let opened=false,attempts=0;
            const activate=()=>{
                if(target!==wakeTarget||wakeTarget.cycle!==a.cycle||state.phase==='off'||state.phase==='stopping'||!allowed())return;
                if(state.phase==='command'||state.phase==='paused'||state.phase==='wake')return;
                if(++attempts>14){host('voiceWakeCancel',{request:a.request,cycle:a.cycle});return;}
                if(!document.hidden){
                    if(!opened){
                        if(viewMode!=='bumper'||$('side').hidden)glassBumper.open();
                        opened=true;
                    }
                    if(viewMode==='bumper'&&!$('side').hidden&&$('bumperPanel')?.getBoundingClientRect().width>0){
                        host('voiceWakeReady',{request:a.request,cycle:a.cycle});
                        if(state.phase==='command')return;
                    }
                }
                setTimeout(activate,220);
            };
            activate();return true;
        }
        if(message!=='voiceInputResult')return false;
        if(!allowed()||!target||a.request!==target.request||typeof a.text!=='string')return true;
        const text=a.text.trim().slice(0,1000);if(!text)return true;
        if(a.mode==='command'&&target.mode==='wake'){
            // A wake phrase alone never sends a question or runs a command.
            if(text.toLowerCase()==='гоша слушай'||!target.cycle||a.cycle!==target.cycle||a.cycle===target.handledCycle)return true;
            target.handledCycle=a.cycle;
            if(typeof glassBumper!=='undefined'){
                // The chat was already opened before native capture. A user
                // who dismissed it during capture must not have it reopened.
                if(viewMode!=='bumper'||$('side').hidden)return true;
                const field=$('bumperInput');
                if(field&&field.value.trim()){glassBumper.prefill(field.value.trim()+' '+text);toast('Голосовая команда добавлена к черновику. Проверьте и отправьте.');return true;}
                answer={request:target.request,text,started:false,expires:Date.now()+30000};
                dispatching=true;
                try{glassBumper.handle(text,true);}finally{dispatching=false;}
                if(answer&&!answer.started)answer=null;
            }
        }else if(target.tab===activeTabId&&a.mode===target.mode){
            if(a.mode==='chat'&&$('bumperInput')&&!$('side').hidden){
                const input=$('bumperInput');glassBumper.prefill((input.value.trim()?input.value.trim()+' ':'')+text);toast('Голосовой текст готов. Проверьте и отправьте.');
            }else if(a.mode==='address'||a.mode==='home'){
                const input=$(a.mode==='address'?'url':'query');
                if(input&&input.getBoundingClientRect().width>0){
                    input.value=text;input.focus();toast('Распознано. Нажмите Enter для поиска.');
                }
            }
        }
        return true;
    }
    // Only the first answer to this exact accepted wake turn is read aloud.
    // Page/context/screenshot/PDF/translation and confirmation flows remain manual.
    function beginReply(text,intent){
        if(!answer||answer.started||answer.text!==text||
            !['new','navigate','navigateMany','search','switch','settings','history','bookmarks','notes','downloads','reload','back','forward','aboutSite','question','unsupportedNavigation','denied'].includes(intent.type)){
            answer=null;return;
        }
        answer.started=true;answer.kind=intent.type;
    }
    function cancelReply(stop=false){
        if(dispatching&&stop)return;
        if(stop&&state.wake&&target?.cycle&&['waking','command'].includes(state.phase)){
            host('voiceWakeCancel',{request:target.request,cycle:target.cycle});target.cycle=0;
        }
        answer=null;
    }
    function reply(text,speak){
        const a=answer;answer=null;
        if(!a||!a.started||!allowed()||!target||!state.wake||target.request!==a.request||
           Date.now()>a.expires||document.hidden||(!dispatching&&(viewMode!=='bumper'||$('side').hidden)))return;
        let value=String(text||'').trim();
        if(a.kind==='switch')value='Переключил вкладку.';else if(a.kind==='navigate')value='Открываю сайт в новой вкладке.';
        if(value.length>360||/[\d]{6,}|https?:\/\/|[\w.+-]+@[\w.-]+\.[a-z]{2,}|парол|секрет|токен|ключ доступа|код подтверждения/iu.test(value))
            value='Ответ готов. Посмотрите его в чате.';
        if(value)speak(value);
    }
    document.addEventListener('click',click,true);
    document.addEventListener('visibilitychange',()=>{
        if(document.hidden){answer=null;if(state.wake){if(state.phase==='command')cancelReply(true);}else if(activePhase())host('voiceInputStop',{});}
    });
    // If a chrome composition hides the mic indicator, never continue
    // capturing silently. Native lifecycle checks independently stop it.
    setInterval(()=>{
        if(!activePhase()||state.phase==='stopping')return;
        const badge=$('glassVoiceIndicator');
        if(!allowed()||!state.wake&&(document.hidden||!badge||badge.getBoundingClientRect().width<1))host('voiceInputStop',{});
    },500);
    setTimeout(()=>{if(allowed())host('voiceInputStatus',{});render()},120);
    return {event,render,setup,beginReply,cancelReply,reply,isDispatching:()=>dispatching};
})();
