'use strict';
let glassIdentityFlow=null,glassIdentityRequest=null,glassIdentityCache=null;
function glassIdentityBusy(){return !!glassIdentityFlow}
function glassIdentityMarkup(signed){
 if(!isDesktop||incognito)return '';
 return '<section class="glassProviderAuth"><h3>Внешние аккаунты</h3><div id="glassIdentityOptions"></div><p id="glassIdentityStatus" role="status">Проверяем доступные способы входа…</p><button id="glassIdentityServices" type="button" class="secondary">Все сервисы</button></section>';
}
function glassIdentityCan(provider,mode){
 if(!glassIdentityCache||glassIdentityCache.login!==glassLogin)return false;
 const p=glassIdentityCache.providers?.[provider];
 return mode==='login'?p?.signIn===true:mode==='link'?p?.link===true:false;
}
function glassConnectedProviders(){
 if(!glassLogin||glassIdentityCache?.login!==glassLogin)return [];
 const items=glassIdentityCache.providers||{};return ['google','yandex','apple','microsoft','github'].filter(p=>items[p]?.connected===true);
}
function requestGlassIdentityProviders(callback){
 if(!isDesktop||incognito)return;
 const ticket=crypto.randomUUID();glassIdentityRequest={ticket,login:glassLogin,callback};
 host('account',{action:'identityProviders',ticket});
}
function glassIdentityProvidersReply(data){
 if(!glassIdentityRequest||data.ticket!==glassIdentityRequest.ticket||glassIdentityRequest.login!==glassLogin)return;
 const request=glassIdentityRequest;glassIdentityRequest=null;
 glassIdentityCache={login:glassLogin,providers:data.providers||{},network:data.network,status:data.status};
 request.callback?.();
}
function glassConnectionError({network,status}){
 const issue={
  timeout:'Сервер не ответил вовремя.',connection:'Не удалось установить соединение.',
  reset:'Соединение с сервером было прервано.',refused:'Подключение было отклонено.',
  route:'Сеть не видит маршрут до сервера.',tls:'Windows не смогла проверить сертификат. Проверьте системную дату и время.',
  dns:'Не удалось найти адрес сервера (DNS).',proxy:'Не найден системный прокси Windows.',
  response:'Получен неожиданный ответ.'
 }[network]||(status>=500?'Сервис временно недоступен (HTTP '+status+').':'Сервер ответил кодом HTTP '+status+'.');
 return 'glass-browser.host67.com · '+issue;
}
function glassIdentityRender(){
 const list=$('glassIdentityOptions'),status=$('glassIdentityStatus');if(!list||!status)return;
 list.replaceChildren();let connected=glassConnectedProviders();const available=glassIdentityCache?.providers||{};
 const retry=document.createElement('button');
 retry.type='button';retry.className='secondary';retry.textContent='Проверить подключение';
 retry.disabled=!!glassIdentityFlow||accountBusy;
 retry.onclick=()=>{
   retry.disabled=true;status.textContent='Проверяем сервер Glass…';
   requestGlassIdentityProviders(()=>{
     glassIdentityRender();
     if(status.isConnected&&glassIdentityCache?.status===200&&!glassIdentityCache.network){
       status.textContent='Сервер входа Glass доступен.';
       if($('accountStatus')?.textContent.startsWith('glass-browser.host67.com'))$('accountStatus').textContent='';
     }
   });
 };
 if(glassIdentityCache?.login===glassLogin&&(glassIdentityCache.network||glassIdentityCache.status>=300)){
   status.textContent=glassConnectionError(glassIdentityCache);
   list.append(retry);return;
 }
 for(const [id,title] of [['google','Google'],['yandex','Яндекс'],['apple','Apple']]){
  const row=document.createElement('div');row.className='glassProviderRow';const label=document.createElement('strong');label.textContent=title;row.append(label);
  const button=document.createElement('button');button.type='button';button.className='secondary';
  if(connected.includes(id)){button.textContent='Подключён';button.disabled=true;}
  else if(glassIdentityCan(id,glassLogin?'link':'login')){button.textContent=glassLogin?'Подключить':'Продолжить с '+title;button.onclick=()=>beginGlassIdentity(id);button.disabled=!!glassIdentityFlow||accountBusy;}
  else{button.textContent=available[id]?.signIn===true&&glassLogin?'Войдите с паролем заново':'Пока недоступно';button.disabled=true;}
  row.append(button);list.append(row);
 }
 list.append(retry);
 status.textContent=glassIdentityCache?.login!==glassLogin?'Проверяем доступ…':(!glassLogin?'Внешний вход не открывает зашифрованные данные Glass.':'Доступ к файлам, почте и календарю выдаётся отдельно.');
 if(typeof position==='function')position();
}
function bindGlassIdentity(){
 const svc=$('glassIdentityServices');if(!svc)return;
 svc.onclick=()=>glassServicesHub.open();
 glassIdentityRender();requestGlassIdentityProviders(glassIdentityRender);
}
function beginGlassIdentity(provider){
 const mode=glassLogin?'link':'login';const status=$('glassIdentityStatus');
 if(!status||incognito||!isDesktop||glassIdentityFlow||accountBusy||glassPasskeyFlow||!glassIdentityCan(provider,mode)||provider!=='google')return;
 const ticket=crypto.randomUUID();glassIdentityFlow={ticket,provider,mode,first:returnWelcome,login:glassLogin};
 setAccountFormBusy(true);const passkey=$('glassPasskeyButton');if(passkey)passkey.disabled=true;
 glassIdentityRender();status.textContent=mode==='link'?'Подтвердите привязку Google в безопасном внешнем окне. Glass вернётся на передний план после проверки.':'Подтвердите вход Google в безопасном внешнем окне. После проверки вернёмся в Glass.';
 host('account',{action:'identityStart',provider,mode,ticket});
}
function cancelGlassIdentity(){
 glassIdentityRequest=null;
 if(!glassIdentityFlow)return;
 glassIdentityFlow=null;host('account',{action:'identityCancel'});
}
function glassIdentityReply(result){
 const flow=glassIdentityFlow;
 if(!flow||result.ticket!==flow.ticket||glassLogin!==flow.login)return;
 glassIdentityFlow=null;setAccountFormBusy(false);const passkey=$('glassPasskeyButton');if(passkey)passkey.disabled=false;
 if(result.state==='ready'&&flow.mode==='login'&&typeof result.login==='string'){
  glassLogin=result.login;glassOrigin=result.server;glassIdentityCache={login:glassLogin,providers:{google:{connected:true,signIn:true,link:false}}};
  updateProfileButton();accountPanel(false,flow.first);const info=$('glassIdentityStatus');if(info)info.textContent='Вход выполнен. Для синхронизации отдельно задайте или введите свою фразу.';return;
 }
 if(result.state==='ready')requestGlassIdentityProviders(glassIdentityRender);
 glassIdentityRender();const status=$('glassIdentityStatus');if(status)status.textContent=result.state==='ready'?'Аккаунт подключён.':result.state==='cancelled'?'Вход отменён.':result.status===403?'Вход пока не разрешён. Проверьте тестового пользователя.':result.status===503?'Не удалось подключиться. Попробуйте позже.':'Вход не подтверждён. Попробуйте снова.';
}
