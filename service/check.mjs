import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {randomUUID} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import sharp from 'sharp';
// Never inherit production database, mail, Google or bind credentials.
const cleanEnv=Object.fromEntries(Object.entries(process.env).filter(([k])=>!(/^(?:GLASS_|SMTP_|HOST67_|DATABASE_URL$|PORT$)/i.test(k))));
const child=spawn(process.execPath,[fileURLToPath(new URL('./server.mjs',import.meta.url))],{env:{...cleanEnv,GLASS_DB:':memory:',PORT:'18461'},windowsHide:true});
let token='';
async function post(body,status=200,route='account'){
 const r=await fetch('http://127.0.0.1:18461/api/'+route,{method:'POST',headers:{'Content-Type':'application/json','Authorization':'Bearer '+token},body:JSON.stringify(body)});
 assert.equal(r.status,status);
 if(r.ok)return r.json();
}
try{
 await once(child.stdout,'data');
 const pair={login:'glass-test',password:randomUUID()};
 token=(await post({...pair,action:'register'})).token;
 const data={theme:'Orange',engine:'Google',quick:[{title:'Sample',uri:'https://example.org/'}],groups:[]};
 await post({action:'save',data});
 await post({action:'logout'});
 await post({action:'load'},401);
 await post({...pair,action:'login',password:randomUUID()},401);
 token=(await post({...pair,action:'login'})).token;
 assert.deepEqual((await post({action:'load'})).data,data);
 const payload='Z'.repeat(80);
 assert.deepEqual(await post({action:'pull'},200,'sync'),{rev:0,payload:null,scope:'profile'});
 for(const scope of ['history','passwords','avatar','device-links']){
    assert.equal((await post({action:'push',scope,rev:0,payload:scope.replaceAll('-','')+payload},200,'sync')).rev,1);
    assert.equal((await post({action:'pull',scope},200,'sync')).payload,scope.replaceAll('-','')+payload);
 }
 assert.equal((await post({action:'push',scope:'profile-name',rev:0,payload:'N'+payload},200,'sync')).rev,1);
 assert.equal((await post({action:'pull',scope:'profile-name'},200,'sync')).payload,'N'+payload);
 await post({action:'pull',scope:'other'},400,'sync');
 assert.equal((await post({action:'push',rev:0,payload},200,'sync')).rev,1);
 const race=await Promise.all(['a','b'].map(x=>post({action:'push',rev:1,payload:x+payload},200,'sync')));
 assert.equal(race.filter(x=>x.conflict).length,1);
 assert.equal((await post({action:'pull'},200,'sync')).rev,2);
 await post({action:'logout'});await post({action:'pull'},401,'sync');
 token=(await post({...pair,login:'other-test',action:'register'})).token;
 assert.equal((await post({action:'pull'},200,'sync')).rev,0);
 for(const scope of ['history','passwords','avatar','device-links'])assert.equal((await post({action:'pull',scope},200,'sync')).rev,0);
 assert.equal((await post({action:'pull',scope:'profile-name'},200,'sync')).rev,0);
 console.log('Concurrent writes, revocation and account isolation OK');
 console.log('Register, backup, logout, rejection, login, restore OK');
 const img=await sharp({create:{width:24,height:24,channels:3,background:'violet'}}).png().toBuffer();
 await post({text:'Test',image:'data:image/png;base64,abc'},400,'feedback');
 await post({text:'Test',image:'data:image/png;base64,'+img.toString('base64')},503,'feedback');
 console.log('Rejected invalid picture, accepted PNG, no SMTP reported accurately');
}finally{child.kill()}
