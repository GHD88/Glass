'use strict';
let deviceFolder='',releaseFolder='',releaseReport='',exchange=null;
function phoneQR(){
    const t=active();
    if(!t||t.home||t.config||!web(t.uri))return toast('Сначала откройте сайт');
    const url=new URL(t.uri).href;
    dismiss();
    try{
        if(url.length>1700)throw Error();
        const code=qrcode(0,'M');
        code.addData(url,'Byte');code.make();
        dialog('phone','На телефон','layout-grid',`<div id="qrCard">
            <b>${h(domain(url))}</b>${code.createSvgTag(5)}
            <p>Наведите камеру телефона на код. В нём полный адрес страницы.</p>
            <details><summary>Посмотреть адрес</summary>${h(url)}</details></div>`);
    }catch{toast('Адрес слишком длинный для QR-кода')}
}
function encodeDevice(bytes){
    let binary='';
    for(let i=0;i<bytes.length;i+=16384)binary+=String.fromCharCode(...bytes.subarray(i,i+16384));
    return btoa(binary);
}
const decodeDevice=text=>Uint8Array.from(atob(text),x=>x.charCodeAt(0));
async function folderKey(secret,salt){
    const base=await crypto.subtle.importKey('raw',new TextEncoder().encode(secret),'PBKDF2',false,['deriveKey']);
    return crypto.subtle.deriveKey({name:'PBKDF2',salt,hash:'SHA-256',iterations:600000},base,{name:'AES-GCM',length:256},false,['encrypt','decrypt']);
}
async function sealDevice(data,secret){
    const salt=crypto.getRandomValues(new Uint8Array(16)),iv=crypto.getRandomValues(new Uint8Array(12));
    const text=new TextEncoder().encode(JSON.stringify(data));
    if(text.length>2950000)throw Error('Объём данных слишком велик. Отключите часть категорий.');
    const bytes=await crypto.subtle.encrypt({name:'AES-GCM',iv},await folderKey(secret,salt),text);
    return ['G1',encodeDevice(salt),encodeDevice(iv),encodeDevice(new Uint8Array(bytes))].join('.');
}
async function openDevice(blob,secret){
    const [format,salt,iv,text,...extra]=blob.split('.');
    if(format!=='G1'||extra.length||salt.length!==24||iv.length!==16)throw Error();
    const bytes=await crypto.subtle.decrypt({name:'AES-GCM',iv:decodeDevice(iv)},await folderKey(secret,decodeDevice(salt)),decodeDevice(text));
    const data=JSON.parse(new TextDecoder().decode(bytes));
    if(data.version!==1||typeof data.name!=='string'||!Number.isFinite(data.time))throw Error();
    for(const field of ['tabs','favorites']){
        if(!Array.isArray(data[field])||data[field].length>(field==='tabs'?100:10000))throw Error();
        data[field]=data[field].filter(x=>x&&typeof x.uri==='string'&&web(x.uri)&&x.uri.length<=8192).map(x=>({
            title:String(x.title||domain(x.uri)).slice(0,512),uri:x.uri,uriToShow:x.uri,favicon:''
        }));
    }
    return data;
}
function drawWatch(){
    if(!$('releaseWatch'))return;
    $('releaseWatch').innerHTML=`<div class="settings">${row('chooseReleases','folder-open',releaseFolder?'Изменить папку':'Выбрать папку обновлений')}
    ${releaseFolder?row('checkReleases','refresh-cw','Проверить сейчас')+row('stopReleases','x','Отключить проверку'):''}</div>
    <p>${releaseFolder?h(releaseFolder)+' · '+h(releaseReport||'Проверка…'):'Glass проверяет выбранную папку при запуске и каждые 6 часов. Для обновления при выходе нужны подтверждение и одинаковая действующая подпись приложения и установщика.'}</p>`;
}
function devicesPage(){
    if(incognito)return;
    $('sectionBody').innerHTML=`<div id="devicePage">
      <div class="line"><button data-act="section" data-arg="Перенос данных">${ico('arrow-left')} Перенос данных</button></div>
      <header>${ico('monitor')}<div><h2>Обмен через общую папку</h2><small>Ручной перенос, не синхронизация аккаунта</small></div></header>
      <label class="deviceLabel">Имя устройства<input id="deviceAlias" maxlength="40" value="${h(pref.deviceAlias||'Мой компьютер')}" autocomplete="off"></label>
      <h3>Общая папка</h3>
      <p>Выберите одну и ту же папку на двух компьютерах, например в OneDrive. Обмен запускается вручную и не использует облако Glass. На обоих устройствах используйте одинаковую парольную фразу.</p>
      <div class="settings">${row('chooseSync','folder-open',deviceFolder?'Сменить папку':'Выбрать папку')}${deviceFolder?row('forgetSync','x','Отключить папку') :''}</div>
      <small id="folderLabel">${h(deviceFolder)}</small>
      <form id="exchangeForm" ${deviceFolder?'':'hidden'}>
        <h3>Что передать</h3>
        <div class="line choices"><label><input id="sendMarks" type="checkbox" checked> Закладки</label><label><input id="sendTabs" type="checkbox"> Вкладки пространства</label></div>
        <p>В копию попадут названия и полные адреса. История, пароли сайтов, чаты и данные инкогнито исключены.</p>
        <label class="deviceLabel">Парольная фраза<input id="deviceSecret" type="password" minlength="12" maxlength="256" placeholder="Не меньше 12 символов" autocomplete="off" required></label>
        <small>Фраза не сохраняется. Без неё открыть копию нельзя.</small>
        <div class="line choices"><button type="submit" class="primary" id="exchangeStart">Обновить мою копию</button><button type="button" id="receiveOnly">Только получить</button></div>
      </form>
      <p id="syncNote" role="status"></p><div id="peers"></div></div>`;
    $('deviceAlias').onchange=e=>{pref.deviceAlias=e.target.value.trim()||'Мой компьютер';save()};
    $('exchangeForm').onsubmit=e=>{e.preventDefault();beginExchange(false)};
    $('receiveOnly').onclick=()=>beginExchange(true);
}
function exchangeNote(text,done=true){
    if(done)exchange=null;
    if(!$('syncNote'))return;
    $('syncNote').textContent=text;
    $('exchangeStart').disabled=$('receiveOnly').disabled=!done;
}
function beginExchange(readOnly){
    if(exchange&&!exchange.root.isConnected)exchange=null;
    if(exchange||!deviceFolder||incognito||!$('exchangeForm').reportValidity())return;
    const marks=$('sendMarks').checked,sendTabs=$('sendTabs').checked;
    if(!readOnly&&!marks&&!sendTabs)return exchangeNote('Выберите закладки или вкладки.');
    const name=$('deviceAlias').value.trim()||'Мой компьютер';
    pref.deviceAlias=name;save();
    const pages=sendTabs?roomTabs().filter(([,t])=>!t.home&&!t.config&&web(t.uri)).map(([,t])=>({title:t.title,uri:t.uri})):[];
    if(!readOnly&&pages.length>100)return exchangeNote('В пространстве больше 100 вкладок.');
    exchange={name,marks,pages,readOnly,folder:deviceFolder,secret:$('deviceSecret').value,root:$('devicePage')};
    $('deviceSecret').value='';$('peers').replaceChildren();
    exchangeNote('Читаю копии…',false);host('syncRead',{folder:deviceFolder});
}
function showPeers(peers){
    const box=$('peers');
    box.innerHTML=peers.map((x,i)=>`<section class="settings"><b>${h(x.name)}</b><small>${h(new Date(x.time).toLocaleString('ru-RU'))}</small>
        ${x.favorites.length?row('receiveMarks','bookmark','Добавить закладки',i,x.favorites.length+' шт.') :''}
        ${x.tabs.map((t,j)=>row('receiveTab','globe',t.title,i+'-'+j,domain(t.uri))).join('')}</section>`).join('');
    box.onauxclick=e=>{
        if(e.button!==1||incognito)return;
        const target=e.target.closest('[data-act=receiveTab]');if(!target)return;
        const [i,j]=target.dataset.arg.split('-').map(Number),uri=peers[i]?.tabs[j]?.uri;
        if(web(uri||'')){e.preventDefault();createNewTab(false,uri)}
    };
    box.onclick=async e=>{
        const target=e.target.closest('button');if(!target)return;
        const [i,j]=target.dataset.arg.split('-').map(Number),peer=peers[i];
        if(!peer)return;
        if(target.dataset.act==='receiveTab'&&peer.tabs[j])createNewTab(true,peer.tabs[j].uri);
        if(target.dataset.act==='receiveMarks'){
            target.disabled=true;
            try{const n=await mergeTransfer(false,peer.favorites);toast('Добавлено закладок: '+n)}
            catch{toast('Ошибка импорта закладок')}finally{target.disabled=false}
        }
    };
}
async function receiveFiles(a){
    const task=exchange;
    if(!task||task.folder!==a.folder)return;
    try{
        let expected='';const peers=[];
        for(const file of a.files){
            const data=await openDevice(file.data,task.secret);
            if(file.self)expected=file.data;else peers.push(data);
        }
        if(exchange!==task||!task.root.isConnected)return;
        showPeers(peers);
        task.summary=peers.length?'Другие устройства: '+peers.length+'. Выберите данные ниже.':'Копий других устройств пока нет.';
        if(task.readOnly)return exchangeNote(task.summary);
        const favorites=task.marks?await new Promise((resolve,reject)=>database.then(db=>{
            const req=db.transaction('favorites').objectStore('favorites').getAll();
            req.onsuccess=()=>resolve(req.result.map(({uri,title})=>({uri,title})));
            req.onerror=reject;
        }).catch(reject)):[];
        if(favorites.length>10000)return exchangeNote('В профиле больше 10 000 закладок.');
        const data=await sealDevice({version:1,name:task.name,time:Date.now(),tabs:task.pages,favorites},task.secret);
        if(exchange!==task||!task.root.isConnected)return;
        task.secret='';host('syncWrite',{folder:task.folder,data,expected});
    }catch{if(exchange===task)exchangeNote('Не удалось открыть копии. Проверьте парольную фразу и файлы в папке.')}
    finally{if(exchange===task&&!task.root.isConnected)exchange=null}
}
function connectEvent(message,a){
    if(incognito)return false;
    switch(message){
    case 'devicePaths':
        if(deviceFolder!==a.folder){exchange=null;deviceFolder=a.folder;if($('devicePage'))devicesPage()}
        if(releaseFolder!==a.watch)releaseReport='';
        releaseFolder=a.watch;drawWatch();break;
    case 'releaseReport':if(a.watch===releaseFolder){releaseReport=a.report;drawWatch()}break;
    case 'syncFiles':receiveFiles(a);break;
    case 'syncSaved':if(exchange&&exchange.folder===a.folder)exchangeNote('Копия сохранена. '+exchange.summary);break;
    case 'deviceError':
        if(a.command.startsWith('sync'))exchangeNote('Папка недоступна или её содержимое изменилось. Повторите обмен.');
        else toast('Не удалось открыть папку Glass');
        break;
    default:return false;
    }
    return true;
}
function connectAction(action){
    if(action==='phoneQR'){phoneQR();return true}
    if(incognito)return false;
    if(action==='connect'){openConfig('Перенос данных');devicesPage();return true}
    if(['chooseSync','forgetSync','chooseReleases','stopReleases','checkReleases'].includes(action)){host(action);return true}
    return false;
}
