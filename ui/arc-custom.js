'use strict';
// Personal tools are local. Private windows do not read/write these records.
const arcCustom=(()=>{
    const key='glass.personal-tools.1', colors=['#bc9166','#799874','#a98bc3','#709dc7','#cb7894','#c7aa56'], orderKeys=['weather','calendar','todo','timer','board'];
    let siteMarkers=[]; // Volatile origin/date markers; no site message text is kept.
    const blank=()=>({themes:[],events:[],notes:[],notices:[],order:[],weather:null});
    let saved=null, lastRoom, req=0, weatherToken=0, ratesToken=0, forecast=null, rates=null, weatherBusy='',weatherError='',ratesBusy=false,ratesError='',transferStates=new Map(), firstTransfer=true, updateState='';
    const validDate=x=>typeof x==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(x)&&Number.isFinite(Date.parse(x+'T00:00:00'));
    const str=(s,max)=>typeof s==='string'?s.slice(0,max):'', hex=s=>typeof s==='string'&&/^#[a-f0-9]{6}$/i.test(s);
    const clamp=(v,min,max,d)=>Number.isFinite(+v)?Math.max(min,Math.min(max,+v)):d, uid=()=>crypto.randomUUID();
    function themeData(raw){
        const name=Object.hasOwn(themes,raw?.name)?raw.name:defaults.name;
        const t={...defaults,name,bg:Object.hasOwn(themes,raw?.bg)?raw.bg:name,color:hex(raw?.color)?raw.color:themes[name][0]};
        t.mode=['light','dark','auto'].includes(raw?.mode)?raw.mode:'dark';t.surface=['clear','frost','solid'].includes(raw?.surface)?raw.surface:'frost';t.font=validFont(raw?.font);
        t.trans=clamp(raw?.trans,0,95,defaults.trans);t.blur=clamp(raw?.blur,0,100,defaults.blur);t.radius=clamp(raw?.radius,0,32,defaults.radius);
        for(const k of ['motion','searchTint','liquid','live','mono'])t[k]=typeof raw?.[k]==='boolean'?raw[k]:defaults[k];
        for(const k of ['day','night'])t[k]=/^\d{2}:\d{2}$/.test(raw?.[k])?raw[k]:defaults[k];
        return t;
    }
    function model(){
        if(saved)return saved;saved=blank();if(incognito)return saved;
        try{
            const r=JSON.parse(localStorage.getItem(key)||'null');
            if(!r)return saved;
            const list=(k,n)=>(Array.isArray(r[k])?r[k]:[]).slice(0,n).filter(x=>x&&typeof x==='object');
            saved.themes=list('themes',20).filter(x=>str(x.id,64)&&str(x.title,40)&&Object.hasOwn(themes,x.data?.name)).map(x=>({id:str(x.id,64),title:str(x.title,40),data:themeData(x.data)}));
            saved.events=list('events',120).filter(x=>validDate(x.date)&&str(x.title,120)).map(x=>({id:str(x.id,64),title:str(x.title,120),date:x.date,time:/^\d{2}:\d{2}$/.test(x.time)?x.time:''}));
            const noteIds=new Set();
            saved.notes=list('notes',100).filter(x=>str(x.text,2000)).map(x=>{
                let id=str(x.id,64);while(!id||noteIds.has(id))id=uid();
                noteIds.add(id);return {id,text:str(x.text,2000),color:colors.includes(x.color)?x.color:colors[0]};
            });
            saved.notices=list('notices',80).filter(x=>['download','update','service'].includes(x.kind)&&Number.isFinite(x.time)).map(x=>({id:str(x.id,64),kind:x.kind,title:str(x.title,180),time:x.time,read:!!x.read}));
            saved.order=(Array.isArray(r.order)?r.order:[]).filter(k=>orderKeys.includes(k)).slice(0,5);
            if(r.weather&&typeof r.weather.name==='string'&&Number.isFinite(r.weather.lat)&&Math.abs(r.weather.lat)<=90&&Number.isFinite(r.weather.lon)&&Math.abs(r.weather.lon)<=180)saved.weather={name:str(r.weather.name,120),lat:r.weather.lat,lon:r.weather.lon};
        }catch{}
        return saved;
    }
    function persist(){if(incognito)return false;try{localStorage.setItem(key,JSON.stringify(model()));return true}catch{toast('Не удалось сохранить личные инструменты');return false}}
    function effectiveTheme(t){const own=space()?.arcTheme;return !incognito&&isDesktop&&t===pref.theme&&own&&Object.hasOwn(themes,own.name)?themeData(own):t}
    function roomChanged(){if(!incognito&&lastRoom!==space()){lastRoom=space();apply(pref.theme)}}
    const options=(values,current)=>values.map(([id,label])=>'<option value="'+h(id)+'" '+(id===current?'selected':'')+'>'+h(label)+'</option>').join('');
    function themeDialog(){
        const all=model().themes, current=effectiveTheme(pref.theme), sel=(id,vs,v)=>'<select id="'+id+'">'+options(vs,v)+'</select>';
        dialog('arcThemes','Конструктор тем','palette','<div class="arcTool"><p>Соберите тему из фирменных фонов Glass и своих цветов. Применяйте ко всему браузеру или только к этому пространству.</p>'+
        '<form id="arcThemeForm" class="arcFields"><label>Название<input id="arcThemeName" maxlength="40" required value="Моя тема"></label><label>Основа и обои'+sel('arcBase',Object.keys(themes).map(n=>[n,n]),current.bg)+'</label>'+
        '<label>Цвет<input type="color" id="arcColor" value="'+h(current.color)+'"></label><label>Оформление'+sel('arcMode',[['dark','Тёмное'],['light','Светлое'],['auto','По времени']],current.mode)+'</label><label>Материал'+sel('arcSurface',[['clear','Прозрачное стекло'],['frost','Матовое стекло'],['solid','Плотное']],current.surface)+'</label><label>Шрифт'+sel('arcFont',Object.entries(interfaceFonts),validFont(current.font))+'</label>'+
        ['trans','blur','radius'].map((k,i)=>'<label>'+['Прозрачность','Размытие','Скругление'][i]+'<input id="arc_'+k+'" type="range" min="0" max="'+[95,100,32][i]+'" value="'+clamp(current[k],0,[95,100,32][i],defaults[k])+'"></label>').join('')+
        '<div id="arcThemePreview" class="arcThemePreview"><span>GLASS</span><div>Моё пространство</div></div><div class="line"><button class="primary" type="submit">Сохранить</button><button type="button" id="arcThemeGlobal">Общая тема</button><button type="button" id="arcThemeRoom">Только здесь</button></div></form><h3>Мои темы</h3><div id="arcThemeSaved"></div><button id="arcThemeInherit">Вернуть общую тему здесь</button><small>Пользовательские пресеты хранятся на устройстве.</small></div>');
        if(!$('arcThemeForm'))return;
        const value=()=>themeData({...current,name:$('arcBase').value,bg:$('arcBase').value,color:$('arcColor').value,mode:$('arcMode').value,surface:$('arcSurface').value,font:$('arcFont').value,trans:+$('arc_trans').value,blur:+$('arc_blur').value,radius:+$('arc_radius').value});
        const preview=()=>{const t=value(),p=$('arcThemePreview');p.style.setProperty('--arc-demo',t.color);p.style.setProperty('--arc-demo-radius',t.radius+'px');p.style.setProperty('--arc-demo-alpha',1-t.trans/100);p.style.setProperty('--arc-demo-blur',t.blur*.32+'px');p.style.backgroundImage='url('+wallpaperForMode(t.bg,t.mode!=='dark')+')';p.classList.toggle('arcDemoLight',t.mode==='light');p.dataset.surface=t.surface;p.style.fontFamily=t.font==='theme'?(t.name==='Clay'?'Georgia':'Segoe UI'):interfaceFonts[t.font]};
        $('arcThemeForm').oninput=preview;$('arcBase').onchange=()=>{$('arcColor').value=themes[$('arcBase').value][0];preview()};
        const activate=(t,here)=>{if(here)space().arcTheme=themeData(t);else{pref.theme=themeData(t);delete space().arcTheme}save();apply(pref.theme);toast(here?'Тема пространства изменена':'Общая тема изменена')};
        const draw=()=>{$('arcThemeSaved').innerHTML=all.map((x,i)=>'<div class="arcRow"><i style="background:'+x.data.color+'"></i><b>'+h(x.title)+'</b><button data-arc-preset="'+i+'" data-place="global">Общая</button><button data-arc-preset="'+i+'" data-place="room">Здесь</button><button data-arc-delete="'+i+'" aria-label="Удалить тему">×</button></div>').join('')||'<p>Сохранённых тем нет.</p>';
            $$('[data-arc-preset]').forEach(b=>b.onclick=()=>{const p=all[+b.dataset.arcPreset];if(p)activate(p.data,b.dataset.place==='room')});
            $$('[data-arc-delete]').forEach(b=>b.onclick=()=>{all.splice(+b.dataset.arcDelete,1);persist();draw()});
        };
        $('arcThemeForm').onsubmit=e=>{e.preventDefault();const title=$('arcThemeName').value.trim();if(!title)return;const found=all.find(p=>p.title===title);if(found)found.data=value();else{if(all.length>=20)return toast('Уже сохранено 20 тем');all.push({id:uid(),title,data:value()})}persist();draw();toast('Тема сохранена')};
        $('arcThemeGlobal').onclick=()=>activate(value(),false);$('arcThemeRoom').onclick=()=>activate(value(),true);$('arcThemeInherit').onclick=()=>{delete space().arcTheme;save();apply(pref.theme);toast('Общая тема восстановлена')};preview();draw();
    }
    function today(d=new Date()){return [d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-')}
    let miniMonth=null;
    const daysWeek=['Пн','Вт','Ср','Чт','Пт','Сб','Вс'];
    function miniCalendar(){
        const now=new Date(),date=today(now);
        const month=miniMonth||now,y=month.getFullYear(),m=month.getMonth(),off=(new Date(y,m,1).getDay()+6)%7,days=new Date(y,m+1,0).getDate();
        const events=new Set(model().events.map(x=>x.date));
        const labels=daysWeek.map(x=>'<span>'+x+'</span>').join('');
        const cells='<span></span>'.repeat(off)+Array.from({length:days},(_,k)=>{const d=today(new Date(y,m,k+1)),has=events.has(d);return '<button type="button" data-act="arcCalendarDay" data-arg="'+d+'" title="'+h(d+(has?' · есть события':''))+'" aria-label="'+h(d+(has?', есть события':''))+'"'+(d===date?' aria-current="date"':'')+'>'+String(k+1)+(has?'<i></i>':'')+'</button>'}).join('')+'<span></span>'.repeat(42-off-days);
        return '<div class="homeMiniMonth"><button type="button" data-act="arcCalendarShift" data-arg="-1" title="Предыдущий месяц" aria-label="Предыдущий месяц">'+ico('chevron-left')+'</button><b>'+h(month.toLocaleDateString('ru-RU',{month:'long',year:'numeric'}))+'</b><button type="button" data-act="arcCalendarShift" data-arg="1" title="Следующий месяц" aria-label="Следующий месяц">'+ico('chevron-right')+'</button></div><div class="homeMiniCalendar">'+labels+cells+'</div><p class="homeMiniFallback">Весь месяц можно открыть ниже.</p>';
    }
    function dayChanged(){refreshWidget('calendar')}
    function shiftCalendar(arg){const n=Number(arg);if(n!==-1&&n!==1)return;const d=miniMonth||new Date();miniMonth=new Date(d.getFullYear(),d.getMonth()+n,1,12);refreshWidget('calendar');[...document.querySelectorAll('#widgets [data-act=arcCalendarShift]')].find(x=>x.dataset.arg===String(n))?.focus()}
    function eventSummary(){return model().events.filter(x=>x.date>=today()).sort((a,b)=>(a.date+a.time).localeCompare(b.date+b.time)).slice(0,3).map(x=>'<div class="arcBrief"><time>'+h(x.date+(x.time?' · '+x.time:''))+'</time><span>'+h(x.title)+'</span></div>').join('')||'<p>Предстоящих событий нет.</p>'}
    function calendarDialog(selected=today()){
        const items=model().events;let month=new Date(selected.slice(0,7)+'-01T12:00:00');
        dialog('arcCalendar','Календарь','calendar','<div class="arcTool"><div class="arcMonthHead"><button id="arcPrevMonth" aria-label="Предыдущий месяц">‹</button><strong id="arcMonthTitle"></strong><button id="arcNextMonth" aria-label="Следующий месяц">›</button></div><div class="arcCalendarGrid" id="arcCalendarGrid"></div><form id="arcEventForm" class="arcFields"><label>Дата<input id="arcEventDate" type="date" required></label><label>Время<input id="arcEventTime" type="time"></label><label>Событие<input id="arcEventTitle" maxlength="120" required></label><button class="primary">Добавить событие</button></form><div id="arcSchedule"></div><small>Локальные события, без отправки в сеть и системных напоминаний.</small></div>');
        if(!$('arcEventForm'))return;$('arcEventDate').value=selected;
        function draw(){
            const y=month.getFullYear(),m=month.getMonth(),off=(new Date(y,m,1).getDay()+6)%7,days=new Date(y,m+1,0).getDate();
            $('arcMonthTitle').textContent=month.toLocaleDateString('ru-RU',{month:'long',year:'numeric'});
            $('arcCalendarGrid').innerHTML=['Пн','Вт','Ср','Чт','Пт','Сб','Вс'].map(x=>'<span>'+x+'</span>').join('')+'<span></span>'.repeat(off)+Array.from({length:days},(_,k)=>{const d=today(new Date(y,m,k+1)),count=items.filter(x=>x.date===d).length;return '<button data-arc-date="'+d+'" aria-pressed="'+(d===$('arcEventDate').value)+'" title="'+d+'">'+(k+1)+(count?'<i></i>':'')+'</button>'}).join('');
            $$('[data-arc-date]').forEach(b=>b.onclick=()=>{$('arcEventDate').value=b.dataset.arcDate;draw();$('arcEventTitle').focus()});
            $('arcSchedule').innerHTML='<h3>События месяца</h3>'+items.filter(x=>x.date.startsWith(today(month).slice(0,7))).sort((a,b)=>(a.date+a.time).localeCompare(b.date+b.time)).map(x=>'<div class="arcRow"><small>'+h(x.date+(x.time?' · '+x.time:''))+'</small><b>'+h(x.title)+'</b><button data-arc-event="'+h(x.id)+'" aria-label="Удалить событие">×</button></div>').join('');
            $$('[data-arc-event]').forEach(b=>b.onclick=()=>{const i=items.findIndex(x=>x.id===b.dataset.arcEvent);if(i>=0){items.splice(i,1);persist();draw();refreshWidget('calendar')}});
        }
        $('arcPrevMonth').onclick=()=>{month=new Date(month.getFullYear(),month.getMonth()-1,1);draw()};$('arcNextMonth').onclick=()=>{month=new Date(month.getFullYear(),month.getMonth()+1,1);draw()};
        $('arcEventDate').onchange=()=>{const d=$('arcEventDate').value;if(validDate(d)){month=new Date(d.slice(0,7)+'-01T12:00:00');draw()}};
        $('arcEventForm').onsubmit=e=>{e.preventDefault();const date=$('arcEventDate').value,title=$('arcEventTitle').value.trim(),time=$('arcEventTime').value;if(!validDate(date)||!title)return;if(items.length>=120)return toast('Хранится не больше 120 событий');items.push({id:uid(),date,title,time});persist();$('arcEventTitle').value='';draw();refreshWidget('calendar');toast('Событие добавлено')};draw();
    }
    const noteColorNames=['Тёплый','Зелёный','Лиловый','Синий','Розовый','Янтарный'];
    function notesCount(n){return n+' '+(n%100>=11&&n%100<=14?'заметок':n%10===1?'заметка':n%10>=2&&n%10<=4?'заметки':'заметок')}
    function homeBoardHeading(){const n=model().notes.length;return 'Заметки<span class="homeNoteCount" title="'+h(notesCount(n))+'" aria-label="'+h(notesCount(n))+'">'+n+'</span>'}
    function homeBoardPreview(){
        const note=model().notes.at(-1);
        return note?'<button type="button" class="homeNotePreview" data-act="arcBoardEdit" data-arg="'+h(note.id)+'" aria-label="Изменить последнюю заметку" title="Изменить последнюю заметку" style="--note-color:'+note.color+'"><i aria-hidden="true"></i><span>'+h(note.text.slice(0,200))+'</span></button>':
            '<p class="homeNotesEmpty">Пока пусто. Запишите мысль.</p>';
    }
    function commitNotes(next){
        if(incognito)return false;
        const before=model().notes;model().notes=next;
        if(!persist()){model().notes=before;return false}
        refreshWidget('board');return true;
    }
    function boardDialog(editId='',focusComposer=false){
        if(incognito)return;
        let editing='',removeConfirm='';
        dialog('arcBoard','Доска заметок','pencil','<div class="arcBoardLayout">'+
            '<form id="arcBoardForm" class="arcNoteComposer"><div class="arcNoteComposerHead"><label for="arcBoardText" id="arcBoardComposerTitle">Новая заметка</label><span id="arcBoardLength">0 / 2000</span></div>'+
            '<textarea id="arcBoardText" maxlength="2000" required rows="3" placeholder="Идея, список дел, важная мысль…"></textarea>'+
            '<div class="arcNoteComposerTools"><label class="arcNoteColorLabel" for="arcBoardColor"><i aria-hidden="true"></i><span>Цвет</span><select id="arcBoardColor">'+options(colors.map((c,i)=>[c,noteColorNames[i]]),colors[0])+'</select></label><div class="arcNoteSubmitTools"><button type="button" id="arcBoardCancel" hidden>Отмена</button><button type="submit" class="primary" id="arcBoardSave">'+ico('plus')+'Добавить</button></div></div></form>'+
            '<div class="arcNotesToolbar"><div><strong>Карточки</strong><small id="arcBoardCount" role="status"></small></div><label class="arcNoteSearch">'+ico('search')+'<input type="search" id="arcBoardSearch" aria-label="Найти заметку" placeholder="Поиск заметок" maxlength="150"></label></div>'+
            '<div class="arcNotesScroll" id="arcBoardList" tabindex="0" aria-label="Карточки заметок"><div class="arcNotesGrid"></div></div>'+
            '<small class="arcNotesFoot">Хранятся на этом устройстве · обычные заметки Glass отдельно</small></div>');
        if(!$('arcBoardForm'))return;
        const form=$('arcBoardForm'),text=$('arcBoardText'),color=$('arcBoardColor'),list=$('arcBoardList'),grid=list.querySelector('.arcNotesGrid'),search=$('arcBoardSearch');
        const updateComposer=()=>{$('arcBoardLength').textContent=text.value.length+' / 2000';form.style.setProperty('--draft-color',colors.includes(color.value)?color.value:colors[0])};
        function compose(id='',focus=false){
            const entry=model().notes.find(x=>x.id===id);editing=entry?.id||'';
            text.value=entry?.text||'';color.value=entry?.color||colors[0];
            $('arcBoardComposerTitle').textContent=entry?'Редактирование карточки':'Новая заметка';
            $('arcBoardSave').innerHTML=entry?ico('check')+'Сохранить':ico('plus')+'Добавить';
            $('arcBoardCancel').hidden=!entry;updateComposer();draw();
            if(focus)text.focus({preventScroll:true});
        }
        function draw(){
            const items=model().notes,term=search.value.trim().toLocaleLowerCase('ru-RU'),shown=items.slice().reverse().filter(n=>!term||n.text.toLocaleLowerCase('ru-RU').includes(term));
            $('arcBoardCount').textContent=term?'Найдено '+shown.length+' из '+items.length:notesCount(items.length);
            grid.innerHTML=shown.length?shown.map(n=>{
                const label=noteColorNames[colors.indexOf(n.color)]||noteColorNames[0];
                const isRemoving=removeConfirm===n.id;
                return '<article class="arcNoteCard'+(editing===n.id?' arcNoteEditing':'')+'" style="--note-color:'+n.color+'"><div class="arcNoteCardHead"><span><i aria-hidden="true"></i>'+h(label)+'</span>'+(editing===n.id?'<small>Редактируется</small>':'')+'</div><p>'+h(n.text)+'</p>'+
                    (isRemoving?'<div class="arcNoteDeleteAsk"><span>Удалить карточку?</span><button type="button" data-arc-note-confirm="'+h(n.id)+'" class="arcNoteDanger">Удалить</button><button type="button" data-arc-note-cancel="'+h(n.id)+'">Отмена</button></div>':
                    '<div class="arcNoteCardActions"><button type="button" data-arc-note="'+h(n.id)+'">'+ico('pencil')+'Изменить</button><button type="button" data-arc-note-remove="'+h(n.id)+'" class="arcNoteRemove" title="Удалить заметку" aria-label="Удалить заметку">'+ico('trash-2')+'</button></div>')+'</article>';
            }).join(''):'<div class="arcNotesEmpty">'+ico(term?'search':'pencil')+'<strong>'+(term?'Ничего не найдено':'Место для ваших мыслей')+'</strong><p>'+(term?'Попробуйте другой запрос.':'Создайте первую цветную карточку выше.')+'</p>'+(term?'<button type="button" id="arcNotesClearSearch">Сбросить поиск</button>':'<button type="button" id="arcNotesFirst">Написать заметку</button>')+'</div>';
            grid.querySelectorAll('[data-arc-note]').forEach(b=>b.onclick=()=>{removeConfirm='';compose(b.dataset.arcNote,true)});
            grid.querySelectorAll('[data-arc-note-remove]').forEach(b=>b.onclick=()=>{removeConfirm=b.dataset.arcNoteRemove;draw();grid.querySelector('[data-arc-note-confirm]')?.focus({preventScroll:true})});
            grid.querySelectorAll('[data-arc-note-cancel]').forEach(b=>b.onclick=()=>{const id=b.dataset.arcNoteCancel;removeConfirm='';draw();[...grid.querySelectorAll('[data-arc-note-remove]')].find(x=>x.dataset.arcNoteRemove===id)?.focus({preventScroll:true})});
            grid.querySelectorAll('[data-arc-note-confirm]').forEach(b=>b.onclick=()=>{
                const id=b.dataset.arcNoteConfirm,items=model().notes;
                if(!items.some(n=>n.id===id)||!commitNotes(items.filter(n=>n.id!==id)))return;
                removeConfirm='';if(editing===id)compose();else draw();toast('Заметка удалена');
            });
            if($('arcNotesClearSearch'))$('arcNotesClearSearch').onclick=()=>{search.value='';draw();search.focus({preventScroll:true})};
            if($('arcNotesFirst'))$('arcNotesFirst').onclick=()=>text.focus({preventScroll:true});
        }
        text.oninput=updateComposer;color.onchange=updateComposer;
        search.oninput=()=>{removeConfirm='';draw();list.scrollTop=0};
        $('arcBoardCancel').onclick=()=>{removeConfirm='';compose('',true)};
        form.onsubmit=e=>{
            e.preventDefault();const value=text.value.trim(),tint=color.value,items=model().notes;
            if(!value||!colors.includes(tint))return;
            const id=editing;if(id&&!items.some(n=>n.id===id))return compose('',true);
            if(!id&&items.length>=100)return toast('На доске уже 100 заметок');
            const next=id?items.map(n=>n.id===id?{...n,text:value,color:tint}:n):[...items,{id:uid(),text:value,color:tint}];
            if(!commitNotes(next))return;
            removeConfirm='';search.value='';compose('',true);list.scrollTop=0;toast(id?'Изменения сохранены':'Карточка добавлена');
        };
        compose(editId,focusComposer);
    }
    const sourceLinks=Object.freeze({weather:'https://open-meteo.com/',weatherLicense:'https://creativecommons.org/licenses/by/4.0/',weatherTerms:'https://open-meteo.com/en/terms',geonames:'https://www.geonames.org/',cbr:'https://www.cbr.ru/currency_base/daily/'});
    const sourceLink=(k,title)=>'<a class="arcSourceLink" data-arc-source="'+k+'" href="'+sourceLinks[k]+'">'+h(title)+'</a>';
    function conditionText(c){return c===0?'Ясно':c<=3?'Облачно':c<=48?'Туман':c<=57?'Морось':c<=67?'Дождь':c<=77?'Снег':c<=86?'Осадки':c<=99?'Гроза':'Неизвестно'}
    function weatherSymbol(c){return c===0?'☀':c<=3?'☁':c<=48?'≋':c<=67?'☂':c<=77?'❄':c<=86?'☂':'ϟ'}
    function degrees(n){return (n>0?'+':'')+Math.round(n)+'°'}
    function weekDays(value,start){
        if(!Array.isArray(value)||value.length!==7||!validDate(start))return [];
        const date=new Date(start+'T12:00:00Z');
        return value.every((d,i)=>d&&d.date===new Date(+date+i*86400000).toISOString().slice(0,10)&&Number.isFinite(d.min)&&Number.isFinite(d.max)&&d.min>=-120&&d.max<=90&&d.min<=d.max&&Number.isInteger(d.code)&&d.code>=0&&d.code<=99)?value.map(d=>({date:d.date,min:d.min,max:d.max,code:d.code})):[];
    }
    function weatherText(){
        const w=model().weather;
        if(!w)return '<p>Выберите населённый пункт. Геолокация не используется.</p>';
        const status=weatherBusy==='forecast'?'Обновление…':weatherError;
        if(!forecast||forecast.name!==w.name)return '<b>'+h(w.name)+'</b><small>'+sourceLink('geonames','GeoNames')+' · '+sourceLink('weatherLicense','CC BY 4.0')+'</small><p role="status">'+h(status||'Погода пока не обновлена.')+'</p>';
        const c=forecast.code,condition=conditionText(c),week=forecast.days;
        const metrics=[Number.isFinite(forecast.feels)?'Ощущается '+degrees(forecast.feels):'',Number.isFinite(forecast.humidity)?'Влажность '+Math.round(forecast.humidity)+'%':'',Number.isFinite(forecast.wind)?'Ветер '+Math.round(forecast.wind)+' км/ч':''].filter(Boolean).map(x=>'<span>'+h(x)+'</span>').join('');
        const upcoming=week.length?'<h3>Прогноз на 7 дней</h3><div class="homeForecastWeek">'+week.map((d,i)=>'<div class="homeForecastDay"><b>'+h(i===0?'Сегодня':new Date(d.date+'T12:00:00').toLocaleDateString('ru-RU',{weekday:'short',day:'numeric',month:'short'}))+'</b><span title="'+conditionText(d.code)+'" aria-label="'+conditionText(d.code)+'">'+weatherSymbol(d.code)+'</span><span class="homeForecastCondition">'+conditionText(d.code)+'</span><strong>'+degrees(d.max)+'</strong><span>'+degrees(d.min)+'</span></div>').join('')+'</div>':'<p>Прогноз на неделю пока недоступен. Обновите погоду.</p>';
        return '<div class="homeWeatherHeadline"><span aria-hidden="true">'+weatherSymbol(c)+'</span><strong class="arcWeatherTemp">'+h(Math.round(forecast.temp))+' °C</strong></div><span>'+h(w.name)+' · '+condition+'</span><div class="homeWeatherMetrics">'+metrics+'</div>'+upcoming+'<small>'+sourceLink('weather','Open-Meteo')+' · '+sourceLink('geonames','GeoNames')+' · '+sourceLink('weatherLicense','CC BY 4.0')+' · '+h(forecast.time.replace('T',' '))+' (местное время; температура округлена, описание упрощено)</small>'+(status?'<p role="status">'+h(status)+'</p>':'');
    }
    function weatherMini(){
        const w=model().weather,status=weatherBusy==='forecast'?'Обновление…':weatherError;
        if(!w)return '<p>Выберите город</p><small>Без геолокации устройства</small>';
        const f=forecast&&forecast.name===w.name?forecast:null;
        if(!f)return '<span class="homeCity" title="'+h(w.name)+'">'+h(w.name)+'</span><p>'+h(status||'Откройте прогноз')+'</p>';
        return '<div class="homeWeatherHeadline"><span aria-hidden="true">'+weatherSymbol(f.code)+'</span><strong class="arcWeatherTemp">'+Math.round(f.temp)+' °C</strong></div><span class="homeCity" title="'+h(w.name)+'">'+h(w.name)+'</span><small>'+conditionText(f.code)+(f.days.length?' · '+degrees(f.days[0].min)+'…'+degrees(f.days[0].max):'')+'</small><small>'+sourceLink('weather','Open-Meteo')+' · '+sourceLink('geonames','GeoNames')+' · '+sourceLink('weatherLicense','CC BY 4.0')+'</small>'+(status?'<p role="status">'+h(status)+'</p>':'');
    }
    function weatherControls(){
        if($('arcWeatherSearch'))$('arcWeatherSearch').querySelector('button').disabled=!!weatherBusy;
        if($('arcWeatherRefresh'))$('arcWeatherRefresh').disabled=!!weatherBusy||!model().weather;
        if($('arcWeatherResult'))$('arcWeatherResult').innerHTML=weatherText();
        refreshWidget('weather');
    }
    function weatherDialog(){
        dialog('arcWeather','Погода','sun','<div class="arcTool"><div id="arcWeatherResult">'+weatherText()+'</div><p>По явному запросу Open-Meteo получает название города или координаты выбранного города. Glass не запрашивает местоположение устройства. Бесплатный API только для личного некоммерческого использования. '+sourceLink('weatherTerms','Условия использования')+'.</p><form id="arcWeatherSearch" class="arcFields"><label>Город<input id="arcWeatherCity" maxlength="80" required placeholder="Например, Казань"></label><button class="primary" '+(weatherBusy?'disabled':'')+'>Найти город</button></form><div id="arcWeatherMatches">'+(weatherBusy==='places'?'<p role="status">Поиск…</p>':'')+'</div><div class="line"><button id="arcWeatherRefresh" '+(!model().weather||weatherBusy?'disabled':'')+'>Обновить погоду</button><button id="arcWeatherForget" '+(!model().weather?'disabled':'')+'>Забыть город</button></div><small>'+sourceLink('weather','Open-Meteo')+' · '+sourceLink('weatherLicense','CC BY 4.0')+'. Обновление выполняется только по нажатию.</small></div>');
        if(!$('arcWeatherSearch'))return;
        $('arcWeatherSearch').onsubmit=e=>{e.preventDefault();if(weatherBusy)return;const city=$('arcWeatherCity').value.trim();if(!/^[\p{L}\p{M}][\p{L}\p{M} .'\-]{1,79}$/u.test(city))return toast('Введите название населённого пункта');weatherToken=++req;weatherBusy='places';$('arcWeatherMatches').textContent='Поиск…';weatherControls();host('arcWeatherSearch',{token:weatherToken,city})};
        $('arcWeatherRefresh').onclick=refreshForecast;$('arcWeatherForget').onclick=()=>{weatherToken=++req;weatherBusy='';weatherError='';forecast=null;model().weather=null;persist();weatherDialog();refreshWidget('weather')};
    }
    function weekDialog(){weatherDialog();if(model().weather&&!weatherBusy&&!forecast?.days?.length)refreshForecast()}
    function refreshForecast(){const w=model().weather;if(incognito||!w||weatherBusy)return;weatherToken=++req;weatherBusy='forecast';weatherError='';weatherControls();host('arcWeatherCurrent',{token:weatherToken,lat:w.lat,lon:w.lon})}
    function weatherResponse(message,a){
        if(incognito||a.token!==weatherToken)return;
        if(message==='arcWeatherPlaces'){
            if(weatherBusy!=='places')return;
            weatherBusy='';weatherControls();
            if(!$('arcWeatherMatches')||modal!=='arcWeather')return;
            const places=Array.isArray(a.places)?a.places.filter(p=>typeof p?.name==='string'&&Number.isFinite(p.lat)&&Math.abs(p.lat)<=90&&Number.isFinite(p.lon)&&Math.abs(p.lon)<=180).slice(0,8):[];
            $('arcWeatherMatches').innerHTML=places.map((p,i)=>'<button class="row" data-arc-city="'+i+'"><span>'+h(p.name)+'</span><small>'+h(p.region||'')+'</small></button>').join('')+(places.length?'<small>Поиск мест: '+sourceLink('weather','Open-Meteo')+' · '+sourceLink('geonames','GeoNames')+' · '+sourceLink('weatherLicense','CC BY 4.0')+'</small>':'<p role="status">'+h(a.error||'Ничего не найдено')+'</p>');
            $$('[data-arc-city]').forEach(b=>b.onclick=()=>{const p=places[+b.dataset.arcCity];if(!p||weatherBusy)return;model().weather={name:str(p.name+(p.region?' · '+p.region:''),120),lat:p.lat,lon:p.lon};forecast=null;weatherError='';persist();weatherDialog();refreshWidget('weather');refreshForecast()});
        }else if(model().weather&&weatherBusy==='forecast'){
            weatherBusy='';
            if(Number.isFinite(a.temp)&&Number.isFinite(a.code)&&typeof a.time==='string'&&!a.error){forecast={name:model().weather.name,temp:a.temp,code:a.code,time:a.time,days:weekDays(a.days,a.time.slice(0,10)),feels:Number.isFinite(a.feels)&&a.feels>=-120&&a.feels<=90?a.feels:null,humidity:Number.isFinite(a.humidity)&&a.humidity>=0&&a.humidity<=100?a.humidity:null,wind:Number.isFinite(a.wind)&&a.wind>=0&&a.wind<=400?a.wind:null};weatherError=''}
            else weatherError=str(a.error,180)||'Источник погоды недоступен. Повторите позже.';
            weatherControls();
        }
    }
    const units={length:{label:'Длина',values:{'м':1,'км':1000,'см':.01,'мм':.001,'мили':1609.344,'футы':.3048,'дюймы':.0254}},mass:{label:'Масса',values:{'кг':1,'г':.001,'т':1000,'фунты':.45359237,'унции':.028349523125}},volume:{label:'Объём',values:{'л':1,'мл':.001,'м³':1000,'галлоны США':3.785411784}},speed:{label:'Скорость',values:{'м/с':1,'км/ч':1/3.6,'миль/ч':.44704}},data:{label:'Объём данных',values:{'Б':1,'КБ':1000,'МБ':1e6,'ГБ':1e9,'КиБ':1024,'МиБ':2**20,'ГиБ':2**30}},temp:{label:'Температура',values:{'°C':1,'°F':1,'K':1}}};
    function convert(v,f,t,k){
        if(!Number.isFinite(v))return NaN;
        if(k==='temp'){const c=f==='°F'?(v-32)*5/9:f==='K'?v-273.15:v;return c< -273.150000001?NaN:t==='°F'?c*9/5+32:t==='K'?c+273.15:c}
        const m=k==='currency'?rates?.values:units[k]?.values;
        return m&&Object.hasOwn(m,f)&&Object.hasOwn(m,t)?v*m[f]/m[t]:NaN;
    }
    function converter(){
        dialog('arcConvert','Конвертер','sliders-horizontal','<div class="arcTool arcFields"><label>Категория<select id="arcConvertType">'+options(Object.entries(units).map(([k,v])=>[k,v.label]).concat([['currency','Валюты (Банк России)'],['zone','Часовые пояса']]),'length')+'</select></label><div id="arcConvertBody" class="arcFields"></div></div>');
        if(!$('arcConvertType'))return;$('arcConvertType').onchange=drawConverter;drawConverter();
    }
    function loadRates(){
        if(incognito||ratesBusy)return;
        ratesBusy=true;ratesError='';ratesToken=++req;
        const b=$('arcRatesLoad')||$('arcRatesRefresh');
        if(b){b.disabled=true;b.textContent='Загрузка…'}
        if($('arcRatesStatus'))$('arcRatesStatus').textContent='Загрузка официальных курсов…';
        host('arcCurrencyRates',{token:ratesToken});
    }
    function drawConverter(){
        const k=$('arcConvertType')?.value,body=$('arcConvertBody');if(!body)return;
        const oldFrom=$('arcConvertFrom')?.value,oldTo=$('arcConvertTo')?.value,oldValue=$('arcConvertValue')?.value;
        if(k==='zone'){
            const zones=['UTC','Europe/Moscow','Europe/Berlin','Europe/London','Asia/Yekaterinburg','Asia/Novosibirsk','Asia/Vladivostok','Asia/Tokyo','Asia/Dubai','Asia/Kolkata','Asia/Shanghai','America/New_York','America/Los_Angeles','Australia/Sydney'];
            body.innerHTML='<label>Дата и время UTC<input id="arcZoneTime" type="datetime-local" value="'+new Date().toISOString().slice(0,16)+'"></label><label>Часовой пояс результата<select id="arcZoneTarget">'+options(zones.map(z=>[z,z]),'Europe/Moscow')+'</select></label><output id="arcValueOut"></output><small>Системная база часовых поясов с учётом даты.</small>';
            const render=()=>{try{const d=new Date($('arcZoneTime').value+'Z');$('arcValueOut').textContent=new Intl.DateTimeFormat('ru-RU',{timeZone:$('arcZoneTarget').value,dateStyle:'medium',timeStyle:'short'}).format(d)}catch{$('arcValueOut').textContent='Некорректное время'}};
            $('arcZoneTime').oninput=$('arcZoneTarget').onchange=render;render();return;
        }
        if(k==='currency'&&!rates){
            body.innerHTML='<p>Только по вашему запросу Glass загружает официальную таблицу '+sourceLink('cbr','Банка России')+'. Сумма или выбранные валюты не передаются. При отсутствии данных вымышленные значения не показываются.</p><button id="arcRatesLoad" class="primary" '+(incognito||ratesBusy?'disabled':'')+'>'+(ratesBusy?'Загрузка…':'Загрузить курсы')+'</button><p id="arcRatesStatus" role="status">'+h(incognito?'Сетевые запросы конвертера в инкогнито выключены.':ratesError)+'</p>';
            $('arcRatesLoad').onclick=loadRates;return;
        }
        const keys=Object.keys(k==='currency'?rates.values:units[k].values),from=keys.includes(oldFrom)?oldFrom:(k==='currency'?'USD':keys[0]),to=keys.includes(oldTo)&&oldTo!==from?oldTo:(k==='currency'?'RUB':keys.find(x=>x!==from)||keys[0]);
        body.innerHTML='<label>Значение<input id="arcConvertValue" type="number" step="any" value="'+h(oldValue??'1')+'"></label><label>Из<select id="arcConvertFrom">'+options(keys.map(x=>[x,x]),from)+'</select></label><label>В<select id="arcConvertTo">'+options(keys.map(x=>[x,x]),to)+'</select></label><output id="arcValueOut"></output>'+(k==='currency'?'<p><small>'+sourceLink('cbr','Банк России')+', официальный курс на '+h(rates.date)+' · справочное значение, не банковский курс сделки.</small></p><p id="arcRatesStatus" role="status">'+h(ratesBusy?'Загрузка официальных курсов…':ratesError)+'</p><button id="arcRatesRefresh" '+(incognito||ratesBusy?'disabled':'')+'>'+(ratesBusy?'Загрузка…':'Обновить курсы')+'</button>':'');
        const render=()=>{const n=convert($('arcConvertValue').valueAsNumber,$('arcConvertFrom').value,$('arcConvertTo').value,k);$('arcValueOut').textContent=Number.isFinite(n)?Number(n.toPrecision(10)).toLocaleString('ru-RU',{maximumSignificantDigits:10}):'Нет корректного результата'};
        $('arcConvertValue').oninput=$('arcConvertFrom').onchange=$('arcConvertTo').onchange=render;render();
        if($('arcRatesRefresh'))$('arcRatesRefresh').onclick=loadRates;
    }
    function qrDialog(){
        const t=active(),start=t&&!t.home&&!t.config&&web(t.uri)?t.uri:'';
        dialog('arcQr','QR-код ссылки','layout-grid','<form id="arcQrForm" class="arcFields"><label>Адрес сайта<input id="arcQrLink" type="url" required maxlength="1700" value="'+h(start)+'" placeholder="https://example.com"></label><button class="primary">Создать QR-код</button></form><div id="arcQrOutput"></div><p>Код создаётся локально и содержит полный адрес. Не показывайте его другим, если ссылка содержит личные данные или токен.</p>');
        if(!$('arcQrForm'))return;
        const render=()=>{const uri=$('arcQrLink').value.trim();if(!web(uri)||uri.length>1700){$('arcQrOutput').textContent='Введите полный адрес HTTP или HTTPS';return}try{const code=qrcode(0,'M');code.addData(new URL(uri).href,'Byte');code.make();$('arcQrOutput').innerHTML=code.createSvgTag(5)+'<p>'+h(domain(uri))+'</p>'}catch{$('arcQrOutput').textContent='Адрес слишком длинный для QR-кода'}};
        $('arcQrForm').onsubmit=e=>{e.preventDefault();render()};if(start)render();
    }
    function badge(){
        if(incognito)return;const n=model().notices.filter(x=>!x.read).length+siteMarkers.filter(x=>!x.read).length;
        for(const b of $$('[data-act=arcNotifications]')){b.dataset.arcCount=n?String(Math.min(n,99)):'';b.setAttribute('aria-label','Уведомления'+(n?' · '+n+' непрочитанных':''))}
    }
    function addNotice(kind,title){
        if(incognito||!str(title,180))return;const list=model().notices,last=list[0];if(last?.kind===kind&&last?.title===title&&Date.now()-last.time<5000)return;
        list.unshift({id:uid(),kind,title:str(title,180),time:Date.now(),read:false});list.splice(80);persist();badge();if(modal==='arcNotifications'&&$('arcNoticeList'))drawNotices();
    }
    function drawNotices(){
        const box=$('arcNoticeList');if(!box)return;const names={download:'Загрузки',update:'Обновление',service:'Сервисы'};
        const markerHTML=siteMarkers.map(x=>'<article class="arcNotice '+(x.read?'':'unread')+'"><small>Сайт · '+h(new Date(x.time).toLocaleString('ru-RU'))+'</small><p>'+h(x.origin)+'</p><button data-arc-site-notice="'+h(x.id)+'">Открыть вкладку</button></article>').join('');
        box.innerHTML=(markerHTML+model().notices.map(x=>'<article class="arcNotice '+(x.read?'':'unread')+'"><small>'+names[x.kind]+' · '+h(new Date(x.time).toLocaleString('ru-RU'))+'</small><p>'+h(x.title)+'</p><button data-arc-notice="'+h(x.kind)+'">Открыть раздел</button></article>').join(''))||'<p>Новых уведомлений нет.</p>';
        $$('[data-arc-site-notice]').forEach(b=>b.onclick=()=>{const x=siteMarkers.find(x=>x.id===b.dataset.arcSiteNotice);if(x)openSiteNotice(x)});
        $$('[data-arc-notice]').forEach(b=>b.onclick=()=>{const k=b.dataset.arcNotice;dismiss();if(k==='download')act('downloads');else if(k==='update')openConfig('О Glass');else act('gServices')});
    }
    function openSiteNotice(a){
        const t=tabs.get(a.tabId);
        try{if(t&&!t.home&&!t.config&&new URL(t.uri).origin===a.origin){dismiss();switchToTab(a.tabId);return}}catch{}
        toast('Исходная вкладка уже закрыта или изменилась');
    }
    function notifications(){
        dialog('arcNotifications','Уведомления Glass','info','<div class="arcTool"><div class="line"><button id="arcNoticesRead">Отметить прочитанными</button><button id="arcNoticesClear">Очистить</button></div><div id="arcNoticeList"></div><small>Открытые сайты могут показывать уведомления после разрешения. Web Push не поддерживается движком. Здесь только адрес и время до закрытия браузера; сообщения не копируются. Инкогнито не записывается.</small></div>');
        if(!$('arcNoticeList'))return;$('arcNoticesRead').onclick=()=>{model().notices.forEach(x=>x.read=true);siteMarkers.forEach(x=>x.read=true);persist();drawNotices();badge()};$('arcNoticesClear').onclick=()=>{model().notices=[];siteMarkers=[];persist();drawNotices();badge()};drawNotices();
    }
    function observe(message,a){
        if(!isDesktop||!a)return false;
        if(['siteNoticeMarker','siteNoticeClear','siteNoticeOpen'].includes(message)){
            if(incognito)return true;
            if(message==='siteNoticeClear')siteMarkers=[];
            else if(message==='siteNoticeOpen')openSiteNotice(a);
            else if(typeof a.origin==='string'&&a.origin.length<400&&Number.isInteger(a.tabId)&&Number.isFinite(a.time)){
                try{const u=new URL(a.origin);if(u.origin!==a.origin)return true}catch{return true}
                siteMarkers.unshift({id:uid(),origin:a.origin,tabId:a.tabId,time:a.time,read:false});siteMarkers.splice(20);
            }
            badge();if(modal==='arcNotifications'&&$('arcNoticeList'))drawNotices();return true;
        }
        if(message==='arcWeatherPlaces'||message==='arcWeatherData'){weatherResponse(message,a);return true}
        if(message==='arcCurrencyData'){
            if(!incognito&&ratesBusy&&a.token===ratesToken){
                ratesBusy=false;
                const values=a.rates&&typeof a.rates==='object'?Object.fromEntries(Object.entries(a.rates).filter(([k,v])=>/^[A-Z]{3}$/.test(k)&&Number.isFinite(v)&&v>0)):{};
                if(Object.keys(values).length>2&&values.RUB===1&&typeof a.date==='string'&&!a.error){rates={values,date:str(a.date,30)};ratesError=''}
                else ratesError=(str(a.error,180)||'Официальный источник недоступен. Повторите позже.')+(rates?' Показана предыдущая публикация.':'');
                if(modal==='arcConvert'&&$('arcConvertType')?.value==='currency')drawConverter();
            }return true
        }
        if(incognito)return false;
        if(message==='transfers'&&Array.isArray(a.items)){
            const map=new Map();
            for(const t of a.items){if(!Number.isSafeInteger(t.id))continue;const current=t.complete?'done':t.active||t.paused||t.verifying?'active':'stopped',old=transferStates.get(t.id);
                if(!firstTransfer&&old&&old!==current){if(current==='done')addNotice('download','Скачано: '+str(t.name,135));else if(old==='active'&&current==='stopped')addNotice('download','Загрузка остановлена: '+str(t.name,135))}
                else if(!firstTransfer&&!old&&current==='active')addNotice('download','Начата загрузка: '+str(t.name,135));map.set(t.id,current)}
            transferStates=map;firstTransfer=false
        }else if(message==='onlineUpdateState'&&typeof a.status==='string'){if(updateState&&updateState!==a.status&&!a.busy)addNotice('update',a.status);updateState=a.status}
        else if(message==='identityResult'&&typeof glassIdentityFlow!=='undefined'&&glassIdentityFlow&&a.ticket===glassIdentityFlow.ticket&&a.state==='ready')addNotice('service','Авторизация сервиса подтверждена');
        return false;
    }
    function widgetHtml(k){
        switch(k){
        case 'weather':return '<section class="glass arcWidget" data-arc-widget="weather"><strong>Погода</strong><div class="arcWidgetBody">'+weatherMini()+'</div><button data-act="arcWeatherWeek" class="homeWidgetOpen">'+(model().weather?'На 7 дней':'Выбрать город')+ico('chevron-right')+'</button></section>';
        case 'calendar':return '<section class="glass arcWidget" data-arc-widget="calendar"><strong>Календарь</strong><div class="arcWidgetBody">'+miniCalendar()+'</div><button data-act="arcCalendarMonth" class="homeWidgetOpen">Месяц и события'+ico('chevron-right')+'</button></section>';
        case 'board':return '<section class="glass arcWidget" data-arc-widget="board"><strong class="homeNoteHeading">'+homeBoardHeading()+'</strong><div class="arcWidgetBody arcBoardPreview">'+homeBoardPreview()+'</div><div class="homeNoteActions"><button type="button" data-act="arcBoardAdd" class="homeNoteAdd" title="Быстро добавить заметку" aria-label="Быстро добавить заметку">'+ico('plus')+'</button><button type="button" data-act="arcBoard" class="homeWidgetOpen">Открыть доску'+ico('chevron-right')+'</button></div></section>';
        }return '';
    }
    function addWidgets(area){if(incognito)return;for(const k of ['weather','calendar','board'])if(enabledWidget(k))area.insertAdjacentHTML('beforeend',widgetHtml(k));if(area.children.length)area.hidden=false}
    function refreshWidget(k){const body=$('widgets')?.querySelector('[data-arc-widget="'+k+'"] .arcWidgetBody');if(!body)return;const tmp=document.createElement('template');tmp.innerHTML=widgetHtml(k);body.innerHTML=tmp.content.querySelector('.arcWidgetBody').innerHTML;if(k==='weather'){const old=body.parentElement.querySelector('.homeWidgetOpen'),next=tmp.content.querySelector('.homeWidgetOpen');if(old&&next)old.innerHTML=next.innerHTML}else if(k==='board'){const head=body.parentElement.querySelector('.homeNoteHeading');if(head)head.innerHTML=homeBoardHeading()}}
    function arrange(area){
        const cards=[...area.children];if(!cards.length||incognito)return;cards.forEach(c=>{if(!c.dataset.arcWidget)c.dataset.arcWidget=c.querySelector('#taskForm')?'todo':'timer'});
        const order=model().order, rank=k=>order.includes(k)?order.indexOf(k):order.length+orderKeys.indexOf(k);
        cards.sort((a,b)=>!order.length&&pref.timerFirst?(a.dataset.arcWidget==='timer'?-1:b.dataset.arcWidget==='timer'?1:rank(a.dataset.arcWidget)-rank(b.dataset.arcWidget)):rank(a.dataset.arcWidget)-rank(b.dataset.arcWidget));const side=document.createElement('div'),aux=document.createElement('div');side.id='homeSideWidgets';aux.id='homeAuxWidgets';side.className=aux.className='homeWidgetDeck';
        cards.forEach(c=>(['weather','calendar'].includes(c.dataset.arcWidget)?side:aux).append(c));
        side.hidden=!side.children.length;aux.hidden=!aux.children.length;area.append(side,aux);
        const remember=()=>{const visible=[...area.querySelectorAll('section[data-arc-widget]')].map(c=>c.dataset.arcWidget);model().order=visible.concat(orderKeys.filter(k=>!visible.includes(k)));persist()};
        let moving;
        function shift(c,o,after){if(!c||!o||c===o||c.parentElement!==o.parentElement)return;if(after)o.after(c);else o.before(c);remember()}
        for(const c of cards){
            c.querySelectorAll('.grip').forEach(x=>x.remove());const b=document.createElement('button');b.type='button';b.className='grip arcGrip';b.draggable=c.parentElement.children.length>1;b.title='Перетащите виджет внутри блока; стрелки меняют порядок';b.setAttribute('aria-label',b.title);b.textContent='⠿';b.disabled=c.parentElement.children.length<2;
            b.onkeydown=e=>{if(!['ArrowLeft','ArrowUp','ArrowRight','ArrowDown'].includes(e.key))return;e.preventDefault();const prev=['ArrowLeft','ArrowUp'].includes(e.key);shift(c,prev?c.previousElementSibling:c.nextElementSibling,!prev);b.focus()};
            b.onclick=()=>{if(c.nextElementSibling)shift(c,c.nextElementSibling,true);else if(c.previousElementSibling)shift(c,c.previousElementSibling,false);b.focus()};
            b.ondragstart=e=>{moving=c;e.dataTransfer.setData('text/plain','Glass widget');e.dataTransfer.effectAllowed='move';area.classList.add('sorting')};b.ondragend=()=>{moving=null;area.classList.remove('sorting')};
            c.ondragover=e=>{if(moving&&moving!==c&&moving.parentElement===c.parentElement){e.preventDefault();e.dataTransfer.dropEffect='move'}};
            c.ondrop=e=>{if(moving&&moving!==c&&moving.parentElement===c.parentElement){e.preventDefault();const list=[...c.parentElement.children];shift(moving,c,list.indexOf(moving)<list.indexOf(c))}moving=null;area.classList.remove('sorting')};c.prepend(b);
        }
    }
    function actions(){if(!isDesktop)return [];return [...(!incognito?[['arcThemes','palette','Конструктор тем','','','редизайн тема шрифт цвет пространство'],['arcWeather','sun','Погода','','','прогноз город'],['arcCalendar','calendar','Календарь','','','события дата'],['arcBoard','pencil','Доска заметок','','','карточки цветные доска'],['arcNotifications','info','Уведомления','','','загрузки обновления сервисы']]:[]),['arcConvert','sliders-horizontal','Конвертер','','','валюта меры температура timezone часовые пояса'],['arcQr','layout-grid','QR-код ссылки','','','qr код отправить телефон ссылка']]}
    function action(name,arg){if(!isDesktop)return false;if(name==='arcBoardAdd'||name==='arcBoardEdit'){if(!incognito){dismiss();boardDialog(name==='arcBoardEdit'?String(arg):'',true)}return true}if(['arcCalendarDay','arcCalendarShift','arcCalendarMonth','arcWeatherWeek'].includes(name)){if(incognito)return true;if(name==='arcCalendarShift')shiftCalendar(arg);else if(name==='arcCalendarDay'){if(validDate(String(arg))){dismiss();calendarDialog(String(arg))}}else if(name==='arcCalendarMonth'){dismiss();calendarDialog(miniMonth?today(miniMonth):today())}else{dismiss();weekDialog()}return true}const funcs={arcThemes:themeDialog,arcCalendar:calendarDialog,arcBoard:boardDialog,arcWeather:weatherDialog,arcConvert:converter,arcQr:qrDialog,arcNotifications:notifications};if(!Object.hasOwn(funcs,name))return false;if(incognito&&!['arcConvert','arcQr'].includes(name))return true;dismiss();funcs[name]();return true}
    function init(){if(incognito||!isDesktop)return;document.addEventListener('click',e=>{const a=e.target.closest('a[data-arc-source]');if(!a)return;e.preventDefault();const url=Object.hasOwn(sourceLinks,a.dataset.arcSource)?sourceLinks[a.dataset.arcSource]:'';if(url){dismiss();createNewTab(true,url)}},true);const root=$('home')?.querySelector('.top');if(root&&!root.querySelector('[data-act=arcNotifications]'))root.insertAdjacentHTML('beforeend',button('arcNotifications','info','Уведомления','','glass circle arcBell'));badge()}
    return {action,actions,observe,addWidgets,arrange,effectiveTheme,roomChanged,init,convert,themeData,dayChanged};
})();
