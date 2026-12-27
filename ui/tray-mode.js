'use strict';
function trayAllowed(){return isDesktop&&!incognito&&!additional}
function trayPreferences(){
    if(trayAllowed())host('trayBackground',{enabled:pref.pc.trayBackground===true});
}
function traySettings(){
    if(!trayAllowed())return '';
    const on=pref.pc.trayBackground===true;
    return '<h3>Фоновый режим</h3><div class="settings">'+row('trayBackgroundToggle','monitor','Показывать значок Glass в системном трее','',on?'Вкл.':'Выкл.')+
       (on?row('trayBackgroundHide','arrow-down','Свернуть в системный трей'):'')+
       '</div><p>Сворачивайте Glass в трей явно: браузер остаётся запущенным и сохраняет текущие вкладки и загрузки. Открытие через значок быстрее повторного запуска. Обычная кнопка закрытия завершает работу. Автозапуска вместе с Windows нет.</p>';
}
function trayAction(action){
    if(!['trayBackgroundToggle','trayBackgroundHide'].includes(action))return false;
    if(!trayAllowed())return true;
    if(action==='trayBackgroundToggle'){
        pref.pc.trayBackground=pref.pc.trayBackground!==true;save(false);trayPreferences();renderConfig();
    }
    else if(pref.pc.trayBackground===true)host('trayHide');
    return true;
}
window.chrome?.webview?.addEventListener('message',e=>{
    if(e.data?.message!=='trayModeState'||!trayAllowed())return;
    if(typeof e.data.args?.enabled==='boolean'&&e.data.args.enabled!==(pref.pc.trayBackground===true)){
        // If the native icon could not be created, don't advertise a feature
        // as active and don't leave a hidden window with no way to restore it.
        pref.pc.trayBackground=e.data.args.enabled;save(false);
        if(active()?.config&&section==='Вкладки')renderConfig();
    }
});
