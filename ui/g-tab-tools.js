
'use strict';

// G-menu tools are scoped to this window's tab Map, not other Glass windows or apps.
window.glassTabTools=(()=>{
    const soundMode='gTabNoise', duplicateMode='gTabDuplicates', maxClose=25;
    let soundTimer=0, soundKey='', mutePending=new Map();

    function caption(t){return h(t.title||domain(t.uri)||'Вкладка')}
    function show(type,title,icon,body){
        if(!isDesktop||modal==='sessionRecovery')return false;
        if(modal)dismiss();
        dialog(type,title,icon,body);
        return modal===type;
    }
    function audible(t){return !!(t&&!t.home&&!t.config&&t.audio&&!t.muted)}
    function inProgress(t){return !!(t.isLoading||t.pending||t.failure||t.lazy)}
    function protectedTab(id,t){
        return !!(id===activeTabId||t.pinned||t.audio||t.sleeping||pair.includes(id));
    }
    function eligible(id,t){
        return id>0&&t&&!t.home&&!t.config&&!inProgress(t)&&web(t.uri);
    }
    function exactGroups(){
        const groups=new Map();
        for(const [id,t] of tabs){
            if(!eligible(id,t))continue;
            if(!groups.has(t.uri))groups.set(t.uri,[]);
            groups.get(t.uri).push(id);
        }
        const result=[];
        for(const [uri,ids] of groups){
            if(ids.length<2)continue;
            const keep=ids.includes(activeTabId)?activeTabId:ids.find(id=>protectedTab(id,tabs.get(id)))??ids[0];
            const candidates=ids.filter(id=>id!==keep&&!protectedTab(id,tabs.get(id)));
            if(candidates.length)result.push({uri,keep,candidates});
        }
        return result;
    }
    function startSoundPanel(){
        clearInterval(soundTimer);
        mutePending.clear();soundKey='';
        if(!show(soundMode,'Найти, что шумит','volume-2',
            '<div class="gtBody"><p class="gtHint">Только вкладки сайта в этом окне Glass. Другие окна и приложения не проверяются.</p><div id="gtSoundList"></div></div>'))return;
        const render=()=>{
            if(modal!==soundMode){clearInterval(soundTimer);return}
            const list=$('gtSoundList');
            if(!list){clearInterval(soundTimer);return}
            const audibleTabs=[...tabs].filter(([,t])=>audible(t));
            for(const [id,until] of mutePending){
                if(!audible(tabs.get(id))||Date.now()>=until)mutePending.delete(id);
            }
            const signature=JSON.stringify(audibleTabs.map(([id,t])=>[id,t.uri,t.title,mutePending.has(id)]));
            if(signature===soundKey)return;
            soundKey=signature;
            const focused=document.activeElement?.dataset;
            const rows=audibleTabs.map(([id,t])=>
                `<div class="gtRow"><div class="gtSite">${siteMark(t)}<div><strong>${caption(t)}</strong><small>${h(domain(t.uri))}</small></div></div><div class="gtButtons"><button type="button" class="muted" data-gt-open="${id}">Перейти</button><button type="button" class="muted" data-gt-mute="${id}" ${mutePending.has(id)?'disabled':''}>${mutePending.has(id)?'Выключаем…':'Выключить звук'}</button></div></div>`).join('');
            list.innerHTML=rows||'<p class="gtEmpty">Сейчас ни одна вкладка сайта в этом окне не воспроизводит звук.</p>';
            if(focused?.gtOpen)list.querySelector('[data-gt-open="'+Number(focused.gtOpen)+'"]')?.focus({preventScroll:true});
            if(focused?.gtMute){
                (list.querySelector('[data-gt-mute="'+Number(focused.gtMute)+'"]:not(:disabled)')||
                    list.querySelector('[data-gt-open="'+Number(focused.gtMute)+'"]'))?.focus({preventScroll:true});
            }
        };
        $('gtSoundList').addEventListener('click',e=>{
            const button=e.target.closest('button');
            if(!button)return;
            const open=Number(button.dataset.gtOpen), mute=Number(button.dataset.gtMute);
            if(open&&audible(tabs.get(open))){dismiss();switchToTab(open)}
            else if(mute&&audible(tabs.get(mute))&&!mutePending.has(mute)){
                mutePending.set(mute,Date.now()+1500);
                host('mute',{tabId:mute});
                render();
            }
        });
        render();
        soundTimer=setInterval(render,350);
    }
    function startDuplicatesPanel(){
        const groups=incognito?[]:exactGroups();
        const plan=new Map();
        const blocks=groups.map(({uri,keep,candidates})=>{
            const keepTab=tabs.get(keep);
            return `<section class="gtGroup"><div class="gtKeep"><div>${siteMark(keepTab)}<strong title="${h(uri)}">${caption(keepTab)}</strong></div><span>Оставим</span></div><small class="gtUrl" title="${h(uri)}">${h(uri)}</small>${candidates.map(id=>{
                plan.set(id,{uri,keep});
                return `<label class="gtChoice"><input type="checkbox" data-gt-close="${id}"><span>${caption(tabs.get(id))}</span><small>Вкладка ${id}</small></label>`;
            }).join('')}</section>`;
        }).join('');
        const description=incognito
            ?'<p class="gtEmpty">Проверка дубликатов недоступна в инкогнито.</p>'
            :'<div class="gtScroll"'+(blocks?' tabindex="0" aria-label="Список дубликатов"':'')+'><p class="gtHint">Сравниваем полный адрес в этом окне, включая параметры и фрагмент. Активную, закреплённые, звучащие, спящие вкладки и вкладки в «Дуэте» не закрываем.</p>'+
                (blocks?'<div id="gtDupGroups">'+blocks+'</div></div><div class="gtFooter"><span id="gtCount" aria-live="polite">Ничего не выбрано</span><button type="button" class="primary" id="gtConfirmClose" disabled>Закрыть выбранные</button></div>':
                '<p class="gtEmpty">Нет дубликатов, которые можно предложить закрыть.</p></div>');
        if(!show(duplicateMode,'Закрыть дубликаты','copy','<div class="gtBody">'+description+'</div>')||!blocks)return;
        const list=$('gtDupGroups'), apply=$('gtConfirmClose');
        function chosen(){return [...list.querySelectorAll('input:checked')].map(box=>Number(box.dataset.gtClose))}
        list.addEventListener('change',e=>{
            const boxes=chosen();
            if(boxes.length>maxClose&&e.target.checked)e.target.checked=false;
            const count=chosen().length;
            apply.disabled=count===0;
            $('gtCount').textContent=count===0?'Ничего не выбрано':count===maxClose?'Выбрано 25 · максимум за раз':'Выбрано: '+count;
        });
        apply.addEventListener('click',()=>{
            if(incognito||modal!==duplicateMode)return;
            const ids=chosen().slice(0,maxClose).filter(id=>{
                const target=plan.get(id), candidate=tabs.get(id), keeper=tabs.get(target?.keep);
                return target&&eligible(id,candidate)&&eligible(target.keep,keeper)&&
                    candidate.uri===target.uri&&keeper.uri===target.uri&&!protectedTab(id,candidate);
            });
            if(!ids.length){startDuplicatesPanel();toast('Вкладки изменились. Проверьте список ещё раз.');return}
            dismiss();
            for(const id of ids)closeTab(id);
            toast('Закрыто: '+ids.length+'. Вернуть вкладку: Ctrl+Shift+T.');
        });
    }
    return Object.freeze({noise:startSoundPanel,duplicates:startDuplicatesPanel});
})();

