'use strict';
// Decode only canonical xn-- labels emitted by URL. Bound loops and
// integers to avoid malicious hostnames exhausting the UI thread.
function glassDecodeIdn(label){
    if(!/^xn--[a-z0-9-]{1,59}$/i.test(label))return '';
    const p=label.slice(4).toLowerCase(),d=p.lastIndexOf('-');
    let out=d<0?[]:Array.from(p.slice(0,d),x=>x.charCodeAt(0)),at=d<0?0:d+1,n=128,i=0,bias=72;
    const digit=x=>x>='a'&&x<='z'?x.charCodeAt(0)-97:x>='0'&&x<='9'?x.charCodeAt(0)-22:36;
    const adapt=(delta,count,first)=>{delta=first?Math.floor(delta/700):Math.floor(delta/2);delta+=Math.floor(delta/count);let k=0;while(delta>455){delta=Math.floor(delta/35);k+=36}return k+Math.floor(36*delta/(delta+38))};
    while(at<p.length){
       const old=i;let w=1;
       for(let k=36;;k+=36){
          if(at>=p.length)return '';
          const v=digit(p[at++]),t=k<=bias?1:k>=bias+26?26:k-bias;
          if(v>=36||i+v*w>0x7fffffff)return '';
          i+=v*w;if(v<t)break;
          if(w*(36-t)>0x7fffffff)return '';w*=36-t;
       }
       const count=out.length+1;bias=adapt(i-old,count,old===0);
       n+=Math.floor(i/count);i%=count;
       if(n>0x10ffff||n>=0xd800&&n<=0xdfff||count>63)return '';
       out.splice(i++,0,n);
    }
    try{return String.fromCodePoint(...out)}catch{return ''}
}
function glassDomainSafety(uri){
    try{
       const u=new URL(uri);
       if(!['http:','https:'].includes(u.protocol)||u.username||u.password)return null;
       let idn=false,mixed=false;
       for(const label of u.hostname.split('.')){
          if(!/^xn--/.test(label))continue;
          idn=true;const decoded=glassDecodeIdn(label);
          const scripts=[/\p{Script=Latin}/u,/\p{Script=Cyrillic}/u,/\p{Script=Greek}/u].filter(re=>re.test(decoded));
          if(scripts.length>1)mixed=true;
       }
       if(mixed)return {host:u.hostname,level:'mixed'};
       // A complete familiar domain embedded inside a different DNS name is
       // an advisory, never a block or a claim that the site is malicious.
       const host=u.hostname.toLowerCase().replace(/\.$/,'');
       const familiar=['google.com','microsoft.com','apple.com','paypal.com','yandex.ru','vk.com','telegram.org','github.com','openai.com'];
       const lookalike=familiar.find(x=>host!==x&&!host.endsWith('.'+x)&&('.'+host+'.').includes('.'+x+'.'));
       if(lookalike)return {host:u.hostname,level:'lookalike',lookalike};
       if(idn)return {host:u.hostname,level:'idn'};
       if(u.protocol==='http:'&&host!=='localhost'&&!/^127\./.test(host)&&host!=='[::1]')return {host:u.hostname,level:'http'};
    }catch{}
    return null;
}
function glassPaintDomainSafety(t){
    const target=$('protocol');if(!target)return;
    target.classList.remove('domainWarning');
    if(t?.failure==='reputation'){target.classList.add('domainWarning');target.innerHTML=ico('shield-off');target.title='Переход остановлен по локальному списку предупреждений';return;}
    if(t?.home||t?.config)return;
    const risk=glassDomainSafety(t?.pending||t?.uri||'');
    if(!risk)return;
    const warning=risk.level==='mixed'||risk.level==='lookalike';
    const message=risk.level==='mixed'?'Проверьте адрес: домен смешивает разные алфавиты. Это может быть имитация другого сайта.':
        risk.level==='lookalike'?'Проверьте адрес: '+risk.lookalike+' является частью другого домена, а не адресом этого сервиса.':
        risk.level==='http'?'Незашифрованное HTTP-соединение. Не вводите пароли или платёжные данные.':'Международный домен. Проверьте адрес.';
    target.title+=(target.title?' · ':'')+message+' '+risk.host;
    if(warning){
       target.classList.add('domainWarning');
       target.innerHTML=ico('shield-off');
    }
}
function glassGeneratorDialog(){
    dialog('passwordGenerate','Генератор паролей','lock-keyhole',
        '<p>Пароль создаётся криптографическим генератором на этом устройстве. Он не сохраняется автоматически.</p><label class="setting">Длина<select id="generatedLength"><option>16</option><option selected>20</option><option>24</option><option>32</option><option>48</option><option>64</option></select></label><div class="passwordGenerator"><input id="generatedSecret" readonly type="password" aria-label="Созданный пароль" autocomplete="off" spellcheck="false"><button type="button" id="generatedReveal" class="secondary">Показать</button></div><div class="welcomeActions"><button type="button" id="generatedRefresh" class="secondary">Создать новый</button><button type="button" id="generatedCopy" class="primary">Копировать</button></div><p id="generatedState" role="status"></p>');
    const input=$('generatedSecret'),state=$('generatedState'),length=$('generatedLength');
    if(!input||!state||!length)return;
    const generate=()=>{try{input.value=glassPasswordGenerate(+length.value);input.type='password';$('generatedReveal').textContent='Показать';state.textContent='Пароль готов.'}catch{input.value='';state.textContent='Не удалось создать пароль.'}};
    $('generatedReveal').onclick=()=>{input.type=input.type==='password'?'text':'password';$('generatedReveal').textContent=input.type==='password'?'Показать':'Скрыть'};
    $('generatedCopy').onclick=async()=>{if(!input.value)return;try{await navigator.clipboard.writeText(input.value);if(input.isConnected)state.textContent='Скопировано. Удалите пароль из буфера обмена после вставки.'}catch{if(input.isConnected){input.type='text';input.focus();input.select();state.textContent='Нажмите Ctrl+C для копирования.'}}};
    $('generatedRefresh').onclick=generate;length.onchange=generate;generate();
}
function comfortSettings(){
    const opt=pref.pc;
    const toggle=(key,name,icon)=>row('formToggle',icon,name,key,opt[key]?'Вкл.':'Выкл.');
    return glassProfileSecuritySettings()+(incognito?'':`<h3>Пароли и формы</h3><div class="settings">
        ${toggle('logins','Предлагать сохранение паролей WebView2','lock-keyhole')}
        ${toggle('forms','Автозаполнение личных данных в формах','file')}
        ${row('passwordAuditToggle','shield-check','Автоматическая проверка паролей Glass','',opt.passwordAudit!==false?'Вкл.':'Выкл.')}
        ${row('passwordOpen','lock-keyhole','Менеджер и импорт паролей Glass')}
        ${row('passwordGenerate','lock-keyhole','Генератор паролей')}
        ${row('formClear','trash-2','Удалить сохранённые пароли','logins')}
        ${row('formClear','trash-2','Очистить автозаполнение','forms')}</div>
        <p>Личные данные и встроенные пароли хранятся в профиле WebView2. Отключение сохранения паролей не удаляет ранее сохранённые записи и не запрещает их заполнение. Встроенное автозаполнение WebView2 не включает карты; отдельный локальный менеджер Glass требует PIN и отдельного подтверждения. Проверка повторов и слабых паролей работает только в отдельном хранилище Glass. Чтобы исключить сайт из сохранения, откройте его разрешения. В инкогнито сохранение отключено.</p>`)+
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
    if(glassProfileSecurityAction(action))return true;
    const t=active(),opt=pref.pc;
    switch(action){
    case 'passwordGenerate':glassGeneratorDialog();break;
    case 'passwordOpen':if(!incognito)openConfig('Облачная синхронизация');break;
    case 'passwordAuditToggle':if(!incognito){opt.passwordAudit=opt.passwordAudit===false;save(false);renderConfig()}break;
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
