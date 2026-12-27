'use strict';
let profileLockConfigured=null;
function glassProfileSecuritySettings(){
    if(incognito)return '';
    host('profileLockStatus');
    const on=profileLockConfigured===true;
    return '<h3>Блокировка браузера</h3><div class="settings">'+
       (on?row('profileLockNow','lock-keyhole','Заблокировать Glass сейчас')+row('profileLockDisable','shield-off','Отключить запрос PIN','','Включён'):row('profileLockEnable','lock-keyhole-open','Включить запрос PIN','','Выключен'))+
       '</div><p>'+(on?'При запуске Glass запрашивает PIN. Для отключения введите текущий код.':'По умолчанию Glass открывается без пароля. По желанию задайте PIN из 8–12 цифр для этого устройства.')+
       ' PIN закрывает доступ к интерфейсу. Для защиты файлов профиля блокируйте Windows.</p>'+
       '<h3>Локальные банковские карты</h3><div class="settings">'+row('cardsManage','lock-keyhole','Управление локальными картами')+
       '</div><p>Для доступа к картам нужен PIN. Карты сохраняются вручную в зашифрованном виде на этом устройстве, без CVV. Заполняйте формы на HTTPS-сайтах через меню разрешений сайта.</p>';
}
function glassProfileSecurityAction(action){
    if(!['profileLockEnable','profileLockDisable','profileLockNow','cardsManage','cardsFill'].includes(action))return false;
    if(!incognito){if(action==='cardsFill'){const t=active();if(t&&!t.home&&!t.config&&web(t.uri)&&new URL(t.uri).protocol==='https:'){const tabId=activeTabId,uri=t.uri;dismiss();requestAnimationFrame(()=>requestAnimationFrame(()=>{if(!incognito&&activeTabId===tabId&&active()?.uri===uri)host(action,{tabId,uri})}))}}else host(action);}
    return true;
}
window.chrome?.webview?.addEventListener('message',e=>{
    if(e.data?.message!=='profileLockState'||typeof e.data.args?.configured!=='boolean'||incognito)return;
    const next=e.data.args.configured;if(next===profileLockConfigured)return;
    profileLockConfigured=next;
    if(active()?.config&&['Сайты','Приватность'].includes(section))renderConfig();
});

let vaultAuthorizationTicket=0,vaultAuthorizationPending=null;
function glassAuthorizeVaultEdit(callback){
    if(incognito||vaultAuthorizationPending)return;
    const ticket=++vaultAuthorizationTicket;
    vaultAuthorizationPending={ticket,callback,timer:setTimeout(()=>{if(vaultAuthorizationPending?.ticket===ticket)vaultAuthorizationPending=null},120000)};
    host('vaultEditAuthorize',{ticket});
}
window.chrome?.webview?.addEventListener('message',e=>{
    if(e.data?.message!=='vaultEditAuthorized')return;
    const pending=vaultAuthorizationPending;
    if(!pending||e.data.args?.ticket!==pending.ticket)return;
    clearTimeout(pending.timer);vaultAuthorizationPending=null;
    if(e.data.args?.ok===true&&!incognito)pending.callback();
});
