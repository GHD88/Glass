import assert from 'node:assert/strict';
import express from 'express';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:net';
import {mkdtemp,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath,pathToFileURL} from 'node:url';
import {randomBytes,randomUUID} from 'node:crypto';
import {DatabaseSync} from 'node:sqlite';
import {makeDatabase} from './database.mjs';
import {configureProxy,digest,concurrent,protectedWork,issuePasswordSession} from './security.mjs';
import {setTimeout as delay} from 'node:timers/promises';

const noSecrets=Object.fromEntries(Object.entries(process.env).filter(([k])=>!(/^(?:GLASS_|SMTP_|HOST67_|DATABASE_URL$|PORT$)/i.test(k))));
async function loop(app,run){
 const server=app.listen(0,'127.0.0.1');await once(server,'listening');
 try{await run('http://127.0.0.1:'+server.address().port)}finally{await new Promise(r=>server.close(r))}
}
for(const bad of ['1','true','0.0.0.0/0','::/0','bogus'])assert.throws(()=>configureProxy(express(),bad));
for(const [trusted,wanted] of [[undefined,'127.0.0.1'],['127.0.0.1','198.51.100.10']]){
 const app=express();configureProxy(app,trusted);app.get('/',(req,res)=>res.json({ip:req.ip}));
 await loop(app,async base=>{
  const r=await fetch(base,{headers:{'X-Forwarded-For':'198.51.100.10'}});
  assert.equal((await r.json()).ip,wanted);
 });
}
console.log('PASS client-forwarding header ignored by default and accepted only from explicit trusted proxy.');
const app=express();let entered,release,completed;
const waiting=new Promise(r=>entered=r),block=new Promise(r=>release=r),doneWork=new Promise(r=>completed=r);
app.get('/',concurrent(1),protectedWork(async(req,res)=>{entered();await block;completed();if(!res.destroyed)res.send('done')}));
await loop(app,async base=>{
 const abort=new AbortController();const first=fetch(base,{signal:abort.signal}).catch(e=>e.name);
 await waiting;abort.abort();await first;await delay(80);
 assert.equal((await fetch(base)).status,429,'aborted work must retain admission slot');
 release();await doneWork;await delay(100);
 assert.equal((await fetch(base)).status,200);
});
console.log('PASS disconnected expensive handler retains slot until work finishes.');

