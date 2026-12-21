import express from 'express';
import {rateLimit} from 'express-rate-limit';
import helmet from 'helmet';
import {makeDatabase} from './database.mjs';
import {registerDownload} from './downloads.mjs';
import {promisify} from 'node:util';
import {scrypt,randomBytes,createHash,timingSafeEqual} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import sharp from 'sharp';
import nodemailer from 'nodemailer';
const env=process.env,app=express(), file=p=>fileURLToPath(new URL(p,import.meta.url));
if(env.GLASS_BIND&&env.GLASS_BIND!=='127.0.0.1'){
 if(!env.GLASS_ORIGIN?.startsWith('https://')||new URL(env.GLASS_ORIGIN).origin!==env.GLASS_ORIGIN)throw Error('Set GLASS_ORIGIN to your HTTPS origin');
 app.set('trust proxy',1);
}
if(env.GLASS_REQUIRE_POSTGRES==='1'&&!env.DATABASE_URL)throw Error('Persistent PostgreSQL database required');
const db=await makeDatabase({url:env.DATABASE_URL,filename:env.GLASS_DB||file('./glass.sqlite')});
const rand=()=>randomBytes(32).toString('hex'), digest=v=>createHash('sha256').update(v).digest('hex');
const derive=(pw,salt)=>promisify(scrypt)(pw,salt,64,{N:131072,r:8,p:1,maxmem:170*1024*1024});
app.use(helmet({contentSecurityPolicy:{directives:{'upgrade-insecure-requests':null}},strictTransportSecurity:false}));
app.get('/healthz',async(req,res)=>{
    res.set('Cache-Control','no-store');
    await db.get('SELECT 1 AS ok');
    res.json({ok:true,database:env.DATABASE_URL?'postgres':'sqlite',feedbackConfigured:!!(mail||(env.HOST67_MAIL_TOKEN&&env.HOST67_MAIL_FROM))});
});
app.use('/api',(req,res,next)=>{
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
app.post('/api/feedback',limit(4),express.json({limit:'6mb'}),async(req,res)=>{
 const {text,image}=req.body;
 if(typeof text!=='string'||!text.trim()||text.length>2500)return res.sendStatus(400);
 const attachments=[];
 if(image){
   if(typeof image!=='string'||!/^data:image\/(png|jpeg|webp);base64,/.test(image))return res.sendStatus(400);
   const raw=Buffer.from(image.split(',')[1],'base64');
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
       method:'POST',redirect:'error',signal:AbortSignal.timeout(25000),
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
});
// Every successful write must be based on the last version seen by that device.
app.post('/api/sync',limit(600),express.json({limit:'4mb'}),async(req,res)=>{
 const key=digest((req.get('Authorization')||'').replace(/^Bearer /,''));
 const user=await db.get('SELECT login FROM sessions WHERE key=? AND expires>?',key,Date.now());
 if(!user)return res.sendStatus(401);
 const {action,rev,payload,scope='profile'}=req.body;
 if(action==='historyIndex'){
   const prefix=user.login+':history/';
   const entries=await db.all('SELECT login,rev FROM vaults WHERE substr(login,1,?)=?',prefix.length,prefix);
   return res.json({entries:entries.map(row=>({scope:row.login.slice(user.login.length+1),rev:row.rev}))});
 }
 if(!['profile','history','passwords'].includes(scope)&&!(typeof scope==='string'&&/^history\/\d{4}-(0[1-9]|1[0-2])$/.test(scope)))return res.sendStatus(400);
 // Colons are forbidden in logins. Existing RC4 rows remain unchanged.
 const vault=scope==='profile'?user.login:user.login+':'+scope;
 const current=async()=>({scope,...(await db.get('SELECT rev,payload FROM vaults WHERE login=?',vault)||{rev:0,payload:null})});
 if(action==='pull')return res.json(await current());
 if(action!=='push'||!Number.isSafeInteger(rev)||rev<0||typeof payload!=='string'||payload.length<40||payload.length>3800000||/[^A-Za-z0-9+/=]/.test(payload))return res.sendStatus(400);
 const written=rev===0?
   await db.run('INSERT INTO vaults VALUES (?,1,?) ON CONFLICT(login) DO NOTHING',vault,payload):
   await db.run('UPDATE vaults SET rev=rev+1,payload=? WHERE login=? AND rev=?',payload,vault,rev);
 return res.json(written.changes?{rev:rev+1,scope}:{conflict:true,...await current()});
});
let busy=false;
app.post('/api/account',limit(24),express.json({limit:'64kb'}),async(req,res)=>{
 const {action,login,password,data}=req.body;
 await db.run('DELETE FROM sessions WHERE expires<=?',Date.now());
 if(['register','login'].includes(action)){
   if(typeof login!=='string'||!/^[a-z0-9._-]{3,32}$/.test(login)||typeof password!=='string'||password.length<12||password.length>128)return res.sendStatus(400);
   if(busy)return res.sendStatus(429);
   busy=true;
   try{
     const user=await db.get('SELECT * FROM users WHERE login=?',login);
     const salt=user?.salt||rand(), hash=await derive(password,salt);
     if(action==='register'){
       if(user)return res.sendStatus(409);
       const inserted=await db.run('INSERT INTO users VALUES (?,?,?,NULL) ON CONFLICT(login) DO NOTHING',login,salt,hash);
       if(!inserted.changes)return res.sendStatus(409);
     }else if(!user||!timingSafeEqual(hash,user.hash))return res.sendStatus(401);
     const token=rand();
     await db.run('INSERT INTO sessions VALUES (?,?,?)',digest(token),login,Date.now()+30*86400000);
     return res.json({login,token})
   }finally{busy=false}
 }
 const key=digest((req.get('Authorization')||'').replace(/^Bearer /,''));
 const session=await db.get('SELECT login FROM sessions WHERE key=? AND expires>?',key,Date.now());
 if(!session)return res.sendStatus(401);
 if(action==='logout')await db.run('DELETE FROM sessions WHERE key=?',key);
 else if(action==='save'){
   if(!data||typeof data.theme!=='string'||typeof data.engine!=='string')return res.sendStatus(400);
   await db.run('UPDATE users SET data=? WHERE login=?',JSON.stringify({theme:data.theme,engine:data.engine,quick:data.quick,groups:data.groups}),session.login)
 }else if(action==='load')return res.json({data:JSON.parse((await db.get('SELECT data FROM users WHERE login=?',session.login)).data)});
 else return res.sendStatus(400);
 res.json({ok:true})
});
await registerDownload(app,db);
app.use(express.static(file('../site/release/dist'),{dotfiles:'deny'}));
app.use((err,req,res,next)=>res.sendStatus(err.status||502));
app.listen(Number(env.PORT||8461),env.GLASS_BIND||'127.0.0.1',()=>console.log('Glass service ready'));
