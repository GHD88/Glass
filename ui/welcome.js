'use strict';
const firstGlassRun=(()=>{
    try{return isDesktop&&!incognito&&!additional&&['glass.v1','glass.good',sessionKey,'glass.welcome'].every(k=>localStorage.getItem(k)===null)}
    catch{return false}
})();
function welcome(){
    try{localStorage.setItem('glass.welcome','1')}catch{}
    const logo=document.querySelector('.word svg').outerHTML.replace('id="t"','id="welcomeTint"').replaceAll('#t)','#welcomeTint)');
    dialog('welcome','Добро пожаловать в Glass','sparkles',`
        <div class="welcomeArt">${logo}</div>
        <div class="welcomeActions"><button id="createAccount" class="secondary">Создать аккаунт</button><button id="loginAccount" class="secondary">Войти</button></div>
        <h3>Выберите тему</h3>
        <div class="welcomeThemes">${Object.keys(themes).map(name=>`<button data-theme-choice="${name}" aria-pressed="${pref.theme.name===name}"><span style="background-image:url(${wallpaper(name)})">${ico('check')}</span>${name}</button>`).join('')}</div>
        <label class="setting">Поиск по умолчанию<select id="welcomeEngine">${Object.keys(engines).map(n=>`<option>${n}</option>`).join('')}</select></label>
        <div class="welcomeActions"><button id="welcomeImport" class="secondary">Перенести данные</button><button class="primary" data-act="dismiss">${glassLogin?'Начать':'Продолжить без входа'}</button></div>`);
    $('createAccount').onclick=()=>accountPanel(true,true);
    $('loginAccount').onclick=()=>accountPanel(false,true);
    if(glassLogin){$('createAccount').textContent=glassLogin;$('loginAccount').hidden=true}
    const buttons=document.querySelectorAll('[data-theme-choice]');
    for(const b of buttons)b.onclick=()=>{
        const name=b.dataset.themeChoice;
        Object.assign(pref.theme,{name,bg:name,color:themes[name][0]});
        delete pref.theme.image;
        apply(pref.theme);save();drawHome();
        for(const item of buttons)item.setAttribute('aria-pressed',String(item===b));
    };
    $('welcomeEngine').value=pref.engine;
    $('welcomeEngine').onchange=e=>{pref.engine=e.target.value;save();drawHome()};
    $('welcomeImport').onclick=()=>{
        profileToken++;
        dialog('welcome','Закладки и история','file-up',`<div class="extraPage">${transferPanel()}</div>
            <p>Перед добавлением вы увидите список для проверки. Перенос также доступен в настройках в разделе «Перенос данных».</p>
            <div class="welcomeActions"><button id="welcomeBack">Назад</button><button class="primary" data-act="dismiss">Готово</button></div>`);
        $('welcomeBack').onclick=welcome;
        $('transferFile').onchange=e=>previewTransfer(e.target.files[0]);
        host('profiles');
    };
}

