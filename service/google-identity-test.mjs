import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import express from 'express';
import {makeDatabase} from './database.mjs';
import {registerIdentity} from './google-identity.mjs';
const id='12345-fixture.apps.googleusercontent.com',secret='not-a-real-secret';
const env={GLASS_ORIGIN:'https://glass-browser.host67.com',GLASS_GOOGLE_CLIENT_ID:id,GLASS_GOOGLE_CLIENT_SECRET:secret};
const verifier='x'.repeat(43), challenge=createHash('sha256').update(verifier).digest('base64url');
let postgresClient;
if(process.env.GLASS_TEST_PGLITE_MODULE){
    const {PGlite}=await import(process.env.GLASS_TEST_PGLITE_MODULE);const pgdb=new PGlite();let lease=Promise.resolve();
    const query=async(sql,params)=>{const r=await pgdb.query(sql,params);return {...r,rowCount:r.affectedRows??r.rows.length}};
    postgresClient={query,async connect(){let done;const waiting=lease;lease=new Promise(resolve=>{done=resolve});await waiting;return{query,release:done}},end:()=>pgdb.close()};
}
const db=await makeDatabase({filename:':memory:',postgresClient});
let claims,exchangeCalls=0;
const app=express(),limit=()=>((req,res,next)=>next());
const identity=await registerIdentity(app,db,env,limit,async p=>{
    ++exchangeCalls; assert.equal(p.clientId,id);assert.equal(p.codeVerifier,verifier);
    assert.equal(p.redirectUri,'http://127.0.0.1:49153/oauth/google/callback');
    return claims;
});
const server=app.listen(0,'127.0.0.1');await new Promise(r=>server.once('listening',r));
const base='http://127.0.0.1:'+server.address().port+'/api/identity/';
async function post(path,body,headers={}){const r=await fetch(base+path,{method:'POST',headers:{'content-type':'application/json',...headers},body:JSON.stringify(body)});return [r.status,await r.json().catch(()=>null)]}
const start=async (patch={})=>{
    const [status,data]=await post('google/start',{mode:'login',redirectUri:'http://127.0.0.1:49153/oauth/google/callback',codeChallenge:challenge,...patch});assert.equal(status,200);return data;
};
const finish=async flow=>post('google/finish',{flowToken:flow.flowToken,code:'synthetic_code',codeVerifier:verifier});
const valid=flow=>({iss:'https://accounts.google.com',aud:id,sub:'subject-fixture',nonce:flow.nonce,exp:Math.floor(Date.now()/1000)+600,email:'same@example.invalid'});
try{
    await db.run('INSERT INTO users VALUES (?,?,?,NULL)','normal-account','salt',Buffer.alloc(64));
    let [status,v]=await post('providers',{});assert.equal(status,200);assert.equal(v.providers.google.signIn,true);assert.equal(v.providers.google.link,false);assert.equal(v.providers.apple.signIn,false);
    assert.equal((await post('google/start',{mode:'link'}))[0],400);
    for(const redirectUri of ['https://127.0.0.1:49153/oauth/google/callback','http://localhost:49153/oauth/google/callback','http://127.0.0.1:49153/oauth/google/callback?q=1','http://127.0.0.1:70000/oauth/google/callback'])assert.equal((await post('google/start',{mode:'login',redirectUri,codeChallenge:challenge}))[0],400);
    assert.equal((await post('providers',{}, {Origin:env.GLASS_ORIGIN}))[0],403);
    const f=await start();claims=valid(f);
    assert.equal((await post('google/finish',{flowToken:f.flowToken,code:'synthetic_code',codeVerifier:'z'.repeat(43)}))[0],401);
    assert.equal(exchangeCalls,0);
    const pair=await Promise.all([finish(f),finish(f)]);
    assert.deepEqual(pair.map(p=>p[0]).sort(),[200,410]);
    const result=pair.find(p=>p[0]===200)[1];assert.equal(result.provider,'google');assert.notEqual(result.login,'normal-account');
    assert.equal((await db.get('SELECT count(*) n FROM users')).n,2);
    const second=await start();claims=valid(second);v=(await finish(second))[1];assert.equal(v.login,result.login);assert.notEqual(v.token,result.token);
    [status,v]=await post('providers',{}, {Authorization:'Bearer '+v.token});assert.equal(status,200);assert.equal(v.providers.google.connected,true);
    const other=await start();claims={...valid(other),sub:'other-subject'};v=(await finish(other))[1];assert.notEqual(v.login,result.login);
    assert.equal((await db.get('SELECT count(*) n FROM users')).n,3);
    for(const bad of [{iss:'bad'},{aud:'wrong'},{nonce:'wrong'},{exp:1},{sub:''}]){
        const q=await start();claims={...valid(q),...bad};assert.equal((await finish(q))[0],401);assert.equal((await finish(q))[0],410);
    }
    await db.run('DELETE FROM users WHERE login=?',result.login);
    assert.equal((await db.get('SELECT count(*) n FROM google_identities WHERE subject=?','subject-fixture')).n,0);
    const recreated=await start();claims=valid(recreated);v=(await finish(recreated))[1];assert.notEqual(v.login,result.login);
    const oldToken='a'.repeat(64),secondToken='b'.repeat(64),revokedToken='c'.repeat(64),digest=t=>createHash('sha256').update(t).digest('hex');
    const oldHeaders={Authorization:'Bearer '+oldToken};const secondHeaders={Authorization:'Bearer '+secondToken};const revokedHeaders={Authorization:'Bearer '+revokedToken};
    await db.run('INSERT INTO users VALUES (?,?,?,NULL)','normal-second','salt2',Buffer.alloc(64));
    await db.run('INSERT INTO users VALUES (?,?,?,NULL)','normal-revoked','salt3',Buffer.alloc(64));
    for(const [t,l] of [[oldToken,'normal-account'],[secondToken,'normal-second'],[revokedToken,'normal-revoked']])await db.run('INSERT INTO sessions VALUES (?,?,?)',digest(t),l,Date.now()+60000);
    const linkBody={mode:'link',redirectUri:'http://127.0.0.1:49153/oauth/google/callback',codeChallenge:challenge};
    assert.equal((await post('google/start',linkBody,oldHeaders))[0],403);
    identity.notePasswordSession(oldToken);identity.notePasswordSession(secondToken);identity.notePasswordSession(revokedToken);
    assert.equal((await post('providers',{},oldHeaders))[1].providers.google.link,true);
    const link=(await post('google/start',linkBody,oldHeaders))[1];
    claims={...valid(link),sub:'link-to-existing'};
    const linkFinish={flowToken:link.flowToken,code:'synthetic_code',codeVerifier:verifier};
    assert.equal((await post('google/finish',linkFinish,secondHeaders))[0],403);
    const linked=await post('google/finish',linkFinish,oldHeaders);assert.equal(linked[0],200);assert.equal(linked[1].token,undefined);
    assert.equal((await post('providers',{},oldHeaders))[1].providers.google.connected,true);
    const fromLink=await start();claims={...valid(fromLink),sub:'link-to-existing'};assert.equal((await finish(fromLink))[1].login,'normal-account');
    const conflict=(await post('google/start',linkBody,secondHeaders))[1];claims={...valid(conflict),sub:'link-to-existing'};
    assert.equal((await post('google/finish',{flowToken:conflict.flowToken,code:'synthetic_code',codeVerifier:verifier},secondHeaders))[0],409);
    const revoked=(await post('google/start',linkBody,revokedHeaders))[1];claims={...valid(revoked),sub:'cannot-link'};
    await db.run('DELETE FROM sessions WHERE key=?',digest(revokedToken));
    assert.equal((await post('google/finish',{flowToken:revoked.flowToken,code:'synthetic_code',codeVerifier:verifier},revokedHeaders))[0],403);
    console.log('PASS HTTP routes, nonce, issuer, audience, expiry, PKCE mismatch, one-time/concurrent finish, existing mapping, different sub same email, connected, authorized linking, no cross-session linking, no duplicate mapping, revoked linking denied, account deletion.');
    const off=express();await registerIdentity(off,db,{},limit);const os=off.listen(0,'127.0.0.1');await new Promise(r=>os.once('listening',r));try{
        const r=await fetch('http://127.0.0.1:'+os.address().port+'/api/identity/providers',{method:'POST',headers:{'content-type':'application/json'},body:'{}'});
        v=await r.json();assert.equal(v.providers.google.signIn,false);
        const q=await fetch('http://127.0.0.1:'+os.address().port+'/api/identity/google/start',{method:'POST',headers:{'content-type':'application/json'},body:'{}'});assert.equal(q.status,503);
    }finally{await new Promise(r=>os.close(r))}
    console.log('PASS no-config fail closed');
}finally{await new Promise(r=>server.close(r));await db.close()}
