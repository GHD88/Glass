'use strict';
(()=>{
 const status=document.getElementById('status'),title=document.getElementById('title'),button=document.getElementById('continue');
 const bridge=window.chrome?.webview,webAuthn=window.SimpleWebAuthnBrowser;
 if(!bridge||!webAuthn||window!==window.top||!window.isSecureContext||!window.PublicKeyCredential){
  status.textContent='Откройте ключ доступа из приложения Glass. Если окно уже в Glass, проверьте поддержку Windows Hello или ключа безопасности.';
  return;
 }
 const fail=message=>{status.textContent=message+' Закройте окно и запустите операцию заново в Glass.';button.hidden=true;};
 const json=async(path,payload)=>{
  const response=await fetch(path,{method:'POST',credentials:'omit',cache:'no-store',redirect:'error',
   headers:{'Content-Type':'application/json'},body:JSON.stringify(payload)});
  if(!response.ok)throw new Error('Passkey request rejected');
  return response.json();
 };
 let bootstrapped=false;
 bridge.addEventListener('message',async event=>{
  const bootstrap=event.data;
  if(bootstrapped||bootstrap?.type!=='glassPasskeyBootstrap'||typeof bootstrap.browserToken!=='string'||!/^[a-f0-9]{64}$/.test(bootstrap.browserToken))return;
  bootstrapped=true;
  const browserToken=bootstrap.browserToken;
  try{
   const {mode,options}=await json('/api/passkey/options',{browserToken});
   if(mode!=='enroll'&&mode!=='login')throw new Error('Unknown mode');
   const enroll=mode==='enroll';
   title.textContent=enroll?'Добавить ключ доступа':'Вход по ключу доступа';
   status.textContent=enroll?'Подтвердите создание ключа в Windows Hello или на ключе безопасности.':'Выберите ключ доступа Glass и подтвердите вход на своём устройстве.';
   button.textContent=enroll?'Создать ключ доступа':'Подтвердить вход';
   button.hidden=false;
   button.addEventListener('click',async()=>{
    button.disabled=true;
    try{
     const response=await (enroll?webAuthn.startRegistration({optionsJSON:options}):webAuthn.startAuthentication({optionsJSON:options}));
     const result=await json('/api/passkey/finish',{browserToken,response});
     if(result.ok!==true)throw new Error('Passkey was not accepted');
     status.textContent=enroll?'Ключ доступа добавлен.':'Вход подтверждён.';
     button.hidden=true;
    }catch(error){
     fail(error?.name==='NotAllowedError'?'Операция отменена или истекло время ожидания.':'Не удалось проверить ключ доступа.');
    }
   },{once:true});
  }catch{fail('Не удалось начать проверку ключа доступа.');}
 });
})();