let glassLogin='',returnWelcome=false,glassOrigin='',loginPhrase='',loginAttempt=null,accountBusy=false;
function updateProfileButton(){
    const b=$('profileButton');if(!b)return;
    b.hidden=incognito;
    b.innerHTML=glassLogin?'<span class="profileAvatar">'+h(Array.from(glassLogin)[0].toUpperCase())+'</span>':ico('user-round');
    b.title=glassLogin?'Аккаунт · '+glassLogin:'Аккаунт Glass';
    b.setAttribute('aria-label',b.title);
}
function profileMenu(){
    if(incognito)return;
    const signed=!!glassLogin;
    dialog('profileMenu','Аккаунт Glass','user-round',
        '<div class="profileSummary"><span class="profileAvatar">'+(signed?h(Array.from(glassLogin)[0].toUpperCase()):ico('user-round'))+'</span>'+
        '<strong>'+h(glassLogin||'Ваш профиль')+'</strong><p id="profileCloudState">'+h(signed?glassCloud.statusText():'Войдите, чтобы синхронизировать данные между устройствами.')+'</p>'+
        '<button class="primary" data-act="glassAccount">'+(signed?'Управление аккаунтом':'Войти или создать аккаунт')+'</button></div>'+
        row('section','lock-keyhole','Пароли и параметры сайтов','Сайты')+
        row('spaces','layers','Пространства','',''+space().title)+
        row('settings','settings','Настройки Glass')+
        row('feedback','message-circle','Обратная связь')+
        (signed?row('glassAccount','user-round','Синхронизация и выход'):''));
}
let feedbackId=0;
function feedbackDialog(){
    const id=++feedbackId;
    dialog('feedback','Обратная связь','message-circle',`
        <form id="feedbackForm" class="feedbackForm">
          <p>Буду благодарен за сообщения об ошибках и предложения. Постараюсь исправить всё, что мешает пользоваться Glass.</p>
          <label>Ваше сообщение<textarea required maxlength="2500" rows="5" placeholder="Что произошло?"></textarea></label>
          <label>Скриншот (до 4 МБ)<input type="file" accept="image/png,image/jpeg,image/webp"></label>
          <small>Сообщение и выбранное изображение будут отправлены на goshabamper@dotmail.com.</small>
          <p id="feedbackStatus" role="status"></p><button class="primary" type="submit">Отправить отзыв</button>
        </form>`);
    const form=$('feedbackForm'),button=form.querySelector('button');
    form.onsubmit=async e=>{
        e.preventDefault();
        const text=form.querySelector('textarea').value.trim(),file=form.querySelector('input').files[0];
        if(!text)return;
        if(file&&(file.size>4194304||!['image/png','image/jpeg','image/webp'].includes(file.type))){
            $('feedbackStatus').textContent='Выберите PNG, JPEG или WebP до 4 МБ.';return;
        }
        button.disabled=true;$('feedbackStatus').textContent='Отправляем…';
        try{
            const image=file?await new Promise((resolve,reject)=>{
                const reader=new FileReader();reader.onload=()=>resolve(reader.result);reader.onerror=reject;reader.readAsDataURL(file);
            }):null;
            if(id!==feedbackId||!form.isConnected)return;
            host('sendFeedback',{id,text,image});
        }catch{
            if(form.isConnected){button.disabled=false;$('feedbackStatus').textContent='Не удалось прочитать изображение.'}
        }
    };
}
function feedbackReply(a){
    if(a.id!==feedbackId||!$('feedbackForm'))return;
    const form=$('feedbackForm');
    if(a.ok){form.reset();$('feedbackStatus').textContent='Спасибо! Отзыв отправлен.'}
    else $('feedbackStatus').textContent=a.status===429?'Слишком много запросов. Попробуйте позже.':'Не удалось отправить отзыв. Повторите позже.';
    form.querySelector('button').disabled=false;
}
function accountPanel(register=false,first=false){
    if(incognito)return;
    returnWelcome=first;
    dialog('welcome',glassLogin?'Аккаунт · '+glassLogin:register?'Создать аккаунт Glass':'Войти в Glass','user-round',`
      <div class="welcomeArt"><img src="glass.svg" width="56" alt=""></div>
      ${glassLogin?`<p>Сервер · ${h(glassOrigin)}</p><section id="vault"></section>
      <button class="secondary" data-account="logout">Выйти</button>`:`
      <p>После входа Glass автоматически синхронизирует данные аккаунта.</p>
      <p>Ваш аккаунт работает через официальный сервер Glass.</p>
      <form id="accountForm"><label class="setting">Логин<input required autocomplete="username" maxlength="32" pattern="[a-zA-Z0-9._\\-]{3,32}" placeholder="3–32 латинских символа"></label>
      <label class="setting">Пароль<input required type="password" minlength="12" maxlength="128" autocomplete="${register?'new':'current'}-password" placeholder="Минимум 12 символов"></label>
      <div class="welcomeActions"><button type="button" class="secondary" id="changeLogin">${register?'Уже есть аккаунт':'Создать аккаунт'}</button><button class="primary" type="submit">${register?'Создать':'Войти'}</button></div></form>`}
      <p role="status" id="accountStatus"></p><button id="returnSetup" class="secondary">${first?'Вернуться к настройке':'Готово'}</button>`);
    $('returnSetup').onclick=()=>first?welcome():dismiss();
    function send(args){$('accountStatus').textContent='Подключение…';host('account',args)}
    if(!glassLogin){
        $('changeLogin').onclick=()=>accountPanel(!register,first);
        if(accountBusy){
            $('accountForm').querySelector('[type=submit]').disabled=true;
            $('accountStatus').textContent='Подключение…';
        }
        $('accountForm').onsubmit=async e=>{
            e.preventDefault();if(accountBusy)return;
            const form=e.target,[u,p]=form.querySelectorAll('input');
            const button=form.querySelector('[type=submit]');
            accountBusy=true;button.disabled=true;
            $('accountStatus').textContent='Подключение…';
            loginPhrase=p.value;
            const login=u.value.toLowerCase();
            const action=register?'register':'login';
            try{
                const material=await crypto.subtle.importKey('raw',new TextEncoder().encode(loginPhrase),'PBKDF2',false,['deriveBits']);
                const derived=await crypto.subtle.deriveBits({name:'PBKDF2',salt:new TextEncoder().encode('Glass/account/v2/'+login),iterations:600000,hash:'SHA-256'},material,256);
                const password=Array.from(new Uint8Array(derived),b=>b.toString(16).padStart(2,'0')).join('');
                loginAttempt={action,login};
                host('account',{...loginAttempt,password});p.value='';
            }catch{
                accountBusy=false;loginPhrase='';loginAttempt=null;
                if($('accountStatus'))$('accountStatus').textContent='Не удалось подготовить безопасное подключение. Повторите вход.';
                const submit=$('accountForm')?.querySelector('[type=submit]');if(submit)submit.disabled=false;
            }
        }
    }else{
        glassCloud.render();
        document.querySelector('[data-account="logout"]').onclick=e=>{e.currentTarget.disabled=true;glassCloud.stop();send({action:'logout'})};
    }
}
function accountReply(a){
    if(['pull','push','historyIndex'].includes(a.action)){glassCloud.reply(a);return}
    if(a.action==='login'&&a.status===401&&loginAttempt&&loginPhrase){
        const retry=loginAttempt;loginAttempt=null;
        host('account',{...retry,password:loginPhrase});return;
    }
    accountBusy=false;
    if(a.action==='logout'||a.status===401)glassLogin='';
    if(a.status===200&&a.login){
        glassLogin=a.login;glassOrigin=a.server;
    }
    updateProfileButton();
    if(a.status===200&&a.login){
        const phrase=loginPhrase;
        loginPhrase='';loginAttempt=null;
        if($('accountStatus'))accountPanel(false,returnWelcome);
        if(phrase)glassCloud.enable(phrase);
        return;
    }
    if(a.status!==200){loginPhrase='';loginAttempt=null}
    if(!$('accountStatus'))return;
    if(a.action==='logout'){accountPanel(false,returnWelcome);return}
    if(a.status!==200){
        const submit=$('accountForm')?.querySelector('[type=submit]');if(submit)submit.disabled=false;
        $('accountStatus').textContent=({400:'Проверьте логин и пароль. Логин должен содержать 3–32 латинских символа, цифры, точку, дефис или подчёркивание.',401:'Проверьте логин и пароль или войдите снова.',409:'Этот логин занят.',429:'Сервер занят. Повторите через минуту.',413:'Копия слишком большая.'})[a.status]||'Нет подключения к серверу Glass. Можно продолжить без входа.';return
    }
    if(a.action==='save'){$('accountStatus').textContent='Копия сохранена.';return}
    const d=a.data;
    const valid=arr=>Array.isArray(arr)&&arr.every(l=>typeof l?.title==='string'&&typeof l.uri==='string'&&web(l.uri));
    if(!d||!Object.hasOwn(themes,d.theme)||!Object.hasOwn(engines,d.engine)||!valid(d.quick)||!Array.isArray(d.groups)||!d.groups.every(g=>typeof g?.title==='string'&&valid(g.links))){$('accountStatus').textContent='Нет подходящей копии.';return}
    confirmAction('Восстановить копию?','Тема, поиск, ярлыки и группы текущего пространства будут заменены.',()=>{
        const parse=arr=>arr.map(({title,uri})=>({title,uri}));
        space().quick=parse(d.quick);space().groups=d.groups.map(g=>({title:g.title,icon:'folder',links:parse(g.links)}));
        pref.engine=d.engine;Object.assign(pref.theme,{name:d.theme,bg:d.theme,color:themes[d.theme][0]});delete pref.theme.image;
        apply(pref.theme);changed();
    });
}
