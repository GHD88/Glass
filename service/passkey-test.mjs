import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {setTimeout as delay} from 'node:timers/promises';
import {readFile,mkdtemp} from 'node:fs/promises';
import {existsSync} from 'node:fs';
import {fileURLToPath,pathToFileURL} from 'node:url';
import {join} from 'node:path';
import {createHash,randomBytes} from 'node:crypto';
import {once} from 'node:events';
import express from 'express';
import {makeDatabase} from './database.mjs';
import {registerPasskeys} from './passkey.mjs';

// Explicit CI override first; only use a locally installed browser, never download one.
const candidates=process.platform==='win32'?[join(process.env.ProgramFiles||'C:/Program Files','Google/Chrome/Application/chrome.exe'),join(process.env['ProgramFiles(x86)']||'C:/Program Files (x86)','Microsoft/Edge/Application/msedge.exe')]:process.platform==='darwin'?['/Applications/Google Chrome.app/Contents/MacOS/Google Chrome','/Applications/Chromium.app/Contents/MacOS/Chromium']:['/usr/bin/google-chrome','/usr/bin/google-chrome-stable','/usr/bin/chromium','/usr/bin/chromium-browser'];
const chromeBin=process.env.CHROME_BIN||candidates.find(existsSync);
if(!chromeBin)throw Error('Passkey test requires a locally installed Chrome/Chromium; set CHROME_BIN.');
let postgresClient;
if(process.env.GLASS_TEST_PGLITE_MODULE){
 const {PGlite}=await import(pathToFileURL(process.env.GLASS_TEST_PGLITE_MODULE).href);
 const pg=new PGlite();
 await pg.waitReady;
 postgresClient={
  async query(sql,args){
   const result=await pg.query(sql,args);
   return {rows:result.rows,rowCount:result.affectedRows};
  },
  end:()=>pg.close()
 };
}
const db=await makeDatabase({filename:':memory:',postgresClient}),app=express();
const server=app.listen(0,'127.0.0.1');
await once(server,'listening');
const origin='http://localhost:'+server.address().port;
const passkeys=await registerPasskeys(app,db,origin,{fixtureLoopback:true});
const sha=v=>createHash('sha256').update(v).digest('hex');
const salt='fixture-current-incarnation',login='fixture_only';
const oldToken=randomBytes(32).toString('hex');
await db.run('INSERT INTO users VALUES (?,?,?,NULL)',login,salt,Buffer.alloc(64,0xF9));
await db.run('INSERT INTO sessions VALUES (?,?,?)',sha(oldToken),login,Date.now()+3600000);
let child, socket;

