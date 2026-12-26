'use strict';
const cloud=(()=>{
 const {pack,read,seal,dbRead,clean,merge,equal,createGlassVault,glassPasswordGenerate}=sharedCloudCore();
 const requests=new Map(),encoder=new TextEncoder(),own=(o,k)=>Object.prototype.hasOwnProperty.call(o,k);
 let ticket=0,ctx=null,auth=false,status='',timer,serial=0;
 const connected=c=>ctx===c&&!!c;
 const service='https://glass-browser.host67.com';
 const safeLink=v=>!!(v&&typeof v.title==='string'&&typeof v.uri==='string'&&web(v.uri));
 function transport(action,body={},token='',session){
    const id=++ticket;
    return new Promise((ok,no)=>{
       const t=setTimeout(()=>{requests.delete(id);no(Error('Истекло время ожидания. Повторите попытку.'))},50000);
       requests.set(id,result=>{clearTimeout(t);ok(result)});
       host('account',{ticket:id,action,body,token,...(session?{session}:{})});
    })
 }
 function receive(a){const done=requests.get(a.ticket);requests.delete(a.ticket);done?.(a)}
 function say(text){status=text;if($('cloudState'))$('cloudState').textContent=text}
 function schedule(c,delay=18000){
    if(!connected(c))return;
    clearTimeout(timer);
    if(!document.hidden)timer=setTimeout(()=>tick(c),delay);
 }
 function changed(){if(ctx){ctx.dirty=true;if(!ctx.busy)schedule(ctx,1000)}}
 async function request(action,body={}){
    const c=ctx;if(!c)throw Error('Войдите снова.');
    const r=await transport(action,body,c.token);
    if(!connected(c))throw Error('Аккаунт изменился.');
    if(r.status===401){await signOut(c,true);throw Error('Сеанс завершён. Войдите снова.')}
    if(r.status!==200)throw Error(r.status===429?'Слишком много запросов. Повторим позже.':r.status===413?'Облачная копия превышает допустимый размер.':'Сервер недоступен. Повторим автоматически.');
    return r.data
 }
 const vault=createGlassVault({read,seal,request,say,current:connected,refresh:()=>tick(ctx)});
 async function derive(phrase,salt){
    const raw=await crypto.subtle.importKey('raw',encoder.encode(phrase),'PBKDF2',false,['deriveBits']);
    return new Uint8Array(await crypto.subtle.deriveBits({name:'PBKDF2',salt:encoder.encode(salt),iterations:600000,hash:'SHA-256'},raw,256))
 }
 async function start(session,remember){
    const {login,token,raw}=session;
    if(!/^[a-z0-9._-]{3,32}$/.test(login)||!token||!raw)return;
    const key=await crypto.subtle.importKey('raw',Uint8Array.from(atob(raw),v=>v.charCodeAt(0)),{name:'AES-GCM'},false,['encrypt','decrypt']);
    const device=localStorage.getItem('glass.device')||crypto.randomUUID();
    localStorage.setItem('glass.device',device);
    const c={login,token,device,key,cache:'glass.vault.'+service+':'+login,peers:[],base:{},status:''};
    vault.init(c);
    c.base=await read(c,localStorage.getItem(c.cache));
    clearTimeout(timer);ctx=c;
    if(remember){
       const r=await transport('remember',{},'',session);
       if(r.status!==200)c.sessionOnly=true;
    }
    if(!connected(c))return;
    if(sheet==='account')panel();
    await tick(c);
 }
 async function login(form,register){
    if(auth||ctx)return;
    auth=true;const button=form.querySelector('button[type=submit]');button.disabled=true;
    const name=form.elements.username.value.toLowerCase(),phrase=form.elements.password.value;
    form.elements.password.value='';say('Подключение…');
    try{
       const password=Array.from(await derive(phrase,'Glass/account/v2/'+name),v=>v.toString(16).padStart(2,'0')).join('');
       const r=await transport(register?'register':'login',{login:name,password});
       if(r.status!==200||!r.data?.token||r.data.login!==name){
           say(({401:'Проверьте логин и пароль.',409:'Логин занят. Попробуйте войти.',429:'Повторите вход через несколько минут.'})[r.status]||'Нет подключения к Glass. Проверьте сеть и повторите.');return
       }
       const raw=pack(await derive(phrase,'Glass/v1/'+name));
       await start({login:name,token:r.data.token,raw},true)
    }catch{say('Не удалось открыть хранилище. Проверьте подключение и доступ к данным приложения.')}
    finally{auth=false;button.disabled=false}
 }
 async function signOut(c,expired=false){
    if(!connected(c))return;
    clearTimeout(timer);clearTimeout(c.timer);ctx=null;serial++;
    c.accounts=[];c.peers=[];c.privateReady=false;
    const token=c.token;c.token='';c.key=null;
    status=expired?'Сеанс завершён. Войдите снова.':'Вы вышли из аккаунта.';
    if(['account','credentials','editPassword','peers','signOut'].includes(sheet))panel();
    try{
       const cleared=await transport('forget');
       if(cleared.status!==200)throw Error();
       if(!expired&&(await transport('logout',{},token)).status!==200) say('Данные входа удалены с устройства. Сервер не подтвердил выход.');
    }catch{say('Не удалось подтвердить выход. Проверьте хранилище устройства.')}
 }
 async function snapshot(c){
    const out={theme:state.theme,engine:state.engine,scheme:state.mode};
    for(const f of await dbRead())if(safeLink(f))out['b:'+f.uri]=clean(f);
    for(const r of state.rooms){
       const p=encodeURIComponent(r.title)+':';out['r:'+p]=r.title;
       for(const q of r.quick)if(safeLink(q))out['q:'+p+q.uri]=clean(q);
       for(const g of r.groups){
          const k=p+encodeURIComponent(g.title)+':';out['g:'+k]=g.title;
          for(const l of g.links)if(safeLink(l))out['l:'+k+l.uri]=clean(l)
       }
    }
    out['t:'+c.device]=tabs.filter(t=>web(t.uri)).slice(0,100).map(clean);
    return out
 }
 function owned(k,c){return /^(?:theme$|scheme$|engine$|[brqgl]:)/.test(k)||k==='t:'+c.device}
 async function apply(c,before,next){
    const entries=Object.entries(next);
    const names=p=>entries.filter(([k,v])=>k.startsWith(p)&&typeof v==='string'&&v&&v.length<=120).map(([,v])=>v);
    const links=p=>entries.filter(([k,v])=>k.startsWith(p)&&safeLink(v)).map(([,v])=>link(v));
    const rooms=names('r:').map(title=>{
       const p=encodeURIComponent(title)+':';
       return {title,quick:links('q:'+p),groups:names('g:'+p).map(g=>({title:g,links:links('l:'+p+encodeURIComponent(g)+':')}))}
    });
    const was=room().title;
    await write('favorites',store=>{
       if(!connected(c))return;
       for(const k of Object.keys({...before,...next}))if(k.startsWith('b:')&&!equal(before[k],next[k])){
          const uri=k.slice(2),r=store.get(uri);
          r.onsuccess=()=>{
             if(!connected(c)||!equal(r.result&&clean(r.result),before[k]))return;
             if(!next[k])store.delete(uri);
             else if(safeLink(next[k])&&next[k].uri===uri)store.put(clean(next[k]));
          }
       }
    },false);
    if(!connected(c)||c.dirty)return;
    if(rooms.length){state.rooms=rooms;state.room=Math.max(0,rooms.findIndex(r=>r.title===was))}
    if(own(themes,next.theme))state.theme=next.theme;
    if(['light','dark','auto'].includes(next.scheme))state.mode=next.scheme;
    if(own(providers,next.engine))state.engine=next.engine;
    paint();drawHome();save(false);
    if(sheet==='themes')settings();
    if(sheet==='favorites')await fill()
 }
 async function exchange(c){
    const local=await snapshot(c);if(!connected(c))return;
    let r=await request('pull');
    for(let i=0;i<4;i++){
       const remote=await read(c,r.payload);if(!connected(c))return;
       const next=merge(c.base,local,remote);
       if(!equal(remote,next)){
          const payload=await seal(c,next);
          if(!connected(c))return;
          if(payload.length>3800000)throw Error('Копия слишком велика для синхронизации.');
          r=await request('push',{rev:r.rev,payload});
          if(r.conflict)continue;
       }
       const visible=Object.fromEntries(Object.entries(next).filter(([k])=>owned(k,c)));
       c.peers=Object.entries(next).filter(([k,v])=>k.startsWith('t:')&&k!=='t:'+c.device&&Array.isArray(v)).flatMap(([,items])=>items.filter(safeLink).map(link));
       if(!equal(visible,local)&&!c.dirty&&equal(local,await snapshot(c)))await apply(c,local,visible);
       if(!connected(c))return;
       // Do not turn edits made during an exchange into remote deletions.
       c.base=c.dirty?local:visible;
       const encrypted=await seal(c,c.base);
       if(!connected(c))return;
       localStorage.setItem(c.cache,encrypted);
       await vault.exchange(c);
       return
    }
    throw Error('Одновременные изменения. Повторим обмен.')
 }
 async function tick(c){
    if(!connected(c)||c.busy)return;
    c.busy=true;c.dirty=false;clearTimeout(timer);clearTimeout(c.timer);
    say('Синхронизация…');
    try{
       await exchange(c);if(!connected(c))return;
       say('Обновлено в '+new Date().toLocaleTimeString('ru-RU')+(c.sessionOnly?' · Вход до перезапуска':''));
       if(sheet==='account')panel();
       if(sheet==='credentials')passwords(c);
       if(sheet==='history')await fill()
    }catch(e){if(connected(c))say(e.name==='OperationError'?'Не удалось расшифровать данные. Проверьте пароль.':e.message)}
    finally{c.busy=false;schedule(c,c.dirty?1200:30000)}
 }
 function panel(register=false){
    const c=ctx;
    if(!c){
       show('account',register?'Создать аккаунт Glass':'Войти в Glass',
         '<form class="cloudForm" id="cloudLogin"><p>После входа Glass объединит закладки, историю, группы, настройки и открытые вкладки с другими устройствами. Пароли Glass хранятся в зашифрованном виде.</p>'+
         '<label>Логин<input required name="username" autocomplete="username" autocapitalize="off" spellcheck="false" maxlength="32" pattern="[a-zA-Z0-9._\\-]{3,32}" placeholder="Латиница, от 3 до 32 символов"></label>'+
         '<label>Пароль<input required name="password" type="password" minlength="'+(register?12:6)+'" maxlength="128" autocomplete="'+(register?'new':'current')+'-password" placeholder="'+(register?'Минимум 12 символов':'Пароль Glass')+'"></label>'+
         '<p id="cloudState" role="status">'+esc(status)+'</p><button class="primary" type="submit">'+(register?'Создать аккаунт':'Войти')+'</button></form>'+
         row(register?'account':'register','user-round',register?'Уже есть аккаунт':'Создать аккаунт'));
       const form=$('cloudLogin');form.onsubmit=e=>{e.preventDefault();login(form,register)};return;
    }
    show('account','Аккаунт Glass','<div class="cloudHero"><b>'+esc(c.login[0].toUpperCase())+'</b><strong>'+esc(c.login)+'</strong><p id="cloudState" role="status">'+esc(status)+'</p></div>'+
      row('syncNow','refresh-cw','Обновить сейчас')+
      row('peers','monitor','Вкладки с других устройств',0,c.peers.length+' стр.')+
      row('credentials','lock-keyhole','Пароли Glass',0,c.privateReady?String(c.accounts.length):'Обновление…')+
      row('favorites','bookmark','Закладки')+row('history','history','История',0,String(c.historyCount??''))+
      row('signOut','user-round','Выйти из аккаунта'))
 }
 function passwords(c){
    show('credentials','Пароли Glass','<p>Пароли синхронизируются с другими устройствами. Изменения и удаление передаются в аккаунт.</p>'+
       row('password','plus','Добавить пароль',-1)+c.accounts.map((x,i)=>row('password','lock-keyhole',domain(x.origin),i,x.login)).join(''));
 }
 function edit(c,id){
    const old=c.accounts[id];if(!c.privateReady||(!old&&id!==-1))return;
    const revision=c.passRev;
    show('editPassword',old?'Изменить пароль':'Добавить пароль',
      '<form class="cloudForm" id="credentialForm" autocomplete="off">'+
      '<label>Сайт HTTPS<input name="site" type="text" required autocapitalize="off" maxlength="250" placeholder="example.org"></label>'+
      '<label>Логин<input name="login" required autocapitalize="off" maxlength="320"></label>'+
      '<label>Пароль<input name="secret" type="password" required autocomplete="new-password" maxlength="1024"></label>'+
      '<div class="passwordActions"><button type="button" id="reveal">Показать</button><button type="button" id="generate">Сгенерировать</button></div>'+
      '<p id="cloudState" role="status"></p><button class="primary" type="submit">Сохранить</button>'+
      (old?'<button type="button" class="danger" id="deleteCredential">Удалить</button>':'')+'</form>');
    const form=$('credentialForm'),{site,login,secret}=form.elements;
    site.value=old?.origin||(active.uri.startsWith('https:')?new URL(active.uri).origin:'');
    login.value=old?.login||'';secret.value=old?.secret||'';
    $('reveal').onclick=e=>{secret.type=secret.type==='password'?'text':'password';e.target.textContent=secret.type==='password'?'Показать':'Скрыть'};
    $('generate').onclick=()=>{secret.value=glassPasswordGenerate();secret.focus()};
    const commit=async item=>{
       if(!connected(c)||c.passRev!==revision)return say('Запись изменилась. Откройте её заново.');
       const updated=c.accounts.filter(v=>v.id!==old?.id);
       if(item)updated.push(item);
       if(await vault.change(c,updated)&&connected(c)&&sheet==='editPassword')passwords(c)
    };
    if(old)$('deleteCredential').onclick=e=>{
       if(e.target.dataset.ask)return commit(null);
       e.target.dataset.ask='1';e.target.textContent='Удалить на всех устройствах?';
    };
    form.onsubmit=e=>{
       e.preventDefault();const url=address(site.value,false),name=login.value.trim();
       if(!url.startsWith('https:')||!name)return say('Укажите HTTPS-сайт и логин.');
       const origin=new URL(url).origin;
       if(c.accounts.some(x=>x.id!==old?.id&&x.origin===origin&&x.login===name))return say('Этот логин уже сохранён.');
       commit({id:old?.id||crypto.randomUUID(),origin,login:name,secret:secret.value});
    }
 }
 function action(a,id){
    const c=ctx;
    if(a==='account'||a==='register'){panel(a==='register');return true}
    if(!c)return false;
    switch(a){
       case 'syncNow':if(!c.busy)tick(c);break;
       case 'credentials':if(c.privateReady)passwords(c);else toast('Пароли ещё не загружены');break;
       case 'password':edit(c,id);break;
       case 'peers':{
           const list=c.peers.slice();
           show('peers','На других устройствах',list.length?list.map((v,i)=>row('peer','globe',v.title,i,domain(v.uri))).join(''):'<p>Откройте сайт на другом устройстве с этим аккаунтом Glass.</p>');
           c.list=list;break;
       }
       case 'peer':if(c.list?.[id])navigate(c.list[id].uri);break;
       case 'signOut':show('signOut','Выйти из Glass?','<p>Синхронизация остановится. Локальные закладки, вкладки и история останутся на этом устройстве. Пароли аккаунта станут недоступны.</p>'+row('confirmLeave','user-round','Выйти')+row('account','chevron-left','Отмена'));break;
       case 'confirmLeave':signOut(c);break;
       default:return false;
    }
    return true
 }
 async function restore(){
    if(!window.GlassAndroid&&!window.webkit?.messageHandlers?.glass)return;
    const n=++serial;
    try{const r=await transport('restore');if(!auth&&!ctx&&n===serial&&r.status===200&&r.data?.token)await start(r.data,false)}
    catch{say('Не удалось восстановить вход на этом устройстве.')}
 }
 document.addEventListener('visibilitychange',()=>{
    if(document.hidden){clearTimeout(timer);if(sheet==='editPassword'&&ctx)passwords(ctx)}
    else if(ctx)schedule(ctx,500)
 });
 return {action,receive,changed,restore,loginName:()=>ctx?.login||''}
})();
window.glassSyncReady=true;
cloud.restore();

