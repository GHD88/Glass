'use strict';
// Local-only security helpers: do not send passwords, scores or generated
// passwords across a host bridge; only the existing explicit vault save does so.
function glassPasswordGenerate(length=20,random=crypto){
    if(!Number.isInteger(length)||length<12||length>64)throw new RangeError('Password length');
    const groups=['ABCDEFGHJKLMNPQRSTUVWXYZ','abcdefghijkmnopqrstuvwxyz','23456789','!@#$%&*+-_='];
    const alphabet=groups.join(''),limit=256-256%alphabet.length;
    const bytes=new Uint8Array(128);
    try{
       for(let attempt=0;attempt<128;attempt++){
          let value='';
          for(let batch=0;value.length<length&&batch<128;batch++){
             random.getRandomValues(bytes);
             for(const b of bytes)if(b<limit&&value.length<length)value+=alphabet[b%alphabet.length];
          }
          if(value.length===length&&groups.every(g=>Array.from(value).some(ch=>g.includes(ch))))return value;
       }
       throw new Error('Random source failed');
    }finally{bytes.fill(0)}
}
function glassPasswordAudit(accounts){
    const reuse=new Map(),findings=new Map();
    for(const entry of accounts)if(typeof entry?.secret==='string')reuse.set(entry.secret,(reuse.get(entry.secret)||0)+1);
    let weak=0,repeated=0;
    for(const entry of accounts){
       if(typeof entry?.secret!=='string')continue;
       const s=entry.secret,lower=s.toLowerCase(),login=String(entry.login||'').trim().toLowerCase();
       const simple=Array.from(s).length<12||/^(.)\1+$/su.test(s)||
          /^(?:password|qwerty|letmein|admin|welcome|пароль|123456|iloveyou|asdfgh|йцукен)(?:[\d!@#$%_-]*)$/iu.test(s)||
          /^(?:1234567890|0123456789|abcdefghijklmnopqrstuvwxyz|qwertyuiop|0987654321|абвгдеёжзийклмнопрстуфхцчшщъыьэюя)$/iu.test(s)||
          (login.length>=3&&lower===login);
       let pattern=false;
       for(let size=1;size<=Math.min(4,Math.floor(s.length/3));size++){
          if(s.length%size===0&&s.slice(0,size).repeat(s.length/size)===s){pattern=true;break}
       }
       const flags={weak:simple||pattern,reused:(reuse.get(s)||0)>1};
       if(flags.weak)weak++;if(flags.reused)repeated++;
       findings.set(entry.id,flags);
    }
    reuse.clear();
    return {weak,repeated,total:findings.size,findings};
}
function createGlassVault({read,seal,request,say,current,refresh}){

 const urlKey=s=>{try{const u=new URL(s.includes('://')?s:'https://'+s);return u.protocol==='https:'&&!u.username&&!u.password?u.origin:''}catch{return ''}};
 const payloadLimit=3800000;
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
    if(payload.length>payloadLimit)throw Error(scope==='passwords'?'Пароли не помещаются в хранилище аккаунта. Изменения не отправлены. Уменьшите число новых записей.':'Слишком много данных для обмена. Изменения не отправлены.');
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
          const {uri,timestamp,title,localSearch}=cursor.value,when=+timestamp;
          if(!localSearch&&web(uri)&&Number.isSafeInteger(when)&&when>0)rows.set(when+' '+uri,{id:cursor.primaryKey,title:String(title||uri).slice(0,512)});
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
             check.onsuccess=()=>{const v=check.result;if(v&&!v.localSearch&&(+v.timestamp+' '+v.uri)===k)store.delete(id)}
          }
          for(const [k,title] of entries){
             if(visits.get(k)?.title===title)continue;
             const item=split(k);
             const check=store.index('stampedURI').getKey([item.uri,item.timestamp]);
             check.onsuccess=()=>{
                if(check.result==null&&!visits.has(k))store.add({...item,title,favicon:''});
                else if(check.result!=null&&visits.get(k)?.id===check.result){
                   const oldRow=store.get(check.result);
                   oldRow.onsuccess=()=>{if(!oldRow.result?.localSearch&&String(oldRow.result?.title||item.uri).slice(0,512)===visits.get(k).title)store.put({...oldRow.result,title},check.result)};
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
 async function change(c,items,report){
    if(c.busy||!current(c)||!c.privateReady){const message='Дождитесь завершения обмена.';say(message);report?.(message);return false;}
    c.busy=true;
    try{
       if(!await write(c,'passwords',c.passRev,{items})||!current(c)){report?.('Аккаунт изменился. Откройте импорт заново.');return false;}
       c.accounts=items;c.passRev++;say('Изменения сохранены в аккаунте.');
       if($('credentialList')){ $('credentialForm')?.remove();showList(c) }
       return true;
    }catch(e){say(e.message);report?.(e.message);return false;}
    finally{c.busy=false;if(current(c)){clearTimeout(c.timer);c.timer=setTimeout(refresh,20000)}}
 }
 function form(c,entry){
    if(!current(c)||c.busy)return say('Дождитесь завершения обмена.');
    $('credentialForm')?.remove();
    const f=document.createElement('form');f.id='credentialForm';f.autocomplete='off';
    f.innerHTML='<label>Сайт HTTPS<input required maxlength="250" name="site" placeholder="example.org"></label><label>Логин<input required maxlength="320" name="username" autocomplete="off"></label><label>Пароль<input required type="password" maxlength="1024" name="secret" autocomplete="new-password"></label><button type="button" class="secondary" id="credentialGenerate">Сгенерировать надёжный пароль</button><div class="welcomeActions"><button type="button" class="secondary" id="credentialCancel">Отмена</button><button type="submit" class="primary">Сохранить</button></div><p role="alert"></p>';
    $('credentialList').before(f);
    const {site,username,secret}=f.elements;
    site.value=entry?.origin||urlKey(typeof active==='function'?active()?.uri||'':'');
    username.value=entry?.login||'';secret.value=entry?.secret||'';
    $('credentialCancel').onclick=()=>f.remove();
    $('credentialGenerate').onclick=()=>{try{secret.value=glassPasswordGenerate();secret.focus()}catch{f.querySelector('[role=alert]').textContent='Не удалось создать пароль. Повторите.'}};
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
 function showList(c,manual=false){
    const root=$('credentialList');if(!root||!current(c)||!c.privateReady||incognito)return;
    root.replaceChildren();
    const audit=manual||pref.pc.passwordAudit!==false?glassPasswordAudit(c.accounts):null;
    const summary=$('passwordAuditSummary');
    if(summary)summary.textContent=audit?'Проверено '+audit.total+' · слабых '+audit.weak+' · повторяющихся записей '+audit.repeated:'Автоматическая проверка выключена. Нажмите «Проверить сейчас».';
    for(const item of c.accounts){
       const line=document.createElement('div');line.className='credential';
       const text=document.createElement('span');text.textContent=item.origin.slice(8)+' · '+item.login;line.append(text);
       const flags=audit?.findings.get(item.id);
       if(flags&&(flags.weak||flags.reused)){
          const detail=document.createElement('small');detail.className='passwordFinding';detail.textContent=[flags.weak?'Слабый':null,flags.reused?'Повторяется':null].filter(Boolean).join(' · ');text.append(document.createElement('br'),detail);
       }
       const button=(name,fn)=>{const b=document.createElement('button');b.textContent=name;b.onclick=fn;line.append(b)};
       if(typeof active==='function'&&urlKey(active()?.uri||'')===item.origin)button('Заполнить',()=>{
          if(current(c)&&c.privateReady&&urlKey(active()?.uri||'')===item.origin){
             const tabId=activeTabId;dismiss();requestAnimationFrame(()=>requestAnimationFrame(()=>{if(current(c)&&c.privateReady&&activeTabId===tabId&&urlKey(active()?.uri||'')===item.origin)host('fillSavedLogin',{tabId,origin:item.origin,login:item.login,secret:item.secret})}))
          }
       });
       button('Изменить',()=>glassAuthorizeVaultEdit(()=>{if(current(c)&&c.privateReady&&c.accounts.some(x=>x.id===item.id))form(c,item)}));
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
       section.insertAdjacentHTML('beforeend','<section id="passwordBox"><h3>Пароли Glass</h3><p>Добавьте запись и откройте нужный сайт. Кнопка «Заполнить» доступна только на совпадающем HTTPS-адресе. Записи WebView2 остаются на устройстве.</p><div class="passwordAuditPanel"><strong>Проверка безопасности</strong><p id="passwordAuditSummary" role="status"></p><p>Проверка длины, простых шаблонов и повторов только в открытом хранилище Glass. Не проверяет утечки и не имеет доступа к паролям WebView2. Ничего не отправляется в сеть для проверки.</p><button id="runPasswordAudit" class="secondary" type="button">Проверить сейчас</button></div><button id="newCredential" class="secondary">Добавить пароль</button><div id="credentialList"></div></section>');
       $('newCredential').onclick=()=>form(c);$('runPasswordAudit').onclick=()=>showList(c,true);showList(c);
       if(!incognito&&typeof glassPasswordCsv!=='undefined')glassPasswordCsv.attach({
          node:$('passwordBox'),accounts:()=>c.accounts,isCurrent:()=>current(c)&&c.privateReady&&c.passwords&&!incognito,
          fits:(existing,add)=>{
             const draft=add.map(row=>({...row,id:'00000000-0000-0000-0000-000000000000'}));
             const size=new TextEncoder().encode(JSON.stringify({items:[...existing,...draft]}));
             const fits=4*Math.ceil((size.byteLength+28)/3)<=payloadLimit;size.fill(0);return fits;
          },
          save:(add,report)=>{
             if(!current(c)||!c.privateReady||!c.passwords||incognito)return false;
             if(c.busy){report('Дождитесь завершения обмена и повторите.');return false;}
             return change(c,[...c.accounts,...add.map(row=>({...row,id:crypto.randomUUID()}))],report);
          }
       });
    }
 }
 return {init,exchange,render}
}
