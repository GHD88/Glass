'use strict';
function comfortSettings(){
    const opt=pref.pc;
    const toggle=(key,name,icon)=>row('formToggle',icon,name,key,opt[key]?'Вкл.':'Выкл.');
    return (incognito?'':`<h3>Пароли и формы</h3><div class="settings">
        ${toggle('logins','Предлагать сохранение паролей','lock-keyhole')}
        ${toggle('forms','Автозаполнение форм','file')}
        ${row('formClear','trash-2','Удалить сохранённые пароли','logins')}
        ${row('formClear','trash-2','Очистить автозаполнение','forms')}</div>
        <p>Данные хранятся в профиле WebView2. Чтобы исключить сайт, нажмите замок слева от адреса. В инкогнито сохранение отключено.</p>`)+
        `<h3>Фильтр сайтов</h3><p>Запретить загрузку ресурсов с домена и его поддоменов. Прямой переход на сайт останется доступен. Изменения вступят в силу после обновления страницы.</p>
        <form id="denyForm"><input type="text" aria-label="Домен для блокировки" placeholder="ads.example.com" maxlength="255" required><button class="primary">Добавить</button></form>
        ${(opt.denied||[]).map((name,i)=>row('allowResource','shield-off',name,i,'Убрать')).join('')}`;
}
function bindDeny(){
    const f=$('denyForm');if(!f)return;
    f.onsubmit=e=>{
        e.preventDefault();
        const raw=f.elements[0].value.trim().toLowerCase().replace(/^https?:\/\//,'').replace(/\/$/,'');
        let name;
        try{name=new URL('https://'+raw).hostname.replace(/\.$/,'')}catch{}
        if(!name||!name.includes('.')||/[^a-z0-9.-]/.test(name)||name.split('.').some(p=>!p||p.startsWith('-')||p.endsWith('-'))||/[\s/@:?#]/.test(raw))return toast('Укажите домен без пути и порта');
        const list=pref.pc.denied??=[];
        if(list.includes(name))return toast('Домен уже в списке');
        if(list.length>=500)return toast('Достигнут лимит в 500 доменов');
        list.push(name);save();syncOptions();renderConfig();$('denyForm').elements[0].focus();
        if(!pref.pc.filter)toast('Чтобы применить правила, включите фильтр');
    };
}
function comfortAction(action,arg){
    const t=active(),opt=pref.pc;
    switch(action){
    case 'formToggle':
        if(incognito||!['forms','logins'].includes(arg))break;
        opt[arg]=!opt[arg];save();syncOptions();renderConfig();break;
    case 'formClear':
        if(incognito)break;
        confirmAction(arg==='logins'?'Удалить все сохранённые пароли?':'Удалить данные автозаполнения?','Действие затронет все сайты этого профиля Glass. Отменить удаление нельзя.',()=>host('clearForms',{passwords:arg==='logins'}));break;
    case 'allowResource':opt.denied.splice(+arg,1);save();syncOptions();renderConfig();break;
    case 'article':case 'floatVideo':
        if(modal==='article'&&action==='article'){dismiss();break}
        dismiss();
        if(t.home||t.config||t.isLoading||t.lazy||!web(t.uri)){toast('Откройте страницу и дождитесь её загрузки');break}
        if(action==='floatVideo'){if($('left').hidden)hideAssistant();host('floatVideo',{tabId:activeTabId});break}
        dialog('article','Режим чтения','book-open-text','<p>Загружаю текст…</p>');
        $('dialog').dataset.tab=activeTabId;
        host('readArticle',{tabId:activeTabId,uri:t.uri,token:++readId});break;
    case 'readComplete':
        if(!book)break;
        dismiss();dialog('article',book.uri?'Режим чтения':'Документ','book-open-text','');
        displayArticle(book.title,book.uri,book.parts,book.translations,book.language,book.cut);break;
    case 'translateNow':dismiss();act('pageRead');break;
    default:return false;
    }
    return true;
}
function articleEvent(type,a){
    if(modal!=='article'||a.token!==readId||!['articleWords','readingError'].includes(type))return false;
    if(type==='readingError'||!a.text||a.uri!==active().uri||+$('dialog').dataset.tab!==activeTabId){
        dismiss();toast('Текст страницы недоступен');return true;
    }
    displayArticle(active().title,a.uri,[a.text.slice(0,250000)],[],null,a.text.length>250000);
    return true;
}
function displayArticle(title,uri,parts,translations,language,cut=false){
    const full=translations.length===parts.length;
    const opts=pref.reader??={size:20,paper:'auto',font:'serif'};
    const root=$('dialog').querySelector('.content');
    const words=parts.join(' ').trim().split(/\s+/).length;
    root.innerHTML=`<div class="readBar">
        <button id="smaller" aria-label="Уменьшить шрифт">А−</button><span id="points"></span><button id="larger" aria-label="Увеличить шрифт">А+</button>
        <select id="typeface" aria-label="Шрифт"><option value="serif">Книжный</option><option value="sans">Обычный</option></select>
        <select id="paper" aria-label="Фон чтения"><option value="auto">По теме</option><option value="cream">Бумага</option><option value="ink">Ночь</option></select>
        ${full?'<select id="parallel" aria-label="Режим перевода"><option value="both">Оригинал и перевод</option><option value="translated">Перевод</option><option value="original">Оригинал</option></select>':uri===active().uri&&uri?'<button data-act="translateNow">'+ico('languages')+'Перевести</button>':''}
    </div><div id="paperScroll" tabindex="0"><article id="paperText">
        <div class="readMeta">${h(uri?domain(uri):'Документ')}　·　${Math.max(1,Math.ceil(words/210))} мин чтения${cut?'　·　Текст сокращён':''}</div>
        <h1>${h(title)}</h1>
        ${full?`<div class="labels"><b>Оригинал</b><b>Перевод · ${h(language)}</b></div>`:''}
        ${parts.map((text,i)=>{
            const clean=i===0&&text.split('\n')[0].trim()===title?text.slice(title.length).trim():text;
            return `<div class="passage"><div dir="auto">${h(clean||text)}</div>${full?`<div dir="auto">${h(translations[i])}</div>`:''}</div>`
        }).join('')}
    </article></div>`;
    function paint(){
        $('points').textContent=opts.size;
        $('paperText').style.fontSize=opts.size+'px';
        $('paperText').dataset.font=opts.font;
        $('paperScroll').dataset.paper=opts.paper;
        $('paperText').dataset.view=$('parallel')?.value||'original';
        $('smaller').disabled=opts.size<=15;$('larger').disabled=opts.size>=32;
    }
    $('smaller').onclick=()=>{opts.size--;paint();save()};
    $('larger').onclick=()=>{opts.size++;paint();save()};
    $('paper').value=opts.paper;$('typeface').value=opts.font;
    $('paper').onchange=e=>{opts.paper=e.target.value;paint();save()};
    $('typeface').onchange=e=>{opts.font=e.target.value;paint();save()};
    if(full)$('parallel').onchange=paint;
    paint();$('paperScroll').focus();trackArticle(uri);
    const back=$('dialog').querySelector('.dialogHead [data-act=dismiss]');
    back.textContent='Назад к странице';back.title='F9 / Esc';back.classList.add('readerBack');
}
