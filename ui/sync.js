'use strict';
// A separate vault phrase stays in the shell. Only ciphertext crosses the native bridge.
const glassCloud=(()=>{
 const encoder=new TextEncoder(),decoder=new TextDecoder();
 let ctx=null,pending=null,status='Облачная синхронизация не подключена',remoteDevices=[];
 const remoteFold={},deviceNumbers=new Map(),remoteMount=new WeakMap();
 let remoteRevision=0,watchSequence=0,requestSequence=0,unlockGeneration=0;
 const handScope='device-links',guid=v=>typeof v==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v);
 let handPending=new Map(),handRemove=new Set(),handInbox=[],handPeers=[],handUnsupported=false;
 const handAge=7*86400000,handPresenceAge=5*60000,handPulse=60000;
 function validHandoff(v,now=Date.now()){
    if(!v||!guid(v.id)||!guid(v.from)||!guid(v.to)||v.from===v.to||!Number.isFinite(v.when)||v.when<now-handAge||v.when>now+300000)return null;
    const link=safeRemoteLink(v);
    return link?{id:v.id,from:v.from,to:v.to,when:v.when,uri:link.uri,title:link.title}:null;
 }
 function livePeer(v,now=Date.now()){
    return !!v&&guid(v.id)&&Number.isSafeInteger(v.seen)&&v.seen>=now-handPresenceAge&&v.seen<=now+300000;
 }
 function handTargets(c,now=Date.now()){
    return handPeers.filter(v=>v.id!==c.device&&livePeer(v,now)).map(v=>{
       const key='t:'+v.id;
       if(!deviceNumbers.has(key))deviceNumbers.set(key,deviceNumbers.size+1);
       const remote=remoteDevices.find(g=>g.device===v.id);
       return {number:deviceNumbers.get(key),device:v.id,label:remote?.links?.[0]?.label||''};
    }).sort((a,b)=>a.number-b.number);
 }
 function queueHandoff(){if(!ctx||incognito)return;if(ctx.busy){ctx.remoteDirty=true;return}clearTimeout(ctx.timer);ctx.timer=setTimeout(()=>tick(ctx),100)}
 async function exchangeHandoff(c){
    const current=()=>ctx===c&&glassLogin===c.login&&!incognito;
    if(!current()||!guid(c.device)||handUnsupported)return;
    for(const [id,entry] of handPending)if(!validHandoff(entry))handPending.delete(id);
    const outgoing=[...handPending.values()],remove=new Set(handRemove);
    for(let i=0;i<3;i++){
       const state=await request('pull',{scope:handScope});
       if(!current())return;
       if(state.unsupported||state.scope!==handScope){handUnsupported=true;handPending.clear();handPeers=[];if(outgoing.length)toast('Сервер пока не поддерживает отправку ссылок.');if(modal==='deviceHandoff')openHandoff();return}
       const raw=await read(c,state.payload,handScope);if(!current())return;
       const now=Date.now(),peersById=new Map(),entries=Array.isArray(raw?.items)?raw.items.slice(0,200).map(x=>validHandoff(x,now)).filter(Boolean):[];
       for(const entry of (Array.isArray(raw?.devices)?raw.devices.slice(0,128):[]))if(livePeer(entry,now)&&(!peersById.has(entry.id)||peersById.get(entry.id).seen<entry.seen))peersById.set(entry.id,{id:entry.id,seen:entry.seen});
       // Publish only a minute-bucket pulse. Avoid a continuous watch/write loop.
       const self={id:c.device,seen:Math.floor(now/handPulse)*handPulse};
       peersById.set(c.device,self);
       const devices=[self,...[...peersById.values()].filter(p=>p.id!==c.device).sort((a,b)=>b.seen-a.seen).slice(0,31)].sort((a,b)=>a.id.localeCompare(b.id));
       const freshIds=new Set(devices.filter(v=>livePeer(v,now)).map(v=>v.id));
       const next=entries.filter(x=>!(x.to===c.device&&remove.has(x.id)));
       const accepted=[],rejected=[];
       for(const entry of outgoing){
          // A CAS conflict repeats this check against the latest registry.
          if(next.some(x=>x.id===entry.id)){accepted.push(entry);continue}
          if(!validHandoff(entry,now)||!freshIds.has(entry.to)){rejected.push(entry);continue}
          if(next.length>=100){rejected.push(entry);continue}
          next.push(entry);accepted.push(entry);
       }
       const value={items:next,devices};
       if(!equal(raw,value)){
          const payload=await seal(c,value,handScope);if(!current())return;
          const result=await request('push',{scope:handScope,rev:state.rev,payload});if(!current())return;
          if(result.conflict)continue;
          if(result.unsupported||result.scope!==handScope){handUnsupported=true;handPeers=[];handPending.clear();if(modal==='deviceHandoff')openHandoff();return}
       }
       for(const x of outgoing)handPending.delete(x.id);
       for(const id of remove)handRemove.delete(id);
       const inbox=next.filter(x=>x.to===c.device).sort((a,b)=>b.when-a.when);
       const changed=!equal(inbox,handInbox)||!equal(devices.map(v=>v.id),handPeers.map(v=>v.id));const fresh=inbox.some(x=>!handInbox.some(y=>y.id===x.id));handInbox=inbox;handPeers=devices;
       if(accepted.length)toast('Ссылка сохранена в облаке для выбранного устройства.');
       if(rejected.length)toast('Часть ссылок не отправлена: устройство не в сети или очередь заполнена.');
       else if(!accepted.length&&fresh)toast('На это устройство отправлена ссылка. Откройте «На другое устройство» в G.');
       if(modal==='deviceHandoff'&&(changed||outgoing.length))openHandoff();
       return;
    }
    c.remoteDirty=true;
 }
 function openHandoff(){
    if(incognito)return;
    const previous=modal==='deviceHandoff'?$('handoffTarget')?.value:'';
    if(modal)dismiss();
    if(!ctx||!glassLogin){dialog('deviceHandoff','На другое устройство','external-link','<p>Войдите в Glass и подключите облачную синхронизацию.</p>');return}
    const snapshot=active(),source=snapshot&&!snapshot.home&&!snapshot.config?safeRemoteLink({uri:snapshot.uri,title:String(snapshot.title||snapshot.uri)}):null;
    const handContext=ctx,devices=handTargets(handContext);
    dialog('deviceHandoff','На другое устройство','external-link','<p>Ссылки зашифрованы вашим ключом синхронизации, открываются только по нажатию. Доступны 7 дней; просроченные записи удаляются при следующем обмене.</p>'+
      (handUnsupported?'<p>Требуется обновление сервера Glass.</p>':
       source&&devices.length?'<p>Ссылка (включая параметры адреса):</p><div id="handoffUrl"></div><label>Получатель <select id="handoffTarget"></select></label><button id="handoffSend" class="primary">Отправить</button>':
       '<p>Откройте сайт здесь и Glass с облачной синхронизацией на другом устройстве. После обмена появятся устройства, активные за последние 5 минут.</p>')+
      '<p id="handoffStatus" role="status"></p><h3>Полученные ссылки</h3><div id="handoffInbox"></div>');
    if(!$('handoffInbox'))return;
    if($('handoffUrl'))$('handoffUrl').textContent=source.uri;
    if($('handoffTarget'))for(const g of devices){const opt=document.createElement('option');opt.value=String(g.number);opt.textContent='Устройство '+g.number+(g.label?' · '+g.label:'');$('handoffTarget').append(opt)}
    if($('handoffTarget')&&devices.some(g=>String(g.number)===previous))$('handoffTarget').value=previous;
    if($('handoffSend'))$('handoffSend').onclick=()=>{
       if(ctx!==handContext||glassLogin!==handContext.login||incognito||!source||active()?.uri!==source.uri){toast('Страница изменилась. Откройте отправку повторно.');return}
       const target=handTargets(handContext).find(g=>String(g.number)===$('handoffTarget').value);
       if(!target||target.device===ctx.device){toast('Устройство больше не в сети. Обновите список.');openHandoff();queueHandoff();return}
       if(handPending.size>=10)return toast('Дождитесь отправки предыдущих ссылок.');
       const entry=validHandoff({id:crypto.randomUUID(),from:ctx.device,to:target.device,when:Date.now(),uri:source.uri,title:source.title});
       if(!entry)return;
       handPending.set(entry.id,entry);$('handoffStatus').textContent='Отправляем, дождитесь подтверждения облака…';$('handoffSend').disabled=true;queueHandoff();
    };
    if(handPending.size)$('handoffStatus').textContent='Ожидает отправки: '+handPending.size;
    for(const entry of handInbox){
       const box=document.createElement('div'),open=document.createElement('button'),remove=document.createElement('button');
       box.className='mediaCard';open.textContent=entry.title+' · '+domain(entry.uri);remove.textContent='Удалить';
       open.onclick=()=>{if(ctx===handContext&&glassLogin===handContext.login&&!incognito&&entry.to===ctx.device&&validHandoff(entry)){dismiss();createNewTab(true,entry.uri)}};
       remove.onclick=()=>{if(ctx===handContext&&glassLogin===handContext.login&&!incognito&&entry.to===ctx.device){handRemove.add(entry.id);handInbox=handInbox.filter(v=>v.id!==entry.id);openHandoff();queueHandoff()}};
       box.append(open,remove);$('handoffInbox').append(box)
    }
    if(!handInbox.length)$('handoffInbox').textContent='Нет полученных ссылок.';
    if(!handUnsupported&&!devices.length&&!ctx.busy)queueHandoff();
 }

 function say(s){
    status=s;
    for(const id of ['cloudState','profileCloudState','settingsCloudState']){
       const node=$(id);if(node&&node.textContent!==s)node.textContent=s;
    }
 }
 function stop(){unlockGeneration++;if(isDesktop&&pending){const old=pending;pending=null;old.no(Error('Синхронизация остановлена.'))}if(ctx){clearTimeout(ctx.timer);clearTimeout(ctx.watchTimer);host('account',{action:'watchCancel'});ctx.accounts=[];ctx.privateReady=false}ctx=null;remoteDevices=[];deviceNumbers.clear();remoteRevision++;handPending.clear();handRemove.clear();handInbox=[];handPeers=[];handUnsupported=false;
    for(const id in remoteFold)delete remoteFold[id];
    for(const id of ['remoteTabsMenu','remoteTabsRail']){const el=$(id);if(el){el.replaceChildren();remoteMount.delete(el)}}
    say('Облачная синхронизация не подключена');mountRemoteTabs()}
 function safeRemoteLink(item){
    if(!item||typeof item.title!=='string'||typeof item.uri!=='string'||item.uri.length>8192)return null;
    try{
       const u=new URL(item.uri);
       if(!(u.protocol==='https:'||u.protocol==='http:')||u.username||u.password)return null;
       return {uri:u.href,label:u.hostname,title:item.title.trim().slice(0,512)||u.hostname};
    }catch{return null}
 }
 function updateRemoteDevices(c,next){
    const groups=[];
    for(const [key,items] of Object.entries(next)){
       if(!key.startsWith('t:')||key==='t:'+c.device||!Array.isArray(items))continue;
       const links=items.slice(0,100).map(safeRemoteLink).filter(Boolean);
       if(!links.length)continue;
       if(!deviceNumbers.has(key))deviceNumbers.set(key,deviceNumbers.size+1);
       groups.push({number:deviceNumbers.get(key),device:key.slice(2),links});
       if(groups.length===12)break;
    }
    groups.sort((a,b)=>a.number-b.number);
    if(JSON.stringify(groups)!==JSON.stringify(remoteDevices)){remoteDevices=groups;remoteRevision++}
    mountRemoteTabs()
 }
 function mountRemoteTabs(){
    for(const id of ['remoteTabsMenu','remoteTabsRail']){
       const hostNode=$(id);
       if(!hostNode)continue;
       if(incognito){
          hostNode.hidden=true;hostNode.replaceChildren();remoteMount.delete(hostNode);continue;
       }
       hostNode.hidden=false;
       let tree=remoteMount.get(hostNode);
       if(!tree){
          const folder=document.createElement('details'),head=document.createElement('summary'),body=document.createElement('div');
          folder.className='remoteTabsFolder';body.className='remoteTabsContent';
          head.innerHTML=ico('folder')+'Другие устройства';
          folder.append(head,body);folder.open=!!remoteFold[id];
          folder.addEventListener('toggle',()=>{if(hostNode.contains(folder))remoteFold[id]=folder.open});
          hostNode.replaceChildren(folder);
          tree={head,body,revision:'',items:[],focus:new WeakMap()};remoteMount.set(hostNode,tree);
       }
       const phase=!glassLogin?'signed-out':!ctx?'disconnected':'connected';
       const revision=phase+':'+remoteRevision;
       if(tree.revision===revision)continue;
       const activeLink=tree.focus.get(document.activeElement);
       const hadFocus=tree.body.contains(document.activeElement);
       tree.revision=revision;tree.items=[];tree.body.replaceChildren();
       if(phase!=='connected'||!remoteDevices.length){
          const hint=document.createElement('p');
          hint.textContent=phase==='signed-out'?'Войдите в аккаунт Glass, чтобы увидеть вкладки.':
             phase==='disconnected'?'Подключите облачную синхронизацию в профиле.':
             'Откройте Glass на другом устройстве с тем же аккаунтом.';
          tree.body.append(hint);
       }else for(const group of remoteDevices){
          const section=document.createElement('section'),title=document.createElement('h4');
          title.textContent='Устройство '+group.number;section.append(title);tree.body.append(section);
          for(const item of group.links){
             const link=document.createElement('button'),site=document.createElement('small');
             link.type='button';link.textContent=item.title;site.textContent=item.label;link.append(site);
             link.setAttribute('aria-label',item.title+' · '+item.label+' · открыть в новой вкладке');
             link.onclick=()=>{if(!ctx||incognito)return;if(id==='remoteTabsMenu')dismiss();createNewTab(true,item.uri)};
             link.onauxclick=e=>{if(e.button===1&&ctx&&!incognito&&web(item.uri)){e.preventDefault();createNewTab(false,item.uri)}};
             const focusId=group.number+'\n'+item.uri;
             tree.items.push({link,focusId});tree.focus.set(link,focusId);section.append(link)
          }
       }
       if(hadFocus)(tree.items.find(x=>x.focusId===activeLink)?.link||tree.head).focus({preventScroll:true});
       if(id==='remoteTabsMenu'&&typeof anchorFlyout==='function')anchorFlyout();
    }
 }
 function request(action,extra={}){
    return new Promise((ok,no)=>{
       if(pending)return no(Error('Дождитесь окончания обмена.'));
       const ticket=isDesktop?++requestSequence:undefined;pending={ok,no,scope:extra.scope,ticket,action};host('account',{action,...extra,...(isDesktop?{ticket}:{})});
    })
 }
 function watch(c,delay=0){
    if(ctx!==c||incognito||glassLogin!==c.login)return;
    clearTimeout(c.watchTimer);
    c.watchTimer=setTimeout(()=>{
        if(ctx!==c||incognito||glassLogin!==c.login)return;
        c.watchTicket=++watchSequence;
        host('account',{action:'watch',ticket:c.watchTicket,version:c.watchVersion||''});
    },delay);
 }
 function watchReply(a){
    const c=ctx;
    if(!c||a.ticket!==c.watchTicket||incognito||glassLogin!==c.login)return;
    c.watchTicket=null;
    if(a.status===401){tick(c);return} // The ordinary request path handles session expiry.
    if(a.status!==200||typeof a.version!=='string'||!/^\d{1,20}:\d{1,20}$/.test(a.version)){
       const unsupported=a.status===404||a.status===405||a.status===400;
       c.watchDelay=unsupported?300000:Math.min(30000,Math.max(3000,(c.watchDelay||1500)*2));
       watch(c,c.watchDelay);return;
    }
    c.watchDelay=0;
    if(c.watchVersion!==a.version){
       c.watchVersion=a.version;
       if(c.busy)c.remoteDirty=true;
       else tick(c);
    }
    watch(c,200);
 }
 function reply(a){
   if(a.action==='watch'){watchReply(a);return;}
   const waiter=pending;
   if(!waiter||isDesktop&&(a.ticket!==waiter.ticket||a.action!==waiter.action))return;
   pending=null;
   if(a.status===401){
      glassLogin='';updateProfileButton();stop();
      if($('settingsCloudState'))renderExtras();
      // Keep the user's current page/dialog on background errors.
      if($('accountStatus'))accountPanel();
      return waiter.no(Error('Войдите снова.'))
   }
   if(['avatar','profile-name',handScope].includes(waiter.scope)&&(a.status===400||a.status===404))return waiter.ok({unsupported:true});
   if(a.status!==200){
      const reason=a.status===413?'Превышен размер облачной копии.':
        a.status===429?'Слишком много запросов.':
        a.network==='timeout'?'Сервер Glass не ответил вовремя.':
        a.network==='connection'?'Нет соединения с сервером Glass.':
        a.network==='response'?'Не удалось прочитать ответ сервера Glass.':
        'Обмен не завершён (код '+a.status+').';
      return waiter.no(Error(reason+' Повторим автоматически.'));
   }
   waiter.ok(a)
 }
 function pack(bytes){
    let out='';for(let i=0;i<bytes.length;i+=16384)out+=String.fromCharCode(...bytes.subarray(i,i+16384));
    return btoa(out)
 }
 function cipher(iv,scope){return scope?{name:'AES-GCM',iv,additionalData:encoder.encode('Glass/v1/'+scope)}:{name:'AES-GCM',iv}}
 async function seal(c,value,scope){
    const iv=crypto.getRandomValues(new Uint8Array(12));
    const blob=await crypto.subtle.encrypt(cipher(iv,scope),c.key,encoder.encode(JSON.stringify(value)));
    const raw=new Uint8Array(blob.byteLength+12);raw.set(iv);raw.set(new Uint8Array(blob),12);
    return pack(raw)
 }
 async function read(c,value,scope){
    if(!value)return {};
    const raw=Uint8Array.from(atob(value),v=>v.charCodeAt(0));
    const clear=await crypto.subtle.decrypt(cipher(raw.slice(0,12),scope),c.key,raw.slice(12));
    return JSON.parse(decoder.decode(clear))
 }
 function dbRead(){
    return database.then(db=>new Promise((resolve,reject)=>{
       const req=db.transaction('favorites').objectStore('favorites').getAll();
       req.onsuccess=()=>resolve(req.result);req.onerror=()=>reject(req.error)
    }))
 }
 const clean=l=>({uri:l.uri,title:String(l.title||l.uri).slice(0,512)});
 async function snapshot(c){
    const favorites=await dbRead();
    const m={theme:pref.theme.name,engine:pref.engine,scheme:pref.theme.mode||'dark'};
    for(const f of favorites)if(web(f.uri))m['b:'+f.uri]=clean(f);
    for(const room of pref.spaces){
       const prefix=encodeURIComponent(room.title)+':';
       m['r:'+prefix]=room.title;
       for(const l of room.quick)if(web(l.uri))m['q:'+prefix+l.uri]=clean(l);
       for(const g of room.groups){
          const k=prefix+encodeURIComponent(g.title)+':';
          m['g:'+k]=g.title;
          for(const l of g.links)if(web(l.uri))m['l:'+k+l.uri]=clean(l)
       }
    }
    for(const note of pref.notes||[])if(web(note.uri)&&typeof note.text==='string'){
       const key=pack(new Uint8Array(await crypto.subtle.digest('SHA-256',encoder.encode(JSON.stringify([note.uri,note.text])))));
       m['n:'+key]={...clean(note),text:note.text}
    }
    for(const mark of pref.readingMarks||[])if(web(mark.uri))m['p:'+mark.uri]={uri:mark.uri,ratio:mark.ratio};
    m['t:'+c.device]=[...tabs.values()].filter(t=>web(t.uri)&&!t.home&&!t.config&&!t.popupIntent).slice(0,100).map(clean);
    return m
 }
 const equal=(x,y)=>JSON.stringify(x)===JSON.stringify(y);
 function merge(base,mine,remote){
    const next={...remote};
    for(const k of Object.keys({...base,...mine})){
       if(k.startsWith('t:')&&!Object.hasOwn(mine,k))continue;
       if(equal(mine[k],base[k]))continue;
       if(!Object.hasOwn(base,k)&&Object.hasOwn(remote,k))continue;
       if(!equal(remote[k],base[k])&&Object.hasOwn(remote,k))continue;
       if(mine[k]===undefined)delete next[k];else next[k]=mine[k]
    }
    return next
 }
 async function applyChanges(c,before,next){
    const entries=Object.entries(next);
    const list=prefix=>entries.filter(([k])=>k.startsWith(prefix)).map(([,v])=>v);
    const valid=v=>v&&typeof v.title==='string'&&web(v.uri);
    const links=prefix=>list(prefix).filter(valid).map(clean);
    const db=await database;
    if(ctx!==c)return;
    const tx=db.transaction('favorites','readwrite'),store=tx.objectStore('favorites');
    for(const k of Object.keys({...before,...next}))if(k.startsWith('b:')&&!equal(before[k],next[k])){
        const uri=k.slice(2),r=store.get(uri);
        r.onsuccess=()=>{
           const old=r.result;
           if(!equal(old&&clean(old),before[k]))return;
           if(!next[k])store.delete(uri);
           else if(valid(next[k])&&next[k].uri===uri)store.put({...old,...clean(next[k])});
        }
    }
    await new Promise((ok,no)=>{tx.oncomplete=ok;tx.onabort=()=>no(tx.error)});
    if(ctx!==c)return;
    for(const title of list('r:')){
       if(typeof title!=='string'||!title||title.length>120)continue;
       const prefix=encodeURIComponent(title)+':';
       let room=pref.spaces.find(s=>s.title===title);
       if(!room){room={title,quick:[],groups:[],tasks:[],pairs:[]};pref.spaces.push(room)}
       room.quick=links('q:'+prefix);
       room.groups=list('g:'+prefix).filter(t=>typeof t==='string').map(t=>({
          title:t,icon:room.groups.find(g=>g.title===t)?.icon||'folder',links:links('l:'+prefix+encodeURIComponent(t)+':')
       }))
    }
    pref.notes=list('n:').filter(v=>valid(v)&&typeof v.text==='string').slice(0,100);
    localStorage.setItem('glass.notes.097',JSON.stringify(pref.notes));
    pref.readingMarks=list('p:').filter(v=>web(v?.uri)&&Number.isFinite(v.ratio)).slice(0,60);
    if(Object.hasOwn(engines,next.engine))pref.engine=next.engine;
    if(next.theme!==pref.theme.name&&Object.hasOwn(themes,next.theme)){
       chooseTheme(pref.theme,next.theme);apply(pref.theme)
    }
    if(['dark','light','auto'].includes(next.scheme)&&pref.theme.mode!==next.scheme){
       pref.theme.mode=next.scheme;apply(pref.theme)
    }
    save(false);drawHome();refreshBookmarks();
    for(const t of tabs.values())if(web(t.uri))isFavorite(t.uri,v=>{t.isFavorite=!!v;if(t===active())updateStar()})
 }
 const privateSync=createGlassVault({read,seal,request,say,current:c=>ctx===c&&!incognito&&glassLogin===c.login,refresh:()=>tick(ctx)});
 // Separate scope prevents legacy devices from dropping an unknown profile field.
 function allowedAvatar(value){
    if(value==='')return true;
    if(typeof value!=='string'||value.length>156000||
        !/^data:image\/png;base64,[A-Za-z0-9+/]+={0,2}$/.test(value))return false;
    try{
       const bytes=atob(value.slice(22,66));
       return bytes.slice(0,8)==='\x89PNG\r\n\x1a\n'&&bytes.slice(8,16)==='\0\0\0\rIHDR'&&
          bytes.slice(16,24)==='\0\0\0\x90\0\0\0\x90';
    }catch{return false}
 }
 async function exchangeAvatar(c){
    if(ctx!==c||incognito||typeof localProfileAvatar!=='function'||typeof profileAvatarKey!=='function')return;
    if(c.avatarUnsupported)return;
    const valid=()=>ctx===c&&glassLogin===c.login&&!incognito;
    const scope='avatar',cache=c.cache+'.avatar',key=profileAvatarKey(c.login);
    const local=()=>localProfileAvatar(c.login);
    const before=local();
    const old=await read(c,localStorage.getItem(cache),scope);
    if(!valid())return;
    const state=await request('pull',{scope});
    if(!valid())return;
    if(state.unsupported||state.scope!==scope){c.avatarUnsupported=true;return}
    const other=await read(c,state.payload,scope);
    if(!valid())return;
    if(state.rev&&(!state.payload||!allowedAvatar(other.photo)))throw Error('Некорректное фото в облаке Glass.');
    let photo=state.rev?other.photo:'';
    const changed=before!==old.photo&&(Object.hasOwn(old,'photo')||before!=='');
    if(allowedAvatar(before)&&changed&&(!state.rev||state.rev===old.rev||!state.payload)){
       const payload=await seal(c,{photo:before},scope);
       if(!valid())return;
       const next=await request('push',{scope,rev:state.rev,payload});
       if(!valid())return;
       if(next.unsupported||next.scope!==scope||next.conflict){c.avatarDirty=!!next.conflict;return}
       photo=before;state.rev=next.rev;
    }
    const cached=await seal(c,{photo,rev:state.rev},scope);
    if(!valid())return;
    if(local()!==before){c.avatarDirty=true;return}
    if(photo!==before){
       if(photo)localStorage.setItem(key,photo);else localStorage.removeItem(key);
       if(typeof refreshProfileIdentity==='function')refreshProfileIdentity();else updateProfileButton();
    }
    localStorage.setItem(cache,cached);
 }
 async function exchangeProfileName(c){
    if(ctx!==c||incognito||typeof localProfileName!=='function'||c.nameUnsupported)return;
    const valid=()=>ctx===c&&glassLogin===c.login&&!incognito;
    const scope='profile-name',cache=c.cache+'.name',key=profileNameKey(c.login);
    const local=()=>localProfileName(c.login),before=local();
    const old=await read(c,localStorage.getItem(cache),scope);
    if(!valid())return;
    const state=await request('pull',{scope});
    if(!valid())return;
    if(state.unsupported||state.scope!==scope){c.nameUnsupported=true;return}
    const other=await read(c,state.payload,scope);
    if(!valid())return;
    if(state.rev&&(!state.payload||typeof other.name!=='string'||cleanProfileName(other.name)!==other.name))throw Error('Некорректное имя профиля в облаке Glass.');
    let name=state.rev?other.name:'';
    const changed=before!==old.name&&(Object.hasOwn(old,'name')||before!=='');
    if(changed&&before!==name){
       const payload=await seal(c,{name:before},scope);
       if(!valid())return;
       const next=await request('push',{scope,rev:state.rev,payload});
       if(!valid())return;
       if(next.unsupported||next.scope!==scope||next.conflict){c.avatarDirty=!!next.conflict;return}
       name=before;state.rev=next.rev;
    }
    const cached=await seal(c,{name,rev:state.rev},scope);
    if(!valid())return;
    if(local()!==before){c.avatarDirty=true;return}
    if(name!==before){
       if(name)localStorage.setItem(key,name);else localStorage.removeItem(key);
       refreshProfileIdentity();
    }
    localStorage.setItem(cache,cached);
 }
 function notifyLocalChange(){
    const c=ctx;
    if(!c||incognito||glassLogin!==c.login)return;
    if(c.busy){c.avatarDirty=true;return}
    clearTimeout(c.timer);c.timer=setTimeout(()=>tick(c),650);
 }
 async function finish(c){
    if(ctx!==c||glassLogin!==c.login||glassOrigin!==c.origin)return;
    if(c.remember){host('rememberAccount',{key:c.remember,login:c.login,server:c.origin});c.remember=null}
    let photoError=false;
    try{await exchangeAvatar(c)}catch{photoError=true}
    if(ctx!==c)return;
    let nameError=false;
    try{await exchangeProfileName(c)}catch{nameError=true}
    if(ctx!==c)return;
    await privateSync.exchange(c);
    if(ctx!==c)return;
    let handIssue=false;
    try{await exchangeHandoff(c)}catch{handIssue=true}
    if(ctx!==c)return;
    if(handIssue&&modal==='deviceHandoff'&&$('handoffStatus'))$('handoffStatus').textContent='Отправка пока не подтверждена. Повторим автоматически.';
    say('Синхронизировано в '+new Date().toLocaleTimeString('ru-RU')+(photoError?' · Фото пока не обновилось.':c.avatarUnsupported?' · Этот сервер пока не синхронизирует фото.':'')+(nameError?' · Имя профиля пока не обновилось.':c.nameUnsupported?' · Этот сервер пока не синхронизирует имя.':''));
    if(!$('credentialForm'))render()
 }
 async function tick(c){
    if(!c||ctx!==c||c.busy)return;
    clearTimeout(c.timer);c.busy=true;
    try{
       const local=await snapshot(c);if(ctx!==c)return;
       let res=await request('pull');
       for(let tries=0;tries<4;tries++){
          if(ctx!==c)return;
          const remote=await read(c,res.payload);
          if(ctx!==c)return;
          if(res.rev>0&&res.rev===c.rev&&equal(local,c.base)){
             await finish(c);return
          }
          const next=merge(c.base,local,remote);
          if(!equal(remote,next)){
             const payload=await seal(c,next);
             if(ctx!==c)return;
             if(payload.length>3800000)throw Error('Превышен размер копии. Изменения остались на устройстве.');
             res=await request('push',{rev:res.rev,payload});
             if(res.conflict)continue;
          }
          if(ctx!==c)return;
          updateRemoteDevices(c,next);
          const visible={...next};for(const k in visible)if(k.startsWith('t:')&&k!=='t:'+c.device)delete visible[k];
          if(!equal(local,visible)){
             const latest=await snapshot(c);
             if(!equal(local,latest)){c.base=local;c.rev=null;throw Error('Есть новые изменения, повторим обмен.')}
             await applyChanges(c,local,visible);
          }
          c.base=visible;c.rev=res.rev;
          if(ctx!==c)return;
          const cache=await seal(c,visible);
          if(ctx!==c)return;
          localStorage.setItem(c.cache,cache);
          await finish(c);return
       }
       throw Error('Одновременные изменения. Повторим через несколько секунд.')
    }catch(e){
       if(ctx!==c)return;
       if(e.name==='OperationError'){stop();say('Не удалось открыть данные. Проверьте фразу синхронизации.');render()}
       else say(e.message)
    }finally{
       c.busy=false;const soon=c.avatarDirty;c.avatarDirty=false;
       const remote=c.remoteDirty;c.remoteDirty=false;
       if(ctx===c)c.timer=setTimeout(()=>tick(c),remote?0:soon?650:20000);
    }
 }
 async function enable(phrase){
    if(incognito||!glassLogin||!phrase||phrase.length<12)return say('Нужно не менее 12 символов.');
    stop();
    const name=glassLogin,origin=glassOrigin,generation=unlockGeneration;
    say('Открываем данные…');
    try{
       const material=await crypto.subtle.importKey('raw',encoder.encode(phrase),'PBKDF2',false,['deriveBits']);
       const bits=await crypto.subtle.deriveBits({name:'PBKDF2',salt:encoder.encode('Glass/v1/'+name),iterations:600000,hash:'SHA-256'},material,256);
       await openKey(pack(new Uint8Array(bits)),name,origin,generation,true)
    }catch{say('Не удалось открыть локальную копию. Введите прежнюю фразу синхронизации.');render()}
 }
 async function openKey(raw,name,origin,generation,remember){
       const current=()=>generation===unlockGeneration&&name===glassLogin&&origin===glassOrigin&&!incognito;
       if(!current())return;
       const key=await crypto.subtle.importKey('raw',Uint8Array.from(atob(raw),v=>v.charCodeAt(0)),{name:'AES-GCM'},false,['encrypt','decrypt']);
       const device=localStorage.getItem('glass.device')||crypto.randomUUID();localStorage.setItem('glass.device',device);
       if(!current())return;
       const service=typeof origin==='string'&&origin.startsWith('https://')?origin+':':'';
       const c={key,device,login:name,origin,cache:'glass.vault.'+service+name,remember:remember?raw:null};
       privateSync.init(c);
       c.base=await read(c,localStorage.getItem(c.cache));
       if(!current())return;
       ctx=c;mountRemoteTabs();render();watch(c);await tick(c)
 }
 async function restore(raw){const generation=++unlockGeneration;try{await openKey(raw,glassLogin,glassOrigin,generation,false)}catch{if(generation===unlockGeneration){stop();say('Введите прежнюю фразу синхронизации.');render()}}}
 function render(){
    const node=$('vault');if(!node)return;
    node.innerHTML='<h3>Облачная синхронизация</h3><p id="cloudState" role="status"></p>'+
       '<details><summary>Что синхронизируется</summary><p>Закладки, ссылки и группы в пространствах, заметки, позиция чтения, цветовая тема, поисковик и список открытых вкладок. Фото профиля, история посещений (в том числе открытые страницы поиска) и записи из «Паролей Glass» обмениваются в отдельных разделах, которые должен поддерживать сервер. Набор текста до отправки запроса, инкогнито, cookies, расширения и пароли WebView2 в облако не попадают.</p></details>'+
       (ctx?
       '<div class="welcomeActions"><button id="nowSync" class="primary" type="button">Синхронизировать сейчас</button></div><p>Вкладки с других устройств находятся в папке «Другие устройства» в списке вкладок и на боковой панели.</p>':
       '<p>После входа Glass пробует открыть зашифрованные данные. Если меняли пароль или использовали отдельную фразу, укажите прежнюю фразу, с которой подключали облако.</p>'+
       '<form id="cloudUnlock"><label class="setting">Фраза синхронизации<input autocomplete="off" type="password" minlength="12" maxlength="160" placeholder="От 12 символов" id="phrase" required></label><button class="primary" type="submit">Подключить облако</button></form>');
    say(status);
    privateSync.render(node,ctx);
    if(ctx){
       $('nowSync').onclick=()=>tick(ctx);
    }else $('cloudUnlock').onsubmit=e=>{e.preventDefault();const p=$('phrase').value;$('phrase').value='';enable(p)}
 }
 return {render,stop,reply,merge,enable,restore,notifyLocalChange,mountRemoteTabs,statusText:()=>status,historyOn:()=>!!ctx?.history,openHandoff}
})();

if(typeof isDesktop!=='undefined'&&isDesktop)glassCloud.mountRemoteTabs();