async function post(path,body,{token,sender}={}){
 const headers={'Content-Type':'application/json'};
 if(token)headers.Authorization='Bearer '+token;
 if(sender)headers.Origin=sender;
 const response=await fetch(origin+'/api/passkey/'+path,{method:'POST',headers,body:JSON.stringify(body)});
 return {status:response.status,body:response.headers.get('content-type')?.includes('json')?await response.json():await response.text()};
}
const start=async(mode,token)=>{
 const result=await post('start',{mode},{token});
 assert.equal(result.status,200);
 assert.equal(result.body.browserUrl,origin+'/passkey');
 assert.notEqual(result.body.browserToken,result.body.deviceToken);
 assert.match(result.body.browserToken,/^[a-f0-9]{64}$/);
 assert.match(result.body.deviceToken,/^[a-f0-9]{64}$/);
 return result.body;
};
const poll=key=>post('poll',{deviceToken:key});
async function waitFor(fn,timeout=14000){
 const deadline=Date.now()+timeout;
 while(Date.now()<deadline){
  const found=await fn();if(found)return found;
  await delay(65);
 }
 throw Error('Timed out waiting for fixture state');
}
try{
 assert.equal((await post('start',{mode:'enroll'})).status,401);
 assert.equal((await post('start',{mode:'enroll'},{token:oldToken})).status,403);
 assert.equal((await post('start',{mode:'login'},{sender:'https://other.invalid'})).status,403);
 passkeys.notePasswordSession(oldToken);
 const enroll=await start('enroll',oldToken);
 assert.equal((await poll(enroll.deviceToken)).body.state,'pending');
 assert.equal((await poll(enroll.browserToken)).body.state,'expired');
 assert.equal((await post('options',{browserToken:enroll.browserToken},{sender:'https://other.invalid'})).status,403);
 assert.equal((await post('options',{browserToken:enroll.browserToken})).status,403);
 assert.equal((await post('options',{browserToken:enroll.deviceToken},{sender:origin})).status,410);
 const html=await fetch(enroll.browserUrl);
 assert.equal(html.status,200);
 assert.match(html.headers.get('content-security-policy'),/frame-ancestors 'none'/);
 assert.match(html.headers.get('permissions-policy'),/publickey-credentials-get=\(self\)/);
 assert.equal((await fetch(origin+'/passkey-webauthn.js')).status,200);

 const work=await mkdtemp(join(fileURLToPath(new URL('../',import.meta.url)),'chromium-test-'));
 child=spawn(chromeBin,
  ['--headless=new','--disable-gpu','--disable-background-networking','--no-first-run','--disable-crash-reporter','--remote-debugging-port=0','--user-data-dir='+work,'about:blank'],
  {windowsHide:true,stdio:'ignore'});
 const port=await waitFor(async()=>Number((await readFile(join(work,'DevToolsActivePort'),'utf8').catch(()=>'' )).split('\n')[0]));
 const [target]=await (await fetch('http://127.0.0.1:'+port+'/json/list')).json();
 socket=new WebSocket(target.webSocketDebuggerUrl);
 await once(socket,'open');
 let id=0;
 const pending=new Map();
 socket.addEventListener('message',ev=>{
  const msg=JSON.parse(ev.data),task=pending.get(msg.id);
  if(task){pending.delete(msg.id);msg.error?task.reject(Error(msg.error.message)):task.resolve(msg.result);}
 });
 function cdp(method,params={}){
  return new Promise((resolve,reject)=>{
   const key=++id;
   pending.set(key,{resolve,reject});
   socket.send(JSON.stringify({id:key,method,params}));
  });
 }
 async function ev(expression,userGesture=false){
  const result=await cdp('Runtime.evaluate',{expression,returnByValue:true,userGesture});
  if(result.exceptionDetails)throw Error(result.exceptionDetails.text);
  return result.result.value;
 }
 await cdp('Page.enable');
 await cdp('Page.addScriptToEvaluateOnNewDocument',{source:"Object.defineProperty(window.chrome,'webview',{value:new EventTarget()});"});
 await cdp('WebAuthn.enable');
 const authenticator=(await cdp('WebAuthn.addVirtualAuthenticator',{options:{
   protocol:'ctap2',transport:'internal',hasResidentKey:true,hasUserVerification:true,isUserVerified:true,automaticPresenceSimulation:true
 }})).authenticatorId;
 async function useFlow(flow,onPrepared){
  await cdp('Page.navigate',{url:flow.browserUrl});
  await waitFor(()=>ev("location.pathname==='/passkey' && document.readyState==='complete' && typeof SimpleWebAuthnBrowser?.startAuthentication==='function'").catch(()=>false));
  const command=JSON.stringify({type:'glassPasskeyBootstrap',browserToken:flow.browserToken});
  await ev("chrome.webview.dispatchEvent(new MessageEvent('message',{data:"+command+"}))");
  await waitFor(()=>ev("!document.getElementById('continue').hidden"));
  if(onPrepared)await onPrepared();
  await ev("document.getElementById('continue').click()",true);
  const completed=await waitFor(async()=>{
   if(!await ev("document.getElementById('continue').hidden"))return null;
   return (await ev("document.getElementById('status').textContent"));
  });
  const result=await waitFor(async()=>{
   const p=(await poll(flow.deviceToken)).body;
   return p.state!=='pending'?p:null;
  }).catch(async error=>{throw Error(error.message+': '+completed);});
  return result;
 }
 assert.deepEqual(await useFlow(enroll,async()=>{
  assert.equal((await post('options',{browserToken:enroll.browserToken},{sender:origin})).status,409);
 }),{state:'ready'});
 assert.equal((await poll(enroll.deviceToken)).body.state,'expired');
 assert.equal(Number((await db.get('SELECT COUNT(*) AS n FROM passkey_credentials')).n),1);
 const signIn=await start('login');
 const signed=await useFlow(signIn);
 assert.equal(signed.state,'ready');
 assert.equal(signed.login,login);
 assert.match(signed.token,/^[a-f0-9]{64}$/);
 assert.equal((await db.get('SELECT login FROM sessions WHERE key=?',sha(signed.token))).login,login);
 assert.equal((await poll(signIn.deviceToken)).body.state,'expired');
 assert.equal((await post('start',{mode:'enroll'},{token:signed.token})).status,403);

 // Assert both required verification and account incarnation binding without ever
 // exporting or inspecting the virtual authenticator private key.
 await cdp('WebAuthn.setUserVerified',{authenticatorId:authenticator,isUserVerified:false});
 const noVerification=await start('login');
 const prepared=await post('options',{browserToken:noVerification.browserToken},{sender:origin});
 assert.equal(prepared.body.options.userVerification,'required');
 const negative=await post('finish',{browserToken:noVerification.browserToken,response:{id:'fixture_bad'}},{sender:origin});
 assert.equal(negative.status,401);
 assert.equal((await poll(noVerification.deviceToken)).body.state,'failed');
 await cdp('WebAuthn.setUserVerified',{authenticatorId:authenticator,isUserVerified:true});

 await db.run('DELETE FROM sessions WHERE login=?',login);
 await db.run('DELETE FROM users WHERE login=?',login);
 await db.run('INSERT INTO users VALUES (?,?,?,NULL)',login,'fixture-new-incarnation',Buffer.alloc(64,0xEE));
 assert.deepEqual(await useFlow(await start('login')),{state:'failed'});
 assert.equal(Number((await db.get('SELECT COUNT(*) AS n FROM sessions')).n),0);
 const stale=await start('login');
 const clock=Date.now;
 try{
  Date.now=()=>clock()+180001;
  assert.equal((await poll(stale.deviceToken)).body.state,'expired');
 }finally{Date.now=clock;}
 console.log(postgresClient?'PG-DIALECT':'SQLITE','PASS actual Chromium/WebAuthn enrolment and authentication, RP page and origin headers, fresh password gate, distinct tokens, single-use challenge/claim, stale credentials rejected and flow expiry.');
}finally{
 socket?.close();child?.kill();
 await new Promise(resolve=>server.close(resolve));
 await db.close();
}