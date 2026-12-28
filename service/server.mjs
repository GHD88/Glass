import express from 'express';
import {rateLimit} from 'express-rate-limit';
import helmet from 'helmet';
import {makeDatabase} from './database.mjs';
import {configureProxy,bearerKey,activeSession,issuePasswordSession,requireSession,concurrent,protectedWork,rejectCompression} from './security.mjs';
import {registerDownload} from './downloads.mjs';
import {registerPasskeys} from './passkey.mjs';
import {registerIdentity} from './google-identity.mjs';
import {promisify} from 'node:util';
import {scrypt,randomBytes,createHash,timingSafeEqual} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import sharp from 'sharp';
import nodemailer from 'nodemailer';
const env=process.env,app=express(), file=p=>fileURLToPath(new URL(p,import.meta.url));
if(env.GLASS_BIND&&env.GLASS_BIND!=='127.0.0.1'){
 if(!env.GLASS_ORIGIN?.startsWith('https://')||new URL(env.GLASS_ORIGIN).origin!==env.GLASS_ORIGIN)throw Error('Set GLASS_ORIGIN to your HTTPS origin');

}
configureProxy(app,env.GLASS_TRUSTED_PROXIES);
app.disable('x-powered-by');
if(env.GLASS_REQUIRE_POSTGRES==='1'&&!env.DATABASE_URL)throw Error('Persistent PostgreSQL database required');
const db=await makeDatabase({url:env.DATABASE_URL,filename:env.GLASS_DB||file('./glass.sqlite')});
const rand=()=>randomBytes(32).toString('hex'), digest=v=>createHash('sha256').update(v).digest('hex');
const derive=(pw,salt)=>promisify(scrypt)(pw,salt,64,{N:131072,r:8,p:1,maxmem:170*1024*1024});
app.use(helmet({contentSecurityPolicy:{directives:{'upgrade-insecure-requests':null}},strictTransportSecurity:env.GLASS_ORIGIN?.startsWith('https://')?{maxAge:31536000,includeSubDomains:false}:false}));
app.get('/healthz',async(req,res)=>{
    res.set('Cache-Control','no-store');
    try{await db.get('SELECT 1 AS ok')}
    catch{return res.status(503).json({ok:false})}
    res.json({ok:true,database:env.DATABASE_URL?'postgres':'sqlite',feedbackConfigured:!!(mail||(env.HOST67_MAIL_TOKEN&&env.HOST67_MAIL_FROM))});
});
app.use('/api',rejectCompression,(req,res,next)=>{
  res.set('Cache-Control','no-store');
  if(req.method!=='POST'||!req.is('application/json'))return res.sendStatus(415);
  const allowed=env.GLASS_ORIGIN?[env.GLASS_ORIGIN]:['http://127.0.0.1:8461','http://glass-browser.localhost:8461'];
  if(req.get('Origin')&&!allowed.includes(req.get('Origin')))return res.sendStatus(403);
  next()
});
const limit=n=>rateLimit({windowMs:60000,limit:n});
const mail=env.SMTP_HOST&&env.SMTP_USER&&env.SMTP_PASS&&env.SMTP_FROM?nodemailer.createTransport({
 host:env.SMTP_HOST,port:Number(env.SMTP_PORT||465),secure:Number(env.SMTP_PORT||465)===465,requireTLS:true,
 auth:{user:env.SMTP_USER,pass:env.SMTP_PASS},disableFileAccess:true,disableUrlAccess:true,connectionTimeout:10000,socketTimeout:15000
}):null;
app.post('/api/feedback',limit(4),concurrent(2),express.json({limit:'6mb',inflate:false}),protectedWork(async(req,res)=>{
 const {text,image}=req.body||{};
 if(typeof text!=='string'||!text.trim()||text.length>2500)return res.sendStatus(400);
 const attachments=[];
 if(image){
   if(typeof image!=='string'||!/^data:image\/(png|jpeg|webp);base64,[A-Za-z0-9+/]+={0,2}$/.test(image))return res.sendStatus(400);
   const encoded=image.slice(image.indexOf(',')+1);
   if(encoded.length>5592408)return res.sendStatus(413);
   const raw=Buffer.from(encoded,'base64');
   if(raw.toString('base64')!==encoded)return res.sendStatus(400);
   if(raw.length>4194304)return res.sendStatus(413);
   try{
     const pic=sharp(raw,{limitInputPixels:20000000});
     if(!['png','jpeg','webp'].includes((await pic.metadata()).format))return res.sendStatus(400);
     attachments.push({filename:'glass.jpg',content:await pic.rotate().resize({width:2200,height:2200,fit:'inside',withoutEnlargement:true}).jpeg({quality:90}).toBuffer()})
   }catch{return res.sendStatus(400)}
 }
 const to='goshabamper@dotmail.com',subject='Отзыв о Glass';
 try{
   if(env.HOST67_MAIL_TOKEN&&env.HOST67_MAIL_FROM){
     const response=await fetch('https://app.host67.com/api/v1/email/send',{
       method:'POST',redirect:'error',signal:AbortSignal.timeout(45000),
       headers:{Authorization:'Bearer '+env.HOST67_MAIL_TOKEN,'Content-Type':'application/json'},
       body:JSON.stringify({from:env.HOST67_MAIL_FROM,to,subject,text,attachments:attachments.map(a=>({filename:a.filename,content:a.content.toString('base64')}))})
     });
     if(!response.ok)return res.sendStatus(503);
     const result=await response.json();
     if(typeof result.id!=='string'||!result.id)return res.sendStatus(503);
     return res.json({ok:true});
   }
   if(!mail)return res.sendStatus(503);
   const result=await mail.sendMail({from:env.SMTP_FROM,to,subject,text,attachments});
   if(!result.accepted.length)return res.sendStatus(503);
   res.json({ok:true});
 }catch{return res.sendStatus(503)}
}));
// Authenticated lightweight wake-ups contain no vault payloads or credentials.
const wakeListeners=new Map();
let watchCount=0;
function wakeVault(login){
 for(const finish of wakeListeners.get(login)||[])finish();
}
async function vaultClock(login){
 const prefix=login+':';
 const row=await db.get('SELECT COUNT(*) AS items, COALESCE(SUM(rev),0) AS revision FROM vaults WHERE login=? OR substr(login,1,?)=?',login,prefix.length,prefix);
 return row.items+':'+row.revision;
}
app.post('/api/sync/watch',limit(480),requireSession(db),express.json({limit:'1kb',inflate:false}),async(req,res)=>{
 res.set('Cache-Control','no-store');
 const {key,login}=req.glassSession;
 const session=()=>activeSession(db,key);
 const user=await session();
 if(!user)return res.sendStatus(401);
 const version=req.body?.version;
 if(typeof version!=='string'||(version!==''&&!/^\d{1,20}:\d{1,20}$/.test(version)))return res.sendStatus(400);
 const callbacks=wakeListeners.get(user.login)||new Set();
 if(watchCount>=512||callbacks.size>=10)return res.sendStatus(429);
 let finish,timer;
 const wake=new Promise(resolve=>{
    finish=()=>{
        clearTimeout(timer);res.off('close',finish);
        if(callbacks.delete(finish)){--watchCount;if(!callbacks.size)wakeListeners.delete(user.login)}
        resolve();
    };
    callbacks.add(finish);++watchCount;wakeListeners.set(user.login,callbacks);
    res.once('close',finish);timer=setTimeout(finish,8000);timer.unref?.();
 });
 try{
    let next=await vaultClock(user.login);
    if(version===next&&!res.destroyed){
        await wake;
        if(res.destroyed)return;
        if(!await session())return res.sendStatus(401);
        next=await vaultClock(user.login);
    }
    if(!res.destroyed){if(!await session())return res.sendStatus(401);res.json({version:next});}
 } finally{finish()}
});
// Every successful write must be based on the last version seen by that device.
app.post('/api/sync',limit(600),concurrent(24),requireSession(db),express.json({limit:'4mb',inflate:false}),protectedWork(async(req,res)=>{
 const {key,login}=req.glassSession;
 const user=await activeSession(db,key);
 if(!user||user.login!==login)return res.sendStatus(401);
 const {action,rev,payload,scope='profile'}=req.body||{};
 if(action==='historyIndex'){
   const prefix=user.login+':history/';
   const entries=await db.all('SELECT login,rev FROM vaults WHERE substr(login,1,?)=?',prefix.length,prefix);
   if(!await activeSession(db,key))return res.sendStatus(401);
   return res.json({entries:entries.map(row=>({scope:row.login.slice(user.login.length+1),rev:row.rev}))});
 }
 if(!['profile','history','passwords','avatar','profile-name','device-links'].includes(scope)&&!(typeof scope==='string'&&/^history\/\d{4}-(0[1-9]|1[0-2])$/.test(scope)))return res.sendStatus(400);
 // Colons are forbidden in logins. Existing RC4 rows remain unchanged.
 const vault=scope==='profile'?user.login:user.login+':'+scope;
 const current=async()=>({scope,...(await db.get('SELECT rev,payload FROM vaults WHERE login=?',vault)||{rev:0,payload:null})});
 if(action==='pull'){
   const response=await current();
   if(!await activeSession(db,key))return res.sendStatus(401);
   return res.json(response);
 }
 if(action!=='push'||!Number.isSafeInteger(rev)||rev<0||rev>=2147483647||typeof payload!=='string'||payload.length<40||payload.length>3800000||/[^A-Za-z0-9+/=]/.test(payload))return res.sendStatus(400);
 const written=await db.writeVault({key,login:user.login,vault,rev,payload});
 if(written.state==='unauthorized')return res.sendStatus(401);
 if(written.state==='quota')return res.status(413).json({error:'sync_quota'});
 if(written.state==='conflict')return res.json({conflict:true,scope,...written.current});
 wakeVault(user.login);
 return res.json({rev:rev+1,scope});
}));
const passkeys=await registerPasskeys(app,db,env.GLASS_ORIGIN);
const identity=await registerIdentity(app,db,env,limit);
// Preserve the existing single scrypt worker: each derivation may use ~128 MiB.
// A bounded FIFO lets legitimate concurrent users wait without doubling host memory.
const ACCOUNT_QUEUE_LIMIT=24,ACCOUNT_QUEUE_MS=15000;
let accountActive=false;
const accountQueue=[];
function acquireAccount(res){
 if(res.destroyed)return Promise.resolve(false);
 if(!accountActive){accountActive=true;return Promise.resolve(true)}
 if(accountQueue.length>=ACCOUNT_QUEUE_LIMIT)return Promise.resolve(false);
 return new Promise(resolve=>{
   let timer;
   const entry={finish(allowed){
     clearTimeout(timer);res.off('close',cancel);
     const index=accountQueue.indexOf(entry);
     if(index>=0)accountQueue.splice(index,1);
     resolve(allowed);
   }};
   const cancel=()=>entry.finish(false);
   accountQueue.push(entry);
   res.once('close',cancel);
   timer=setTimeout(cancel,ACCOUNT_QUEUE_MS);timer.unref?.();
 });
}
function releaseAccount(){
 const entry=accountQueue[0];
 if(entry)entry.finish(true);else accountActive=false;
}
app.post('/api/account',limit(24),express.json({limit:'64kb'}),async(req,res)=>{
 const {action,login,password,data}=req.body||{};
 if(['register','login'].includes(action)){
   if(typeof login!=='string'||!/^[a-z0-9._-]{3,32}$/.test(login)||typeof password!=='string'||password.length<12||password.length>128)return res.sendStatus(400);
   if(!await acquireAccount(res)){
     if(!res.destroyed)res.set('Retry-After','5').sendStatus(429);
     return;
   }
   try{
     if(res.destroyed)return;
     // Read the account only after taking the slot so concurrent register/login
     // of the same username observes the preceding committed operation.
     await db.run('DELETE FROM sessions WHERE expires<=?',Date.now());
     const user=await db.get('SELECT * FROM users WHERE login=?',login);
     if(res.destroyed)return;
     const salt=user?.salt||rand(), hash=await derive(password,salt);
     if(res.destroyed)return;
     if(action==='register'){
       if(user)return res.sendStatus(409);
       // Administrative account removal must also remove old vaults and
       // sessions. Never let a newly registered owner inherit orphaned data.
       const prefix=login+':';
       if(await db.get('SELECT login FROM vaults WHERE login=? OR substr(login,1,?)=? LIMIT 1',login,prefix.length,prefix)||
          await db.get('SELECT login FROM sessions WHERE login=? LIMIT 1',login))return res.sendStatus(409);
       const inserted=await db.run('INSERT INTO users VALUES (?,?,?,NULL) ON CONFLICT(login) DO NOTHING',login,salt,hash);
       if(!inserted.changes)return res.sendStatus(409);
     }else if(!user||!timingSafeEqual(hash,user.hash))return res.sendStatus(401);
     const token=rand();
     if(!await issuePasswordSession(db,digest(token),login,salt,Date.now()+30*86400000))return res.sendStatus(401);
     passkeys.notePasswordSession(token);identity.notePasswordSession(token);
     return res.json({login,token})
   }finally{releaseAccount()}
 }
 await db.run('DELETE FROM sessions WHERE expires<=?',Date.now());
 const key=bearerKey(req);
 const session=await activeSession(db,key);
 if(!session)return res.sendStatus(401);
 if(action==='logout'){await db.run('DELETE FROM sessions WHERE key=?',key);wakeVault(session.login);}
 else if(action==='save'){
   if(!data||typeof data.theme!=='string'||typeof data.engine!=='string')return res.sendStatus(400);
   const updated=await db.run('UPDATE users SET data=? WHERE login=? AND EXISTS (SELECT 1 FROM sessions WHERE key=? AND login=? AND expires>?)',JSON.stringify({theme:data.theme,engine:data.engine,quick:data.quick,groups:data.groups}),session.login,key,session.login,Date.now());
   if(!updated.changes)return res.sendStatus(401);
 }else if(action==='load'){
   const row=await db.get('SELECT u.data FROM users u JOIN sessions s ON s.login=u.login WHERE s.key=? AND s.expires>?',key,Date.now());
   if(!row)return res.sendStatus(401);
   return res.json({data:JSON.parse(row.data)});
 }
 else return res.sendStatus(400);
 res.json({ok:true})
});
await registerDownload(app,db);
app.use(express.static(file('../site/release/dist'),{dotfiles:'deny'}));
app.use((err,req,res,next)=>{if(res.headersSent){res.destroy();return;}res.sendStatus(Number.isInteger(err.status)&&err.status>=400&&err.status<600?err.status:502)});
const server=app.listen(Number(env.PORT||8461),env.GLASS_BIND||'127.0.0.1',()=>console.log('Glass service ready'));
server.headersTimeout=10000;server.requestTimeout=30000;server.keepAliveTimeout=5000;server.maxHeadersCount=64;
