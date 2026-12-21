'use strict';
function createGlassVault({read,seal,request,say,current,refresh}){

 const urlKey=s=>{try{const u=new URL(s.includes('://')?s:'https://'+s);return u.protocol==='https:'&&!u.username&&!u.password?u.origin:''}catch{return ''}};
 const key=(c,kind)=>c.cache+'.'+kind;
 function init(c){
    c.history=true;
    c.passwords=true;
    c.accounts=[];c.privateReady=false;
 }
 async function remote(c,scope){
    if(!current(c))return;
    const state=await request('pull',{scope});
    if(state.scope!==scope)throw Error('Для истории и паролей обновите сервер Glass.');
    return {rev:state.rev,data:await read(c,state.payload,scope)}
 }
 async function write(c,scope,rev,data){
    const payload=await seal(c,data,scope);
    if(payload.length>3800000)throw Error('Слишком много данных для обмена. Изменения не отправлены.');
    if(!current(c))return false;
    const result=await request('push',{scope,rev,payload});
    if(result.scope!==scope||result.conflict)throw Error('На другом устройстве есть изменения. Обновите список и повторите.');
    return true
 }
 function localVisits(db){
    return new Promise((ok,no)=>{
       const tx=db.transaction('history'),r=tx.objectStore('history').index('timestamp').openCursor(null,'prev');
       const rows=new Map();
       tx.onabort=()=>no(tx.error);
       r.onsuccess=()=>{
          const cursor=r.result;
          if(!cursor)return ok(rows);
          const {uri,timestamp,title}=cursor.value,when=+timestamp;
          if(web(uri)&&Number.isSafeInteger(when)&&when>0)rows.set(when+' '+uri,{id:cursor.primaryKey,title:String(title||uri).slice(0,512)});
          cursor.continue()
       }
    })
 }
 function split(k){
    const i=k.indexOf(' '),uri=k.slice(i+1),time=Number(k.slice(0,i));
    return i>0&&Number.isSafeInteger(time)&&time>0&&time<=Date.now()+86400000&&web(uri)?{uri,timestamp:new Date(time)}:null
 }
 // Separate encrypted records by month, so total history size is independent of request size.
 const month=k=>new Date(Number(k.slice(0,k.indexOf(' ')))).toISOString().slice(0,7);
 const cacheDb=new Promise((resolve,reject)=>{
    const req=indexedDB.open('GlassHistorySync',1);
    req.onupgradeneeded=()=>req.result.createObjectStore('encrypted');
    req.onsuccess=()=>resolve(req.result);req.onerror=()=>reject(req.error);
 });
 async function cached(c,scope){
    const db=await cacheDb;
    const value=await new Promise((ok,no)=>{
       const q=db.transaction('encrypted').objectStore('encrypted').get(key(c,scope));
       q.onsuccess=()=>ok(q.result);q.onerror=()=>no(q.error);
    });
    return value?{rev:value.rev,data:await read(c,value.payload,'local-'+scope)}:null;
 }
 async function saveCache(c,scope,rev,data){
    const db=await cacheDb,payload=await seal(c,data,'local-'+scope);
    if(!current(c))return;
    await new Promise((ok,no)=>{
       const tx=db.transaction('encrypted','readwrite');
       tx.objectStore('encrypted').put({rev,payload},key(c,scope));
       tx.oncomplete=ok;tx.onabort=()=>no(tx.error)
    });
 }
 async function history(c){
    const db=await database,rows=await localVisits(db);
    if(!current(c))return;
    const index=await request('historyIndex');
    if(!Array.isArray(index.entries))throw Error('Для полной истории потребуется обновить сервер Glass.');
    const versions=new Map(index.entries.filter(v=>/^history\/\d{4}-\d{2}$/.test(v.scope)).map(v=>[v.scope,v.rev]));
    const groups=new Map();
    const group=(scope)=>{if(!groups.has(scope))groups.set(scope,new Map());return groups.get(scope)};
    for(const [k,row] of rows)group('history/'+month(k)).set(k,row);
    const legacy=await read(c,localStorage.getItem(key(c,'visits')),'local-history');
    // RC5 could have history on the server that this device never downloaded.
    if(!c.legacyVisits){
       const state=await remote(c,'history');
       c.legacyVisits=state.data;
    }
    const legacyGroups=new Map();
    for(const [k,title] of Object.entries(c.legacyVisits)){
       if(!split(k)||typeof title!=='string')continue;
       const scope='history/'+month(k);
       if(versions.has(scope))continue;
       if(!legacyGroups.has(scope))legacyGroups.set(scope,{});
       legacyGroups.get(scope)[k]=title;
    }
    const scopes=new Set([...versions.keys(),...groups.keys(),...legacyGroups.keys()]);
    let total=0;
    for(const scope of [...scopes].sort().reverse()){
       if(!current(c))return;
       const visits=groups.get(scope)||new Map();
       const cache=await cached(c,scope);
       const local=Object.fromEntries([...visits].map(([k,v])=>[k,v.title]));
       if(cache&&cache.rev===versions.get(scope)&&JSON.stringify(cache.data)===JSON.stringify(local)){total+=visits.size;continue}
       const previous=await remote(c,scope);
       if(!current(c))return;
       let data=previous.data;
       if(!previous.rev)data=legacyGroups.get(scope)||{};
       const old=cache?.data||Object.fromEntries(Object.entries(legacy).filter(([k])=>split(k)&&'history/'+month(k)===scope));
       const merged=new Map(Object.entries(data).filter(([k,v])=>split(k)&&typeof v==='string'));
       for(const k of Object.keys(old))if(!visits.has(k))merged.delete(k);
       const removed=[];
       for(const [k,row] of visits){
          if(!Object.hasOwn(old,k)||(!cache&&!previous.rev))merged.set(k,row.title);
          else if(!merged.has(k))removed.push([k,row.id]);
          else if(row.title!==old[k]&&merged.get(k)===old[k])merged.set(k,row.title);
       }
       const entries=[...merged].sort((a,b)=>parseInt(b[0],10)-parseInt(a[0],10));
       const latest=Object.fromEntries(entries);
       let rev=previous.rev;
       if(JSON.stringify(previous.data)!==JSON.stringify(latest)||!rev){
          if(!await write(c,scope,rev,latest))return;
          rev++;
       }
       if(!current(c))return;
       await new Promise((ok,no)=>{
          const tx=db.transaction('history','readwrite'),store=tx.objectStore('history');
          tx.oncomplete=ok;tx.onabort=()=>no(tx.error);
          for(const [k,id] of removed){
             const check=store.get(id);
             check.onsuccess=()=>{const v=check.result;if(v&&(+v.timestamp+' '+v.uri)===k)store.delete(id)}
          }
          for(const [k,title] of entries){
             if(visits.get(k)?.title===title)continue;
             const item=split(k);
             const check=store.index('stampedURI').getKey([item.uri,item.timestamp]);
             check.onsuccess=()=>{
                if(check.result==null&&!visits.has(k))store.add({...item,title,favicon:''});
                else if(check.result!=null&&visits.get(k)?.id===check.result){
                   const oldRow=store.get(check.result);
                   oldRow.onsuccess=()=>{if(String(oldRow.result?.title||item.uri).slice(0,512)===visits.get(k).title)store.put({...oldRow.result,title},check.result)};
                }
             }
          }
       });
       await saveCache(c,scope,rev,latest);
       total+=entries.length;
    }
    if(current(c))c.historyCount=total;
 }
 async function exchange(c){
    if(!current(c))return;
    if(c.passwords){
       const state=await remote(c,'passwords');
       if(!state||!current(c)||!c.passwords)return;
       const list=state.data.items||[];
       if(!Array.isArray(list)||list.some(v=>!v||typeof v.origin!=='string'||!v.origin||urlKey(v.origin)!==v.origin||typeof v.login!=='string'||typeof v.secret!=='string'||typeof v.id!=='string'))throw Error('Проверьте данные паролей.');
       c.accounts=list;c.passRev=state.rev;c.privateReady=true
    }
    if(c.history&&current(c))await history(c)
 }
 async function change(c,items){
    if(c.busy||!current(c)||!c.privateReady)return say('Дождитесь завершения обмена.');
    c.busy=true;
    try{
       if(!await write(c,'passwords',c.passRev,{items})||!current(c))return;
       c.accounts=items;c.passRev++;say('Изменения сохранены в аккаунте.');
       if($('credentialList')){ $('credentialForm')?.remove();showList(c) }
    }catch(e){say(e.message)}
    finally{c.busy=false;if(current(c)){clearTimeout(c.timer);c.timer=setTimeout(refresh,20000)}}
 }
 function form(c,entry){
    if(!current(c)||c.busy)return say('Дождитесь завершения обмена.');
    $('credentialForm')?.remove();
    const f=document.createElement('form');f.id='credentialForm';f.autocomplete='off';
    f.innerHTML='<label>Сайт HTTPS<input required maxlength="250" name="site" placeholder="example.org"></label><label>Логин<input required maxlength="320" name="username" autocomplete="off"></label><label>Пароль<input required type="password" maxlength="1024" name="secret" autocomplete="new-password"></label><div class="welcomeActions"><button type="button" class="secondary">Отмена</button><button type="submit" class="primary">Сохранить</button></div><p role="alert"></p>';
    $('credentialList').before(f);
    const {site,username,secret}=f.elements;
    site.value=entry?.origin||urlKey(typeof active==='function'?active()?.uri||'':'');
    username.value=entry?.login||'';secret.value=entry?.secret||'';
    f.querySelector('button').onclick=()=>f.remove();
    f.onsubmit=e=>{
       e.preventDefault();
       const origin=urlKey(site.value.trim()),login=username.value.trim();
       const error=f.querySelector('[role=alert]');
       if(!origin||!login||!secret.value)return error.textContent='Укажите HTTPS-сайт, логин и пароль.';
       if(c.accounts.some(x=>x.origin===origin&&x.login===login&&x.id!==entry?.id))return error.textContent='Логин уже сохранён. Откройте его для изменения.';
       if(entry&&c.accounts.find(x=>x.id===entry.id)!==entry&&JSON.stringify(c.accounts.find(x=>x.id===entry.id))!==JSON.stringify(entry))return error.textContent='Запись изменилась. Откройте её заново.';
       change(c,[...c.accounts.filter(x=>x.id!==entry?.id),{origin,login,secret:secret.value,id:entry?.id||crypto.randomUUID()}])
    };
    (site.value?username:site).focus()
 }
 function showList(c){
    const root=$('credentialList');root.replaceChildren();
    for(const item of c.accounts){
       const line=document.createElement('div');line.className='credential';
       const text=document.createElement('span');text.textContent=item.origin.slice(8)+' · '+item.login;line.append(text);
       const button=(name,fn)=>{const b=document.createElement('button');b.textContent=name;b.onclick=fn;line.append(b)};
       if(typeof active==='function'&&urlKey(active()?.uri||'')===item.origin)button('Заполнить',()=>{
          if(current(c)&&c.privateReady&&urlKey(active()?.uri||'')===item.origin){
             host('fillSavedLogin',{tabId:activeTabId,origin:item.origin,login:item.login,secret:item.secret});dismiss()
          }
       });
       button('Изменить',()=>form(c,item));
       button('Удалить',()=>{line.replaceChildren(text);button('Отмена',()=>showList(c));button('Удалить везде',()=>change(c,c.accounts.filter(x=>x.id!==item.id)))});
       root.append(line)
    }
    if(!c.accounts.length)root.textContent='Здесь появятся записи, добавленные в Glass.'
 }
 function render(node,c){
    if(!c||!current(c))return;
    const section=document.createElement('section');section.className='privateSync';
    section.innerHTML='<h3>Данные аккаунта</h3><div class="setting">Вся история <span>'+(c.historyCount??'Обновляется…')+'</span></div><div class="setting">Пароли Glass <span>'+c.accounts.length+'</span></div><p>Удаление передаётся на остальные устройства. Инкогнито исключено.</p>';
    node.querySelector('#cloudState').after(section);
    if(c.passwords&&c.privateReady){
       section.insertAdjacentHTML('beforeend','<section id="passwordBox"><h3>Пароли Glass</h3><p>Добавьте запись и откройте нужный сайт. Кнопка «Заполнить» доступна только на совпадающем HTTPS-адресе. Записи WebView2 остаются на устройстве.</p><button id="newCredential" class="secondary">Добавить пароль</button><div id="credentialList"></div></section>');
       $('newCredential').onclick=()=>form(c);showList(c)
    }
 }
 return {init,exchange,render}
}
