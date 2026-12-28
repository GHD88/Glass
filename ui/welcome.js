'use strict';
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
    $('dialog').classList.add('welcomeSetup');
    const fitSetup=()=>{
        const dlg=$('dialog'),content=dlg.querySelector('.content');
        if(!dlg.classList.contains('welcomeSetup')||!content)return;
        dlg.classList.remove('welcomeSetupFit','welcomeSetupTight');
        if(content.scrollHeight>content.clientHeight+1)dlg.classList.add('welcomeSetupTight');
        dlg.classList.toggle('welcomeSetupFit',content.scrollHeight<=content.clientHeight+1);
    };
    fitSetup();requestAnimationFrame(fitSetup);
    const resize=()=>{if(!$('dialog').classList.contains('welcomeSetup'))window.removeEventListener('resize',resize);else fitSetup()};
    window.addEventListener('resize',resize);
    $('createAccount').onclick=()=>accountPanel(true,true);
    $('loginAccount').onclick=()=>accountPanel(false,true);
    if(glassLogin){$('createAccount').textContent=profileDisplayName();$('loginAccount').hidden=true}
    const buttons=document.querySelectorAll('[data-theme-choice]');
    for(const b of buttons)b.onclick=()=>{
        const name=b.dataset.themeChoice;
        chooseTheme(pref.theme,name);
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

function profileNameKey(login=glassLogin){
    return 'glass.profile.name.v1.'+(login?encodeURIComponent(login):'@guest');
}
function cleanProfileName(value){
    if(typeof value!=='string')return null;
    const name=value.normalize('NFC').trim();
    if(name.length>48||/[\u0000-\u001f\u007f-\u009f\u202a-\u202e\u2066-\u2069]/u.test(name))return null;
    return name;
}
function localProfileName(login=glassLogin){
    if(incognito)return '';
    try{return cleanProfileName(localStorage.getItem(profileNameKey(login)))||''}catch{return ''}
}
function profileDisplayName(login=glassLogin){
    return localProfileName(login)||(login&& !/^g_[0-9a-f]{28}$/.test(login)?login:login?'Профиль Glass':'Ваш профиль');
}
function bindProfileName(){
    const form=$('glassProfileNameForm'),input=$('glassProfileNameInput'),status=$('glassProfileNameStatus');
    if(!form||!input||!status||incognito)return;
    const owner=glassLogin,key=profileNameKey(owner);
    form.onsubmit=e=>{
        e.preventDefault();
        if(!form.isConnected||owner!==glassLogin||incognito)return;
        const name=cleanProfileName(input.value);
        if(name===null){status.textContent='Имя должно содержать не более 48 символов без управляющих знаков.';return}
        try{
            if(name)localStorage.setItem(key,name);else localStorage.removeItem(key);
            input.value=name;
            glassCloud.notifyLocalChange?.();
            refreshProfileIdentity();
            status.textContent=name?'Имя профиля сохранено.':'Имя профиля сброшено.';
        }catch{status.textContent='Не удалось сохранить имя профиля.'}
    };
}

function profileAvatarKey(login=glassLogin){
    return 'glass.profile.avatar.v1.'+(login?encodeURIComponent(login):'@guest');
}
const profileAvatarSafe=/^data:image\/png;base64,[A-Za-z0-9+/]+={0,2}$/;
function localProfileAvatar(login=glassLogin){
    if(incognito)return '';
    try{
        const value=localStorage.getItem(profileAvatarKey(login));
        return value&&value.length<=156000&&profileAvatarSafe.test(value)?value:'';
    }catch{return ''}
}
function profileBadge(){
    const photo=localProfileAvatar();
    return '<span class="profileAvatar" aria-hidden="true">'+(photo?'<img alt="" src="'+h(photo)+'">':
        (glassLogin||localProfileName())?h(Array.from(profileDisplayName())[0].toUpperCase()):ico('user-round'))+'</span>';
}
async function openProfileBitmap(file){
    if(!['image/png','image/jpeg','image/webp'].includes(file.type)||file.size<1||file.size>2*1024*1024)
        throw new Error('Выберите PNG, JPEG или WebP до 2 МБ.');
    const decoded=await createImageBitmap(file,{imageOrientation:'from-image'});
    if(!decoded.width||!decoded.height||Math.max(decoded.width,decoded.height)>4096){
        decoded.close();throw new Error('Размер изображения должен быть не более 4096 × 4096.');
    }
    return decoded;
}
function avatarFrame(bitmap,model,canvas){
    const {zoom,angle}=model,w=bitmap.width,h=bitmap.height;
    const edge=Math.min(w,h),scale=zoom/edge,sw=(angle%180?h:w)*scale,sh=(angle%180?w:h)*scale;
    const clamp=(v,limit)=>Math.max(-limit,Math.min(limit,v));
    model.x=clamp(model.x,Math.max(0,(sw-1)/2));
    model.y=clamp(model.y,Math.max(0,(sh-1)/2));
    const size=canvas.width,ctx=canvas.getContext('2d');
    ctx.setTransform(1,0,0,1,0,0);ctx.clearRect(0,0,size,size);
    ctx.translate(size*(.5+model.x),size*(.5+model.y));ctx.rotate(angle*Math.PI/180);
    ctx.imageSmoothingEnabled=true;ctx.imageSmoothingQuality='high';
    ctx.drawImage(bitmap,-w*scale*size/2,-h*scale*size/2,w*scale*size,h*scale*size);
    ctx.setTransform(1,0,0,1,0,0);
}
function profilePhotoValue(bitmap,model){
    const canvas=document.createElement('canvas');canvas.width=canvas.height=144;
    avatarFrame(bitmap,model,canvas);
    const photo=canvas.toDataURL('image/png');
    if(photo.length>156000||!profileAvatarSafe.test(photo))throw new Error('Не удалось подготовить фото.');
    return photo;
}
async function profilePhoto(file){
    const bitmap=await openProfileBitmap(file);
    try{return profilePhotoValue(bitmap,{zoom:1,angle:0,x:0,y:0})}finally{bitmap.close()}
}
function bindProfilePhoto(){
    const section=$('glassProfilePersonal'),file=$('glassAvatarFile'),pick=$('glassAvatarPick'),
        remove=$('glassAvatarRemove'),status=$('glassAvatarStatus'),editor=$('glassAvatarEditor');
    if(!section||!file||!pick||!remove||!status||!editor)return;
    const owner=glassLogin,key=profileAvatarKey(owner),dlg=$('dialog');
    const canvas=$('glassCropCanvas'),zoom=$('glassCropZoom'),zoomText=$('glassCropZoomValue'),cropStatus=$('glassCropStatus');
    let bitmap=null,ticket=0,model={zoom:1,angle:0,x:0,y:0},drag=null;
    const valid=()=>section.isConnected&&editor.isConnected&&owner===glassLogin&&!incognito;
    const refresh=()=>{if(valid())refreshProfileIdentity()};
    const update=()=>{if(!bitmap||!valid())return;avatarFrame(bitmap,model,canvas);zoom.value=String(model.zoom);zoomText.textContent=Math.round(model.zoom*100)+'%'};
    const reset=()=>{model={zoom:1,angle:0,x:0,y:0};update()};
    const release=()=>{ticket++;drag=null;canvas.classList.remove('dragging');canvas.getContext('2d').clearRect(0,0,canvas.width,canvas.height);if(bitmap){bitmap.close();bitmap=null}};
    const closeEditor=(focus=true)=>{
        release();
        if(!valid())return;
        editor.hidden=true;dlg.classList.remove('avatarEditing');position();
        pick.disabled=remove.disabled=false;cropStatus.textContent='';status.textContent='';
        if(focus)pick.focus({preventScroll:true});
    };
    const observer=new MutationObserver(()=>{if(!valid()){release();observer.disconnect()}});
    observer.observe(dlg,{childList:true,subtree:true});
    const choose=()=>{if(valid())file.click()};
    pick.onclick=$('glassCropChoose').onclick=choose;
    file.onchange=async()=>{
        const selected=file.files[0];file.value='';
        if(!selected||!valid())return;
        const id=++ticket;
        pick.disabled=remove.disabled=true;
        const msg=editor.hidden?status:cropStatus;
        msg.textContent='Подготавливаем фото…';
        let decoded;
        try{
            decoded=await openProfileBitmap(selected);
            if(id!==ticket||!valid()){decoded.close();return}
            if(bitmap)bitmap.close();bitmap=decoded;decoded=null;
            editor.hidden=false;dlg.classList.add('avatarEditing');status.textContent='';cropStatus.textContent='';
            reset();position();editor.scrollIntoView({block:'nearest'});canvas.focus({preventScroll:true});
        }catch(error){
            if(decoded)decoded.close();
            if(id===ticket&&valid())msg.textContent=error instanceof Error&&/^Выберите|^Размер|^Не удалось подготовить/.test(error.message)?error.message:'Не удалось открыть фото. Попробуйте другое изображение.';
        }finally{if(id===ticket&&valid())pick.disabled=remove.disabled=false}
    };
    zoom.oninput=()=>{if(!bitmap||!valid())return;model.zoom=Number(zoom.value);update()};
    const rotate=step=>{if(!bitmap||!valid())return;model.angle=(model.angle+step+360)%360;model.x=model.y=0;update()};
    $('glassCropLeft').onclick=()=>rotate(-90);
    $('glassCropRight').onclick=()=>rotate(90);
    $('glassCropReset').onclick=reset;
    $('glassCropCancel').onclick=()=>closeEditor();
    canvas.onpointerdown=e=>{
        if(!bitmap||!valid()||e.button!==0)return;
        drag={id:e.pointerId,x:e.clientX,y:e.clientY,ox:model.x,oy:model.y};canvas.setPointerCapture(e.pointerId);canvas.classList.add('dragging');
    };
    canvas.onpointermove=e=>{
        if(!drag||e.pointerId!==drag.id||!valid())return;
        const width=canvas.getBoundingClientRect().width;
        if(!width)return;
        model.x=drag.ox+(e.clientX-drag.x)/width;model.y=drag.oy+(e.clientY-drag.y)/width;update();
    };
    const stopDrag=()=>{drag=null;canvas.classList.remove('dragging')};
    canvas.onpointerup=canvas.onpointercancel=canvas.onlostpointercapture=stopDrag;
    canvas.onkeydown=e=>{
        if(!bitmap||!valid())return;
        const step=e.shiftKey ? .09 : .025;
        if(e.key==='ArrowLeft')model.x-=step;else if(e.key==='ArrowRight')model.x+=step;
        else if(e.key==='ArrowUp')model.y-=step;else if(e.key==='ArrowDown')model.y+=step;
        else return;
        e.preventDefault();e.stopPropagation();update();
    };
    $('glassCropSave').onclick=()=>{
        if(!bitmap||!valid())return;
        try{
            const value=profilePhotoValue(bitmap,{...model});
            localStorage.setItem(key,value);glassCloud.notifyLocalChange?.();
            closeEditor();refresh();status.textContent='Фото профиля обновлено.';
        }catch{cropStatus.textContent='Не удалось сохранить фото. Попробуйте ещё раз.'}
    };
    remove.onclick=()=>{
        if(!valid()||!editor.hidden)return;
        try{localStorage.removeItem(key);glassCloud.notifyLocalChange?.();refresh();status.textContent='Фото удалено.'}
        catch{status.textContent='Не удалось удалить фото профиля.'}
    };
    refresh();
}

function editGlassPhoto(back=profileMenu){
    if(incognito)return;
    dialog('glassProfilePanel','Оформление профиля','user-round',
        '<section class="glassProfileCard glassProfilePersonal" id="glassProfilePersonal">'+
        '<div class="glassAvatarPreview" data-glass-profile-badge>'+profileBadge()+'</div><div class="glassIdentityCopy"><h3>Фото профиля</h3>'+
        '<p>Фото видно в меню профиля и на панели браузера. Выберите изображение: Glass откроет редактор кадра.</p>'+
        '<input id="glassAvatarFile" type="file" accept="image/png,image/jpeg,image/webp" hidden>'+
        '<div class="glassProfileActions"><button id="glassAvatarPick" class="secondary" type="button">Выбрать фото</button>'+
        '<button id="glassAvatarRemove" class="secondary" type="button" hidden>Удалить фото</button></div>'+
        '<p id="glassAvatarStatus" role="status" aria-live="polite"></p></div></section>'+
        '<section class="glassAvatarEditor glassProfileCard" id="glassAvatarEditor" hidden>'+
        '<header><h3>Настройте фото</h3><p>Передвиньте изображение внутри круглой рамки. Измените масштаб или поверните фото.</p></header>'+
        '<div class="glassCropLayout"><div class="glassCropStage"><canvas id="glassCropCanvas" width="288" height="288" tabindex="0" role="img" aria-label="Предпросмотр аватарки. Перемещайте изображение стрелками."></canvas></div>'+
        '<div class="glassCropControls"><label for="glassCropZoom">Масштаб <output id="glassCropZoomValue">100%</output></label><input id="glassCropZoom" aria-label="Масштаб фото" type="range" min="1" max="4" step="0.05" value="1">'+
        '<div class="glassCropRotate"><button id="glassCropLeft" type="button" class="secondary" title="Повернуть влево" aria-label="Повернуть влево">↶ 90°</button><button id="glassCropRight" type="button" class="secondary" title="Повернуть вправо" aria-label="Повернуть вправо">↷ 90°</button></div>'+
        '<button id="glassCropReset" type="button" class="secondary">Сбросить</button><button id="glassCropChoose" type="button" class="secondary">Выбрать другое фото</button>'+
        '<p id="glassCropStatus" role="status" aria-live="polite"></p></div></div>'+
        '<div class="glassCropActions"><button id="glassCropCancel" type="button" class="secondary">Отмена</button><button id="glassCropSave" type="button" class="primary">Сохранить фото</button></div>'+
        '<small>Сохранится только выбранный кадр. Исходное фото не изменяется.</small></section>'+

        '<form id="glassProfileNameForm" class="glassProfileCard glassProfileNameForm"><h3>Имя профиля</h3>'+
        '<label for="glassProfileNameInput">Как вас называть в Glass</label>'+
        '<input id="glassProfileNameInput" type="text" maxlength="48" autocomplete="off" placeholder="'+h(profileDisplayName())+'" value="'+h(localProfileName())+'">'+
        '<small>Имя не меняет логин или связанный аккаунт. Оставьте поле пустым, чтобы вернуть имя по умолчанию. При включённой облачной синхронизации оно сохраняется на других устройствах.</small>'+
        '<div class="glassProfileActions"><button type="submit" class="primary">Сохранить имя</button></div><p id="glassProfileNameStatus" role="status" aria-live="polite"></p></form>'+
        '<div class="glassProfileActions"><button id="glassProfileBack" class="secondary" type="button">Назад к профилю</button></div>');
    $('glassProfileBack').onclick=back;
    bindProfilePhoto();bindProfileName();
}
function refreshProfileIdentity(){
    updateProfileButton();
    for(const node of document.querySelectorAll('[data-glass-profile-badge]'))node.innerHTML=profileBadge();
    for(const node of document.querySelectorAll('[data-glass-profile-name]'))node.textContent=profileDisplayName();
    const remove=$('glassAvatarRemove');
    if(remove)remove.hidden=!localProfileAvatar();
}
function updateProfileButton(){
    const b=$('profileButton');if(!b)return;
    b.hidden=false;
    if(incognito){
        // The titlebar owns the single private-window switch. Do not turn
        // the profile into a second exit control or expose account actions.
        b.innerHTML=ico('user-round');b.dataset.act='profileMenu';
        b.disabled=true;b.hidden=true;
        b.title='Профиль недоступен в инкогнито';b.setAttribute('aria-label',b.title);return;
    }
    b.disabled=false;
    b.innerHTML=glassLogin||localProfileAvatar()||localProfileName()?profileBadge():ico('user-round');
    b.title=glassLogin||localProfileName()?'Профиль · '+profileDisplayName():'Аккаунт Glass';
    b.setAttribute('aria-label',b.title);
    if(typeof glassCloud!=='undefined')glassCloud.mountRemoteTabs?.();
}
function profileHero(signed,full=false){
    return '<header class="glassIdentityHero"><div class="glassIdentityGlow" aria-hidden="true"></div>'+
        '<div class="glassIdentityPortrait"><span data-glass-profile-badge>'+profileBadge()+'</span>'+
        '<button id="glassAvatarEdit" class="glassAvatarEdit" type="button" aria-label="Изменить имя и фото профиля" title="Изменить профиль">'+ico('camera')+'</button></div>'+
        '<div class="glassProfileKicker">'+(signed?'АККАУНТ GLASS':'ЛОКАЛЬНЫЙ ПРОФИЛЬ')+'</div>'+
        '<h2 data-glass-profile-name>'+h(profileDisplayName())+'</h2>'+
        '<p id="profileCloudState" class="glassProfileCloudState" role="status">'+h(signed?glassCloud.statusText():'Войдите для синхронизации между устройствами.')+'</p>'+
        (full?'<button id="glassProfileEditIdentity" type="button" class="secondary">Изменить имя и фото</button>':'<button class="primary" data-act="glassAccount">'+(signed?'Управление аккаунтом':'Войти или создать аккаунт')+'</button>')+'</header>';
}
function profileMenu(){
    if(incognito)return;
    const signed=!!glassLogin;
    dialog('profileMenu','Профиль Glass','user-round',
        profileHero(signed)+
        '<div class="glassProfileQuick" aria-label="Действия профиля">'+
        '<button type="button" id="glassOpenAppearance">'+ico('user-round')+'<span>Имя и фото</span></button>'+
        '<button type="button" id="glassCloudShortcut">'+ico('refresh-cw')+'<span>Синхронизация</span></button>'+
        '<button type="button" id="glassProfileSettings">'+ico('settings')+'<span>Настройки профиля</span></button></div>'+
        '<div class="glassProfileLinks">'+
        row('history','history','История')+
        row('favorites','bookmark','Закладки')+
        '<button class="row" id="glassProfilePasswords" type="button">'+ico('lock-keyhole')+'<span>Пароли Glass</span></button>'+
        '<button class="row" id="glassProfileServices" type="button">'+ico('layers')+'<span>Сервисы</span></button>'+
        row('spaces','layers','Пространства','',''+space().title)+
        row('feedback','message-circle','Обратная связь')+'</div>');
    if(!$('glassOpenAppearance'))return;
    $('glassAvatarEdit').onclick=$('glassOpenAppearance').onclick=()=>editGlassPhoto();
    $('glassCloudShortcut').onclick=()=>signed?accountPanel():openConfig('Облачная синхронизация');
    $('glassProfileSettings').onclick=profileSettings;
    $('glassProfilePasswords').onclick=openProfilePasswords;
    $('glassProfileServices').onclick=()=>glassServicesHub.open();
    $('dialog').querySelector('.glassIdentityHero .primary')?.focus();
}

function openProfilePasswords(){
    if(incognito)return;
    accountPanel(false,false,'passwords');
}
function profileSettings(){
    if(incognito)return;
    const signed=!!glassLogin;
    const link=(id,icon,label,detail)=>'<button type="button" class="glassProfileOption" id="'+id+'">'+ico(icon)+
        '<span><strong>'+h(label)+'</strong><small>'+h(detail)+'</small></span>'+ico('chevron-right')+'</button>';
    dialog('glassProfilePanel glassProfileSettings','Настройки профиля','settings',
        '<header class="glassProfileSettingsHead"><div data-glass-profile-badge>'+profileBadge()+'</div><div><h2 data-glass-profile-name>'+h(profileDisplayName())+
        '</h2><p>'+h(signed?'Аккаунт Glass':'Вы не вошли в аккаунт Glass')+'</p></div></header>'+
        '<section class="glassProfileSettingsGroup" aria-label="Личное"><h3>Личное</h3>'+
        link('profileSettingsPhoto','user-round','Имя и фото профиля','Измените имя, выберите или удалите фото')+
        link('profileSettingsAccount','user-round',signed?'Аккаунт и синхронизация':'Войти в Glass','Данные на других устройствах')+
        link('profileSettingsServices','layers','Сервисы','Связанные аккаунты, почта, файлы и календарь')+
        '</section><section class="glassProfileSettingsGroup" aria-label="Ваши данные"><h3>Ваши данные</h3>'+
        link('profileSettingsHistory','history','История браузера','Посещённые страницы и недавно открытые сайты')+
        link('profileSettingsSearch','search','История поиска','Только открытые страницы результатов')+
        link('profileSettingsBookmarks','bookmark','Закладки','Сохранённые страницы')+
        link('profileSettingsPasswords','lock-keyhole','Пароли Glass','Входы, сохранённые в аккаунте Glass')+
        '</section><section class="glassProfileSettingsGroup" aria-label="Предпочтения"><h3>Предпочтения</h3>'+
        link('profileSettingsSearchEngine','search','Поиск и подсказки','Поисковик по умолчанию и подсказки при вводе')+
        link('profileSettingsSites','shield','Разрешения и данные сайтов','Камера, уведомления и другие параметры сайтов')+
        '</section><button id="profileSettingsBack" type="button" class="secondary">Назад к профилю</button>');
    if(!$('profileSettingsPhoto'))return;
    $('profileSettingsPhoto').onclick=()=>editGlassPhoto(profileSettings);
    $('profileSettingsAccount').onclick=()=>accountPanel();
    $('profileSettingsServices').onclick=()=>glassServicesHub.open();
    $('profileSettingsHistory').onclick=()=>listSaved('history');
    $('profileSettingsSearch').onclick=()=>{if(isDesktop)library('history',{searchOnly:true});else listSaved('history')};
    $('profileSettingsBookmarks').onclick=()=>listSaved('favorites');
    $('profileSettingsPasswords').onclick=openProfilePasswords;
    $('profileSettingsSearchEngine').onclick=()=>openConfig('Поиск');
    $('profileSettingsSites').onclick=()=>openConfig('Сайты');
    $('profileSettingsBack').onclick=profileMenu;
    $('profileSettingsPhoto').focus();
}

let feedbackId=0;
const feedbackDraft={text:'',file:null,busy:false,status:''};
function renderFeedbackDraft(){
    const form=$('feedbackForm');if(!form)return;
    const box=form.querySelector('textarea'),attachment=form.querySelector('input[type=file]'),button=form.querySelector('[type=submit]'),remove=$('feedbackRemove');
    box.value=feedbackDraft.text;box.readOnly=feedbackDraft.busy;
    attachment.disabled=feedbackDraft.busy;
    button.disabled=feedbackDraft.busy;
    remove.disabled=feedbackDraft.busy||!feedbackDraft.file;
    $('feedbackFile').textContent=feedbackDraft.file?feedbackDraft.file.name:'Файл не выбран';
    $('feedbackStatus').textContent=feedbackDraft.status;
}
function feedbackDialog(){
    dialog('feedback','Обратная связь','message-circle',`
        <form id="feedbackForm" class="feedbackForm">
          <p>Мы благодарны за сообщения об ошибках и предложения. Отправьте нам отзыв, не покидая Glass.</p>
          <label>Ваше сообщение<textarea required maxlength="2500" rows="5" placeholder="Что произошло?"></textarea></label>
          <label>Прикрепить изображение (до 4 МБ)<input type="file" accept="image/png,image/jpeg,image/webp"></label>
          <small id="feedbackFile"></small><button type="button" class="secondary" id="feedbackRemove">Убрать изображение</button>
          <small>Сообщение и выбранное изображение будут отправлены на goshabamper@dotmail.com.</small>
          <p id="feedbackStatus" role="status"></p><button class="primary" type="submit">Отправить отзыв</button>
        </form>`);
    const form=$('feedbackForm');if(!form)return;
    const box=form.querySelector('textarea'),attachment=form.querySelector('input[type=file]');
    box.oninput=()=>{feedbackDraft.text=box.value;};
    attachment.onchange=()=>{
        const file=attachment.files[0];if(!file)return;
        if(!file.size||file.size>4194304||!['image/png','image/jpeg','image/webp'].includes(file.type)){
            attachment.value='';feedbackDraft.status='Выберите непустой PNG, JPEG или WebP до 4 МБ.';renderFeedbackDraft();return;
        }
        feedbackDraft.file=file;feedbackDraft.status='';renderFeedbackDraft();
    };
    $('feedbackRemove').onclick=()=>{feedbackDraft.file=null;attachment.value='';feedbackDraft.status='';renderFeedbackDraft();};
    form.onsubmit=async e=>{
        e.preventDefault();if(feedbackDraft.busy)return;
        const text=box.value.trim(),file=feedbackDraft.file;
        if(!text||text.length>2500){feedbackDraft.status='Введите сообщение от 1 до 2500 символов.';renderFeedbackDraft();return;}
        feedbackDraft.text=box.value;feedbackDraft.busy=true;
        const id=++feedbackId;
        feedbackDraft.status='Отправляем… Сервер может просыпаться, дождитесь подтверждения.';
        renderFeedbackDraft();
        try{
            const image=file?await new Promise((resolve,reject)=>{
                const reader=new FileReader();reader.onload=()=>resolve(reader.result);reader.onerror=reader.onabort=reject;reader.readAsDataURL(file);
            }):null;
            // Keep the request and draft alive if the dialog is temporarily closed.
            if(id!==feedbackId)return;
            host('sendFeedback',{id,text,image});
        }catch{
            if(id===feedbackId){feedbackDraft.busy=false;feedbackDraft.status='Не удалось прочитать изображение. Текст и вложение сохранены.';renderFeedbackDraft();}
        }
    };
    renderFeedbackDraft();
}
function feedbackReply(a){
    if(a.id!==feedbackId||!feedbackDraft.busy)return;
    feedbackDraft.busy=false;
    if(a.ok===true){
        feedbackDraft.text='';feedbackDraft.file=null;feedbackDraft.status='Спасибо! Сервер принял отзыв.';
        const form=$('feedbackForm');if(form)form.reset();
    }else{
        const reasons={
            busy:'Предыдущий отзыв уже отправляется. Дождитесь ответа и повторите.',
            timeout:'Не получен ответ сервера. Отправка не подтверждена.',
            connection:'Нет подключения к серверу Glass. Проверьте интернет и повторите.',
            response:'Ответ сервера не подтвердил отправку отзыва.'
        };
        const codes={
            400:'Сервер не принял сообщение или изображение. Проверьте текст и выберите PNG, JPEG или WebP.',
            413:'Снимок слишком большой. Попробуйте уменьшить файл.',
            429:'Слишком много попыток. Подождите минуту и попробуйте снова.',
            503:'Сервис обратной связи временно недоступен. Попробуйте позже.'
        };
        feedbackDraft.status=(reasons[a.reason]||codes[a.status]||'Не удалось отправить отзыв. Попробуйте позже.')+' Текст и вложение не удалены.';
    }
    renderFeedbackDraft();
}
let accountPart='',glassPasskeyFlow=null;
function cancelGlassPasskey(){
    if(!glassPasskeyFlow)return;
    glassPasskeyFlow=null;host('account',{action:'passkeyCancel'});
}
function startGlassPasskey(mode){
    const button=$('glassPasskeyButton'),status=$('glassPasskeyStatus');
    if(incognito||!isDesktop||!button||!status||accountBusy||glassPasskeyFlow||(typeof glassIdentityBusy==='function'&&glassIdentityBusy()))return;
    const ticket=crypto.randomUUID();
    glassPasskeyFlow={ticket,mode,first:returnWelcome};
    button.disabled=true;
    setAccountFormBusy(true);
    status.textContent='Подключаю окно ключа доступа…';
    host('account',{action:'passkeyStart',mode,ticket});
}
function glassPasskeyReply(result){
    if(!glassPasskeyFlow||result.ticket!==glassPasskeyFlow.ticket)return;
    const flow=glassPasskeyFlow;glassPasskeyFlow=null;
    const button=$('glassPasskeyButton'),status=$('glassPasskeyStatus');
    if(!button||!status)return;
    button.disabled=false;setAccountFormBusy(false);
    if(result.state==='ready'&&flow.mode==='login'){
        glassLogin=result.login;glassOrigin=result.server;updateProfileButton();
        accountPanel(false,flow.first);
        const info=$('glassPasskeyStatus');
        if(info)info.textContent='Вход выполнен. Для доступа к защищённым данным разблокируйте синхронизацию.';
    }else if(result.state==='ready'){
        status.textContent='Ключ доступа добавлен. Теперь с ним можно входить в Glass.';
    }else if(result.state==='cancelled'){
        status.textContent='Вход или добавление ключа отменены.';
    }else{
        status.textContent=({401:'Сеанс истёк. Войдите в Glass с паролем.',403:'Чтобы добавить ключ, сначала снова войдите с паролем.',409:'Дождитесь окончания другого запроса и повторите.',410:'Ключ не подтверждён или время ожидания истекло.',429:'Слишком много попыток. Попробуйте через минуту.'})[result.status]||'Ключ доступа сейчас недоступен. Можно войти с паролем.';
    }
}
function glassPasskeyAction(signed,register){
    if(!isDesktop||incognito)return '';
    return '<div class="welcomePasskey"'+(!signed&&register?' hidden':'')+' id="glassPasskeyControls"><button type="button" class="secondary" id="glassPasskeyButton">'+
        (signed?'Добавить ключ доступа':'Войти по ключу доступа')+'</button><p class="welcomePasskeyStatus" id="glassPasskeyStatus" role="status"></p></div>';
}
function setAccountFormBusy(busy){
    const submit=$('accountForm')?.querySelector('[type=submit]'),mode=$('changeLogin');
    if(submit)submit.disabled=busy;
    if(mode)mode.disabled=busy;
}
function accountPanel(register=false,first=false,part=''){
    if(incognito)return;
    returnWelcome=first;accountPart=part;
    const modeTitle=()=>part==='passwords'?'Пароли Glass':glassLogin?'Настройки аккаунта Glass':register?'Создать аккаунт Glass':'Войти в Glass';
    const minLength=()=>register?12:6;
    const passwordHint=()=>register?'От 12 символов':'Пароль от аккаунта';
    dialog(glassLogin?'welcome glassProfileSigned':'welcome',modeTitle(),'user-round',`
      ${glassLogin?'':'<div class="welcomeArt"><img src="glass.svg" width="56" alt=""></div>'}
      ${glassLogin?`${profileHero(true,true)}
      ${part==='passwords'?'<p id="glassPasswordGuide" tabindex="-1">Здесь только записи, сохранённые в аккаунте Glass. Встроенные пароли WebView2 остаются на устройстве. Чтобы открыть хранилище, сначала подключите облако.</p>':''}
      <section id="vault" class="glassProfileCard" aria-label="Облачная синхронизация"></section>
      <section class="glassProfileCard glassProfileSession"><div><h3>Вход на этом устройстве</h3><p>Выход не удаляет аккаунт Glass.</p></div><button class="secondary" data-account="logout">Выйти</button></section>`:`
      ${part==='passwords'?'<p>Войдите в аккаунт Glass, чтобы открыть сохранённые в нём пароли.</p>':''}
      <p>Для облачной синхронизации войдите под одним и тем же аккаунтом Glass на каждом устройстве. Импортировать файлы не нужно.</p>
      <p>Ваш аккаунт работает через официальный сервер Glass.</p>
      <form id="accountForm"><label class="setting">Логин<input required autocomplete="username" maxlength="32" pattern="[a-zA-Z0-9._\\-]{3,32}" placeholder="3–32 латинских символа"></label>
      <label class="setting">Пароль<input required type="password" minlength="${minLength()}" maxlength="128" autocomplete="${register?'new':'current'}-password" placeholder="${passwordHint()}"></label>
      <div class="welcomeActions"><button type="button" class="secondary" id="changeLogin">${register?'Уже есть аккаунт':'Создать аккаунт'}</button><button class="primary" type="submit">${register?'Создать':'Войти'}</button></div></form>`}
      ${glassPasskeyAction(!!glassLogin,register)}${typeof glassIdentityMarkup==='function'?glassIdentityMarkup(!!glassLogin):''}<p role="status" id="accountStatus"></p><button id="returnSetup" class="secondary">${first?'Вернуться к настройке':'Готово'}</button>`);
    $('returnSetup').onclick=()=>first?welcome():dismiss();
    const passkey=$('glassPasskeyButton');
    if(passkey)passkey.onclick=()=>startGlassPasskey(glassLogin?'enroll':'login');
    if(typeof bindGlassIdentity==='function')bindGlassIdentity();
    function send(args){$('accountStatus').textContent='Подключение…';host('account',args)}
    if(!glassLogin){
        const form=$('accountForm'),toggle=$('changeLogin');
        toggle.onclick=()=>{
            if(accountBusy)return;
            // Keep the live inputs in place. No draft or copy of either credential is persisted.
            register=!register;
            const password=form.querySelector('input[type=password]');
            password.minLength=minLength();
            password.autocomplete=register?'new-password':'current-password';
            password.placeholder=passwordHint();
            toggle.textContent=register?'Уже есть аккаунт':'Создать аккаунт';
            const keyControls=$('glassPasskeyControls');
            if(keyControls)keyControls.hidden=register;
            form.querySelector('[type=submit]').textContent=register?'Создать':'Войти';
            const title=$('modalName');
            if(title)title.textContent=modeTitle();
            $('accountStatus').textContent='';
        };
        if(accountBusy){
            setAccountFormBusy(true);
            $('accountStatus').textContent='Подключение…';
        }
        $('accountForm').onsubmit=async e=>{
            e.preventDefault();if(accountBusy||glassPasskeyFlow||(typeof glassIdentityBusy==='function'&&glassIdentityBusy()))return;
            const form=e.target,[u,p]=form.querySelectorAll('input');
            accountBusy=true;setAccountFormBusy(true);
            $('accountStatus').textContent='Подключение…';
            loginPhrase=p.value;p.value='';
            const login=u.value.toLowerCase();
            const action=register?'register':'login';
            try{
                const material=await crypto.subtle.importKey('raw',new TextEncoder().encode(loginPhrase),'PBKDF2',false,['deriveBits']);
                const derived=await crypto.subtle.deriveBits({name:'PBKDF2',salt:new TextEncoder().encode('Glass/account/v2/'+login),iterations:600000,hash:'SHA-256'},material,256);
                const password=Array.from(new Uint8Array(derived),b=>b.toString(16).padStart(2,'0')).join('');
                loginAttempt={action,login};
                host('account',{...loginAttempt,password});
            }catch{
                accountBusy=false;loginPhrase='';loginAttempt=null;
                if($('accountStatus'))$('accountStatus').textContent='Не удалось подготовить безопасное подключение. Повторите вход.';
                setAccountFormBusy(false);
            }
        }
    }else{
        $('glassAvatarEdit').onclick=$('glassProfileEditIdentity').onclick=()=>editGlassPhoto(()=>accountPanel(false,first,part));
        glassCloud.render();
        if(part==='passwords'){
            const target=$('newCredential')||$('glassPasswordGuide');
            if(target){target.scrollIntoView({block:'nearest'});target.focus({preventScroll:true})}
        }
        document.querySelector('[data-account="logout"]').onclick=e=>{e.currentTarget.disabled=true;cancelGlassPasskey();if(typeof cancelGlassIdentity==='function')cancelGlassIdentity();glassCloud.stop();send({action:'logout'})};
    }
}
function accountReply(a){
    if(['pull','push','historyIndex','watch'].includes(a.action)){glassCloud.reply(a);return}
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
    if(section==='Облачная синхронизация'&&$('settingsCloudState'))renderExtras();
    if(a.status===200&&a.login){
        const phrase=loginPhrase;
        loginPhrase='';loginAttempt=null;
        if($('accountStatus'))accountPanel(false,returnWelcome,accountPart);
        if(phrase)glassCloud.enable(phrase);
        return;
    }
    if(a.status!==200){loginPhrase='';loginAttempt=null}
    if(!$('accountStatus'))return;
    if(a.action==='logout'){accountPanel(false,returnWelcome);return}
    if(a.status!==200){
        setAccountFormBusy(false);
        $('accountStatus').textContent=({400:'Проверьте логин и пароль. Логин должен содержать 3–32 латинских символа, цифры, точку, дефис или подчёркивание.',401:'Проверьте логин и пароль или войдите снова.',409:'Этот логин занят.',407:'Системный прокси требует авторизации (HTTP 407). Проверьте настройки подключения Windows.',429:'Сервер занят. Повторите через минуту.',413:'Копия слишком большая.'})[a.status]||glassConnectionError(a);return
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
