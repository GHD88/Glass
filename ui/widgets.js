'use strict';
const widgetOptions={
    clock:['history','Часы и дата',true],quick:['globe','Быстрые ссылки',true],
    groups:['folder-open','Группы вкладок',true],todo:['check','Задачи пространства',false],
    timer:['zap','Таймер фокусировки',false],weather:['sun','Погода',true],calendar:['calendar','Календарь',true],board:['pencil','Доска заметок',false],glow:['sparkles','Подсветка под курсором',true]
};
const enabledWidget=k=>pref.widgets?.[k]??widgetOptions[k][2];
function widgetSettings(){
    return '<h3>Стартовая страница</h3><div class="settings">'+Object.entries(widgetOptions).filter(([k])=>!incognito||!['weather','calendar','board'].includes(k)).map(([k,[icon,label]])=>
        `<label class="setting">${ico(icon)}<span>${label}</span><input type="checkbox" data-widget="${k}" ${enabledWidget(k)?'checked':''}></label>`).join('')+'</div>';
}
function bindWidgetSettings(){
    $$('[data-widget]').forEach(box=>box.onchange=()=>{
        pref.widgets={...pref.widgets,[box.dataset.widget]:box.checked};
        save();renderWidgets();
    });
}
let widgetTick,deadline=0,remaining=1500,widgetDate='';
function tickWidgets(){
    const now=new Date();
    if(!incognito&&enabledWidget('calendar')&&typeof arcCustom!=='undefined'){
        const day=now.toDateString();if(day!==widgetDate){widgetDate=day;arcCustom.dayChanged()}
    }
    if(!$('today').hidden){
        const time=now.toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit'});
        const date=now.toLocaleDateString('ru-RU',{weekday:'short',day:'numeric',month:'long'});
        if($('today').dataset.time!==time){
            $('today').dataset.time=time;
            $('today').innerHTML=`<b>${time}</b><span>${date}</span>`;
        }
    }
    if(deadline){
        remaining=Math.max(0,Math.ceil((deadline-Date.now())/1000));
        if(!remaining){deadline=0;toast('Время фокусировки закончилось')}
    }
    clearTimeout(widgetTick);
    if(deadline)widgetTick=setTimeout(tickWidgets,Math.max(20,deadline-Date.now()-(remaining-1)*1000));
    else if(!$('today').hidden||(!incognito&&enabledWidget('calendar')))widgetTick=setTimeout(tickWidgets,60000-Date.now()%60000);
    if(!$('countdown'))return;
    const key=remaining+'-'+!!deadline;
    if($('countdown').dataset.state===key)return;
    $('countdown').dataset.state=key;
    $('countdown').textContent=[Math.floor(remaining/60),remaining%60].map(n=>String(n).padStart(2,'0')).join(':');
    $('tickToggle').textContent=deadline?'Пауза':!remaining?'Повторить':remaining===1500?'Старт':'Продолжить';
    $('focusProgress').value=1500-remaining;
}
function renderWidgets(){
    const root=$('widgets'),todo=enabledWidget('todo'),timer=enabledWidget('timer');
    $('home').classList.toggle('home-dashboard',isDesktop&&!incognito);
    for(const [id,key] of [['quick','quick'],['groups','groups'],['today','clock']])$(id).hidden=!enabledWidget(key);
    root.hidden=!todo&&!timer;
    root.innerHTML=(todo?`<section class="glass"><strong>Задачи</strong><small id="todoCount"></small>
        <form id="taskForm"><input aria-label="Новая задача" id="taskText" maxlength="160" placeholder="Добавить задачу" autocomplete="off"><button type="submit" aria-label="Добавить задачу">${ico('plus')}</button></form>
        <div id="taskList"></div></section>`:'')+(timer?`<section class="glass"><strong>Фокус</strong><small>25 минут</small>
        <div class="line"><output id="countdown"></output><button id="tickToggle"></button><button id="tickReset" aria-label="Сбросить таймер" title="Сбросить">${ico('rotate-ccw')}</button></div>
        <progress id="focusProgress" max="1500" value="0"></progress></section>`:'');
    if(timer){
        $('tickToggle').onclick=()=>{
            tickWidgets();
            if(deadline)deadline=0;
            else {remaining=remaining||1500;deadline=Date.now()+remaining*1000}
            tickWidgets();
        };
        $('tickReset').onclick=()=>{deadline=0;remaining=1500;tickWidgets()};
    }else {deadline=0;remaining=1500}
    if(typeof arcCustom!=="undefined"&&!incognito){arcCustom.addWidgets(root);arcCustom.arrange(root)}else arrangeWidgets();
    if(todo){
        const tasks=space().tasks??=[];
        function refresh(){
            $('todoCount').textContent=tasks.length?tasks.filter(t=>t.done).length+' из '+tasks.length:'';
            $('taskList').innerHTML=tasks.map(t=>`<div><label><input type="checkbox" ${t.done?'checked':''}><span>${h(t.text)}</span></label><button aria-label="Удалить задачу">${ico('x')}</button></div>`).join('');
            $$('#taskList>div').forEach((el,i)=>{
                el.querySelector('input').onchange=e=>{tasks[i].done=e.target.checked;save();refresh();$$('#taskList input')[i].focus()};
                el.querySelector('button').onclick=()=>{tasks.splice(i,1);save();refresh();$('taskText').focus()};
            });
        }
        $('taskForm').onsubmit=e=>{
            e.preventDefault();
            const text=$('taskText').value.trim();
            if(!text)return;
            if(tasks.length>=50)return toast('В пространстве уже 50 задач');
            tasks.push({text,done:false});save();refresh();$('taskText').value='';$('taskText').focus();
        };
        refresh();
    }
    $('home').onpointermove=enabledWidget('glow')?e=>{
        if(document.body.classList.contains('still')||e.pointerType!=='mouse')return;
        const card=e.target.closest('.tile,.card,#widgets section,#search');
        if(!card)return;
        const rect=card.getBoundingClientRect();
        card.style.setProperty('--gx',e.clientX-rect.left+'px');
        card.style.setProperty('--gy',e.clientY-rect.top+'px');
    }:null;
    $('home').classList.toggle('shine',enabledWidget('glow'));
    tickWidgets();

}