const work=await mkdtemp(join(tmpdir(),'glass-sec56-'));
let child,exit;
try{
 const holder=createServer().listen(0,'127.0.0.1');await once(holder,'listening');
 const port=holder.address().port;await new Promise(r=>holder.close(r));
 const file=join(work,'test.sqlite');
 child=spawn(process.execPath,[fileURLToPath(new URL('./server.mjs',import.meta.url))],{env:{...noSecrets,GLASS_DB:file,PORT:String(port)},stdio:['ignore','pipe','pipe'],windowsHide:true});
 exit=once(child,'exit');
 await Promise.race([once(child.stdout,'data'),exit.then(([status])=>{throw Error('Test server exited '+status)}),delay(12000,null,{ref:false}).then(()=>{throw Error('Test server startup timed out')})]);
 const base='http://127.0.0.1:'+port,account='/api/account',sync='/api/sync';
 async function post(route,body,token='',status=200,extra={}){
  const res=await fetch(base+route,{method:'POST',headers:{'Content-Type':'application/json','Authorization':'Bearer '+token,...extra},body:JSON.stringify(body)});
  assert.equal(res.status,status,route);
  if(res.ok)return res.json();
 }
 const a=(await post(account,{action:'register',login:'fixture-a',password:randomUUID()})).token;
 const b=(await post(account,{action:'register',login:'fixture-b',password:randomUUID()})).token;
 const payload='A'.repeat(80);
 await post(sync,{action:'push',scope:'passwords',rev:0,payload},a);
 assert.deepEqual(await post(sync,{action:'pull',scope:'passwords'},b),{scope:'passwords',rev:0,payload:null});
 await post(sync,{action:'pull'},a,401,{Authorization:a});
 await post(sync,{action:'pull'},a,401,{Authorization:'Basic '+a});
 await post(sync,{action:'pull'},a,403,{Origin:'https://example.invalid'});
 await post(sync,{action:'pull'},a,415,{'Content-Encoding':'gzip'});
 await post(sync,{action:'push',scope:'avatar',rev:2147483647,payload},a,400);
 // Exercise the real HTTP quota status and index with tiny synthetic
 // monthly blobs; no giant allocation is needed.
 for(let i=0;i<128;i++){
  const scope='history/'+(2000+Math.floor(i/12))+'-'+String(i%12+1).padStart(2,'0');
  await post(sync,{action:'push',scope,rev:0,payload},b);
 }
 await post(sync,{action:'push',scope:'history/2011-01',rev:0,payload},b,413);
 assert.equal((await post(sync,{action:'historyIndex'},b)).entries.length,128);
 assert.equal((await post(sync,{action:'push',scope:'history/2000-01',rev:1,payload},b)).rev,2);
 assert.equal((await post(sync,{action:'historyIndex'},a)).entries.length,0);
 console.log('PASS real HTTP quota 413, 128 monthly scopes, existing updates and tenant-separated index.');
 await post(account,{action:'logout'},a);
 await post(sync,{action:'push',scope:'passwords',rev:1,payload},a,401);
 // Simulate incomplete manual deletion in the dedicated test database only.
 const orphan=randomBytes(32).toString('hex'),sql=new DatabaseSync(file);
 sql.prepare('INSERT INTO sessions VALUES (?,?,?)').run(digest(orphan),'orphan',Date.now()+3600000);
 sql.prepare('INSERT INTO vaults VALUES (?,1,?)').run('orphan:passwords',payload);
 sql.close();
 await post(sync,{action:'pull',scope:'passwords'},orphan,401);
 await post(account,{action:'load'},orphan,401);
 await post(account,{action:'register',login:'orphan',password:randomUUID()},'',409);
 console.log('PASS live server: strict bearer, cross-origin restriction, compressed-body rejection, scope isolation, revoked/orphan sessions rejected, orphan registration blocked.');
 // Invalid account calls are cheap and must still share a per-peer IP cap,
 // regardless of client-supplied forwarding headers.
 let rateLimited=false;
 for(let i=0;i<30;i++){
  const res=await fetch(base+account,{method:'POST',headers:{'Content-Type':'application/json','X-Forwarded-For':'198.51.100.'+(i+1)},body:'{"action":"load"}'});
  if(res.status===429){rateLimited=true;break;}
  assert.equal(res.status,401);
 }
 assert.equal(rateLimited,true);
 console.log('PASS changing spoofed X-Forwarded-For cannot bypass actual server rate limit.');
}finally{
 if(child){child.kill();await exit}
 await rm(work,{recursive:true,force:true});
}
async function quotaTest(db){
 const a='qa-a',b='qa-b',ka='a'.repeat(64),kb='b'.repeat(64);
 for(const [login,key] of [[a,ka],[b,kb]]){
  await db.run('INSERT INTO users VALUES (?,?,?,NULL)',login,'salt',Buffer.alloc(64));
  await db.run('INSERT INTO sessions VALUES (?,?,?)',key,login,Date.now()+3600000);
 }
 const stale='c'.repeat(64),fresh='d'.repeat(64);
 // Simulate derivation against a previous account incarnation. The actual
 // issuance SQL called by /api/account must fail closed on the old salt.
 await db.run('UPDATE users SET salt=? WHERE login=?','fresh-salt',a);
 assert.equal(await issuePasswordSession(db,stale,a,'salt',Date.now()+3600000),false);
 assert.equal(await db.get('SELECT key FROM sessions WHERE key=?',stale),undefined);
 assert.equal(await issuePasswordSession(db,fresh,a,'fresh-salt',Date.now()+3600000),true);
 await db.run('DELETE FROM sessions WHERE key=?',fresh);
 const limits={maxBytes:100,maxItems:2};
 const write=(key,login,scope,rev,payload,cap=limits)=>db.writeVault({key,login,vault:login+':'+scope,rev,payload,limits:cap});
 const results=await Promise.all([write(ka,a,'avatar',0,'A'.repeat(60)),write(ka,a,'passwords',0,'B'.repeat(60))]);
 assert.deepEqual(results.map(x=>x.state).sort(),['quota','written']);
 const winner=results[0].state==='written'?'avatar':'passwords';
 assert.equal((await write(kb,b,'avatar',0,'Z'.repeat(90))).state,'written');
 assert.equal((await write(ka,a,winner,0,'Z'.repeat(20))).state,'conflict');
 // Existing over-limit records can shrink or stay the same but never grow.
 assert.equal((await write(ka,a,winner,1,'X'.repeat(50),{maxBytes:30,maxItems:1})).state,'written');
 assert.equal((await write(ka,a,winner,2,'X'.repeat(51),{maxBytes:30,maxItems:1})).state,'quota');
 await db.run('DELETE FROM sessions WHERE key=?',ka);
 assert.equal((await write(ka,a,winner,2,'K'.repeat(20))).state,'unauthorized');
 assert.equal((await db.get('SELECT rev FROM vaults WHERE login=?',a+':'+winner)).rev,2);
}
const sql=await makeDatabase({filename:':memory:'});
try{await quotaTest(sql);console.log('PASS atomic SQLite quota, competing writes, account isolation, conflict and revoked-session rejection.')}finally{await sql.close()}
if(process.env.GLASS_TEST_PGLITE==='1'){
 const {PGlite}=await import(process.env.GLASS_TEST_PGLITE_MODULE?pathToFileURL(process.env.GLASS_TEST_PGLITE_MODULE).href:'@electric-sql/pglite');
 const pg=new PGlite();
 // The PGlite adapter has one connection, so serialize transaction leases.
 let queue=Promise.resolve();
 const adapter={query:(...args)=>pg.query(...args),connect:async()=>{
  let done;const previous=queue;queue=new Promise(r=>done=r);await previous;
  return {query:(...args)=>pg.query(...args),release:done};
 },end:()=>pg.close()};
 const db=await makeDatabase({postgresClient:adapter});
 try{await quotaTest(db);console.log('PASS PostgreSQL dialect/PGlite quota and revocation.')}finally{await db.close()}
}
