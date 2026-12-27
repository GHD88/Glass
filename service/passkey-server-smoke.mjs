import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {mkdtemp} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import {join} from 'node:path';
import {createServer} from 'node:net';
import {once} from 'node:events';
import {setTimeout as delay} from 'node:timers/promises';

const reservation=createServer().listen(0,'127.0.0.1');
await once(reservation,'listening');
const port=reservation.address().port;
await new Promise(resolve=>reservation.close(resolve));
const published='https://glass-browser.host67.com', origin='http://127.0.0.1:'+port;
const temp=await mkdtemp(join(fileURLToPath(new URL('../',import.meta.url)),'native-api-'));
const env={SystemRoot:process.env.SystemRoot,WindowsDir:process.env.WindowsDir,PORT:String(port),GLASS_BIND:'127.0.0.1',
 GLASS_ORIGIN:published,GLASS_DB:join(temp,'test.sqlite')};
const child=spawn(process.execPath,['server.mjs'],{windowsHide:true,env,stdio:['ignore','pipe','pipe']});
let log='';
child.stderr.on('data',v=>{log+=v});
try{
 await new Promise((resolve,reject)=>{
  const timer=setTimeout(()=>reject(Error('server did not start: '+log)),15000);
  child.stdout.on('data',v=>{if(String(v).includes('Glass service ready')){clearTimeout(timer);resolve();}});
  child.once('error',reject);child.once('exit',code=>{clearTimeout(timer);reject(Error('server exit '+code+': '+log));});
 });
 const health=await (await fetch(origin+'/healthz')).json();
 assert.equal(health.database,'sqlite');
 const send=(path,body,auth)=>fetch(origin+path,{method:'POST',
  headers:{'Content-Type':'application/json',...(auth?{Authorization:'Bearer '+auth}:{})},body:JSON.stringify(body)});
 let r=await send('/api/account',{action:'register',login:'fixture_passkey_bridge',password:'isolated-fixture-only'});
 assert.equal(r.status,200);
 const creds=await r.json();
 assert.match(creds.token,/^[a-f0-9]{64}$/);
 r=await send('/api/passkey/start',{mode:'enroll'},creds.token);
 assert.equal(r.status,200);
 const flow=await r.json();
 assert.equal(flow.browserUrl,published+'/passkey');
 assert.notEqual(flow.deviceToken,flow.browserToken);
 r=await send('/api/account',{action:'logout'},creds.token);
 assert.equal(r.status,200);
 r=await send('/api/passkey/start',{mode:'enroll'},creds.token);
 assert.equal(r.status,401);
 console.log('PASS production server entry point in local fixture: account auth marks fresh password session; logged-out token cannot enroll; configured browser URL is the exact official HTTPS origin.');
}finally{
 child.kill();
 await Promise.race([once(child,'exit'),delay(1000)]);
}