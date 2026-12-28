
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {randomUUID} from 'node:crypto';
import {fileURLToPath} from 'node:url';
const port=18467;
const cleanEnv=Object.fromEntries(Object.entries(process.env).filter(([k])=>!(/^(?:GLASS_|SMTP_|HOST67_|DATABASE_URL$|PORT$)/i.test(k))));
const child=spawn(process.execPath,[fileURLToPath(new URL('./server.mjs',import.meta.url))],{
 env:{...cleanEnv,GLASS_BIND:'127.0.0.1',GLASS_DB:':memory:',PORT:String(port),DATABASE_URL:'',
 GLASS_REQUIRE_POSTGRES:'',SMTP_HOST:'',HOST67_MAIL_TOKEN:''},stdio:['ignore','pipe','inherit']});
async function post(route,body,token='',status=200,signal){
 const r=await fetch('http://127.0.0.1:'+port+route,{method:'POST',
  headers:{'content-type':'application/json','authorization':'Bearer '+token},body:JSON.stringify(body),signal});
 assert.equal(r.status,status);
 if(r.ok)return r.json();
}
const wait=ms=>new Promise(ok=>setTimeout(ok,ms));
try{
 await once(child.stdout,'data');
 const pair={login:'lab-'+randomUUID().slice(0,8),password:randomUUID()};
 const a=(await post('/api/account',{...pair,action:'register'})).token;
 const b=(await post('/api/account',{...pair,action:'login'})).token;
 const other=(await post('/api/account',{...pair,login:pair.login+'-other',action:'register'})).token;
 const watch=(token,version,signal)=>post('/api/sync/watch',{version},token,200,signal);
 await post('/api/sync/watch',{version:''},'',401);
 await post('/api/sync/watch',{version:'invalid'},a,400);
 const initial=await watch(b,'');
 assert.deepEqual(initial,{version:'0:0'});
 const payload='V'.repeat(60);
 let ended=false,now=performance.now();
 const update=watch(b,initial.version).then(v=>{ended=true;return v});
 await wait(180);
 assert.equal(ended,false);
 await post('/api/sync',{action:'push',scope:'avatar',rev:0,payload},other);
 await wait(180);
 assert.equal(ended,false,'different account woke B');
 await post('/api/sync',{action:'push',scope:'avatar',rev:0,payload},a);
 assert.deepEqual(await update,{version:'1:1'});
 assert.ok(performance.now()-now<2200,'same-account wake took longer than expected');
 assert.equal((await post('/api/sync',{action:'pull',scope:'avatar'},b)).payload,payload);
 const expired=watch(b,'1:1').then(()=>{throw Error('expired session got 200')},error=>error);
 await wait(180);await post('/api/account',{action:'logout'},b);
 await post('/api/sync',{action:'push',scope:'avatar',rev:1,payload},a);
 assert.match(String(await expired),/401/);
 const cancel=new AbortController();
 const aborted=watch(a,'1:2',cancel.signal).then(()=>{throw Error('no cancel')},error=>error);
 await wait(160);cancel.abort();assert.equal((await aborted).name,'AbortError');
 assert.deepEqual(await watch(a,''),{version:'1:2'});
 console.log('PASS: two synthetic sessions wake and see write; unrelated account isolated; revocation, validation and cancellation');
}finally{child.kill()}
