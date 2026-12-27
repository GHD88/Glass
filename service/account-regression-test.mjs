import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {randomUUID,createHash} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import {createServer} from 'node:net';
import {setTimeout as delay} from 'node:timers/promises';
import {OAuth2Client} from 'google-auth-library';
import {exchangeGoogle,registerIdentity} from './google-identity.mjs';
import {makeDatabase} from './database.mjs';
import express from 'express';

// Avoid inheriting production database, mail, Google or bind configuration.
const cleanEnv=Object.fromEntries(Object.entries(process.env).filter(([k])=>!(/^(?:GLASS_|SMTP_|HOST67_|DATABASE_URL$|PORT$)/i.test(k))));
async function isolated(run){
 const holder=createServer().listen(0,'127.0.0.1');await once(holder,'listening');
 const port=holder.address().port;await new Promise(r=>holder.close(r));
 const child=spawn(process.execPath,[fileURLToPath(new URL('./server.mjs',import.meta.url))],{env:{...cleanEnv,GLASS_DB:':memory:',PORT:String(port)},stdio:['ignore','pipe','pipe'],windowsHide:true});
 const exited=once(child,'exit');
 const base='http://127.0.0.1:'+port;
 try{
   await Promise.race([once(child.stdout,'data'),exited.then(([status])=>{throw Error('Test server exited '+status)}),delay(12000,null,{ref:false}).then(()=>{throw Error('Test server startup timed out')})]);
   const account=async(body,signal)=>{
     const r=await fetch(base+'/api/account',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body),signal});
     return r.status;
   };
   await run(account);
 }finally{child.kill();await exited}
}
await isolated(async account=>{
 const pairs=Array.from({length:10},(_,i)=>({login:'burst-'+i,password:randomUUID()}));
 const start=performance.now();
 assert.deepEqual(await Promise.all(pairs.map(p=>account({...p,action:'register'}))),Array(10).fill(200));
 const registrations=Math.round(performance.now()-start);
 assert.deepEqual(await Promise.all(pairs.map(p=>account({...p,action:'login'}))),Array(10).fill(200));
 assert.equal(await account({...pairs[0],password:randomUUID(),action:'login'}),401);
 const duplicate={login:'duplicate',password:randomUUID(),action:'register'};
 assert.deepEqual((await Promise.all([account(duplicate),account(duplicate)])).sort(),[200,409]);
 assert.equal(await account({...duplicate,action:'login'}),200);
 assert.equal(await account({...duplicate,action:'login'}),429); // request 25, existing per-IP cap unchanged
 console.log('PASS 10 concurrent registrations in '+registrations+' ms, 10 concurrent logins, wrong password, same-login conflict and existing IP cap.');
});
await isolated(async account=>{
 const pending=Array.from({length:6},(_,i)=>account({login:'work-'+i,password:randomUUID(),action:'register'}));
 const controller=new AbortController();const cancelled={login:'cancelled',password:randomUUID()};
 const attempt=account({...cancelled,action:'register'},controller.signal).catch(e=>e.name);
 await delay(50);controller.abort();assert.equal(await attempt,'AbortError');
 assert.deepEqual(await Promise.all(pending),Array(6).fill(200));
 assert.equal(await account({...cancelled,action:'register'}),200);
 console.log('PASS disconnected queued request did not consume its account registration.');
});

// Exercise the real exchange boundary with in-process stub methods: no public provider call.
const id='12345-fixture.apps.googleusercontent.com',secret='not-a-real-secret';
const env={GLASS_ORIGIN:'https://glass-browser.host67.com',GLASS_GOOGLE_CLIENT_ID:id,GLASS_GOOGLE_CLIENT_SECRET:secret};
const verifier='x'.repeat(43),challenge=createHash('sha256').update(verifier).digest('base64url');
const redirectUri='http://127.0.0.1:49153/oauth/google/callback';
const originalGet=OAuth2Client.prototype.getToken,originalVerify=OAuth2Client.prototype.verifyIdToken;
const db=await makeDatabase({filename:':memory:'}),app=express();
await registerIdentity(app,db,env,()=>((req,res,next)=>next()),exchangeGoogle);
const server=app.listen(0,'127.0.0.1');await once(server,'listening');
const url='http://127.0.0.1:'+server.address().port+'/api/identity/google/';
async function post(path,body){const r=await fetch(url+path,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});return [r.status,await r.json().catch(()=>null)]}
async function flow(wanted){
 const [status,data]=await post('start',{mode:'login',redirectUri,codeChallenge:challenge});assert.equal(status,200);
 const response=await post('finish',{flowToken:data.flowToken,code:'synthetic',codeVerifier:verifier});
 assert.deepEqual(response,wanted);
 assert.equal((await post('finish',{flowToken:data.flowToken,code:'synthetic',codeVerifier:verifier}))[0],410);
}
try{
 const unavailable=[503,{state:'provider_unavailable'}],rejected=[401,{state:'provider_rejected'}];
 for(const status of [408,429,500,502]){
  OAuth2Client.prototype.getToken=async()=>{throw Object.assign(new Error('fixture'),{response:{status}})};
  await flow(unavailable);
 }
 for(const status of [400,401,403]){
  OAuth2Client.prototype.getToken=async()=>{throw Object.assign(new Error('fixture'),{response:{status}})};
  await flow(rejected);
 }
 OAuth2Client.prototype.getToken=async()=>{throw Object.assign(new Error('fixture'),{code:'ENOTFOUND'})};await flow(unavailable);
 OAuth2Client.prototype.getToken=async()=>({tokens:{id_token:'synthetic'}});
 OAuth2Client.prototype.verifyIdToken=async()=>{throw Object.assign(new Error('fixture cert retrieval'),{cause:{code:'ETIMEDOUT'}})};await flow(unavailable);
 OAuth2Client.prototype.verifyIdToken=async()=>{throw Error('fixture invalid signature')};await flow(rejected);
 assert.equal((await db.get('SELECT COUNT(*) AS n FROM users')).n,0);
 console.log('PASS Google network/TLS-related before validation, 408/429/5xx unavailable; 4xx rejection and bad signature remain fail closed, one-time flows.');
}finally{
 OAuth2Client.prototype.getToken=originalGet;OAuth2Client.prototype.verifyIdToken=originalVerify;
 await new Promise(resolve=>server.close(resolve));await db.close();
}
