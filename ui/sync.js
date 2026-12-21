'use strict';
// A separate vault phrase stays in the shell. Only ciphertext crosses the native bridge.
const glassCloud=(()=>{
 const encoder=new TextEncoder(),decoder=new TextDecoder();
 let ctx=null,pending=null,status='Синхронизация выключена',remoteTabs=[];
 function say(s){status=s;if($('cloudState'))$('cloudState').textContent=s;if($('profileCloudState'))$('profileCloudState').textContent=s}
 function stop(){if(ctx){clearTimeout(ctx.timer);ctx.accounts=[];ctx.privateReady=false}ctx=null;remoteTabs=[];say('Синхронизация выключена')}
 function request(action,extra={}){
    return new Promise((ok,no)=>{
       if(pending)return no(Error('Дождитесь окончания обмена.'));
       pending={ok,no};host('account',{action,...extra});
    })
 }
 function reply(a){
   const waiter=pending;pending=null;
   if(!waiter)return;
   if(a.status===401){glassLogin='';updateProfileButton();stop();accountPanel();return waiter.no(Error('Войдите снова.'))}
   if(a.status!==200)return waiter.no(Error(a.status===413?'Слишком большой объём данных.':'Сервер недоступен. Повторим автоматически.'));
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
    const m={theme:pref.theme.name,engine:pref.engine};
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
    m['t:'+c.device]=[...tabs.values()].filter(t=>web(t.uri)&&!t.home&&!t.config).slice(0,100).map(clean);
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
       Object.assign(pref.theme,{name:next.theme,bg:next.theme,color:themes[next.theme][0]});delete pref.theme.image;apply(pref.theme)
    }
    save();drawHome();refreshBookmarks();
    for(const t of tabs.values())if(web(t.uri))isFavorite(t.uri,v=>{t.isFavorite=!!v;if(t===active())updateStar()})
 }
 const privateSync=createGlassVault({read,seal,request,say,current:c=>ctx===c&&!incognito&&glassLogin===c.login,refresh:()=>tick(ctx)});
 async function finish(c){
    if(ctx!==c)return;
    if(c.remember){host('rememberAccount',{key:c.remember});c.remember=null}
    await privateSync.exchange(c);
    if(ctx!==c)return;
    say('Синхронизировано в '+new Date().toLocaleTimeString('ru-RU'));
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
          remoteTabs=Object.entries(next).filter(([k,v])=>k.startsWith('t:')&&k!=='t:'+c.device&&Array.isArray(v)).flatMap(([,v])=>v.filter(t=>web(t?.uri)&&typeof t.title==='string'));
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
    }finally{c.busy=false;if(ctx===c)c.timer=setTimeout(()=>tick(c),20000)}
 }
 async function enable(phrase){
    if(incognito||!glassLogin||!phrase||phrase.length<12)return say('Нужно не менее 12 символов.');
    stop();
    const name=glassLogin;
    say('Открываем данные…');
    try{
       const material=await crypto.subtle.importKey('raw',encoder.encode(phrase),'PBKDF2',false,['deriveBits']);
       const bits=await crypto.subtle.deriveBits({name:'PBKDF2',salt:encoder.encode('Glass/v1/'+name),iterations:600000,hash:'SHA-256'},material,256);
       await openKey(pack(new Uint8Array(bits)),name,true)
    }catch{say('Не удалось открыть локальную копию. Введите прежнюю фразу синхронизации.');render()}
 }
 async function openKey(raw,name,remember){
       const key=await crypto.subtle.importKey('raw',Uint8Array.from(atob(raw),v=>v.charCodeAt(0)),{name:'AES-GCM'},false,['encrypt','decrypt']);
       const device=localStorage.getItem('glass.device')||crypto.randomUUID();localStorage.setItem('glass.device',device);
       const service=typeof glassOrigin==='string'&&glassOrigin.startsWith('https://')?glassOrigin+':':'';
       const c={key,device,login:name,cache:'glass.vault.'+service+name,remember:remember?raw:null};
       privateSync.init(c);
       c.base=await read(c,localStorage.getItem(c.cache));
       if(name!==glassLogin||incognito)return;
       ctx=c;render();await tick(c)
 }
 async function restore(raw){try{await openKey(raw,glassLogin,false)}catch{stop();say('Введите прежнюю фразу синхронизации.');render()}}
 function render(){
    const node=$('vault');if(!node)return;
    node.innerHTML='<h3>Синхронизация</h3><p id="cloudState"></p>'+(ctx?
       '<div class="welcomeActions"><button id="nowSync" class="primary">Обновить</button></div><h3>Вкладки с других устройств</h3>'+(remoteTabs.map((t,i)=>'<button class="secondary" data-remote="'+i+'">'+h(t.title)+' · '+h(domain(t.uri))+'</button>').join('')||'<p>Пока нет открытых страниц.</p>'):
       '<p>Glass автоматически открывает данные после входа. Для профилей со старой отдельной фразой требуется ввести её один раз.</p><label class="setting">Прежняя фраза<input autocomplete="off" type="password" maxlength="160" placeholder="От 12 символов" id="phrase"></label><button class="primary" id="onSync">Продолжить</button>');
    say(status);
    privateSync.render(node,ctx);
    if(ctx){
       $('nowSync').onclick=()=>tick(ctx);
       for(const b of node.querySelectorAll('[data-remote]'))b.onclick=()=>{dismiss();createNewTab(true,remoteTabs[b.dataset.remote].uri)}
    }else $('onSync').onclick=()=>{const p=$('phrase').value;$('phrase').value='';enable(p)}
 }
 return {render,stop,reply,merge,enable,restore,statusText:()=>status,historyOn:()=>!!ctx?.history}
})();
