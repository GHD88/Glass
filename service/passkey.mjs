import express from 'express';
import {rateLimit} from 'express-rate-limit';
import {concurrent,protectedWork} from './security.mjs';
import {randomBytes,createHash} from 'node:crypto';
import {createRequire} from 'node:module';
import {dirname,resolve} from 'node:path';
import {fileURLToPath} from 'node:url';
import {
 generateRegistrationOptions,verifyRegistrationResponse,
 generateAuthenticationOptions,verifyAuthenticationResponse
} from '@simplewebauthn/server';

const ORIGIN='https://glass-browser.host67.com';
const FLOW_MS=180000, RECENT_MS=300000, SESSION_MS=30*86400000;
const random=()=>randomBytes(32).toString('hex');
const digest=value=>createHash('sha256').update(value).digest('hex');
const validToken=value=>typeof value==='string'&&/^[a-f0-9]{64}$/.test(value);
const credentialID=value=>typeof value==='string'&&/^[A-Za-z0-9_-]{1,2048}$/.test(value);
const handleFor=(login,salt)=>createHash('sha256').update('Glass WebAuthn user v1').update('\0').update(login).update('\0').update(salt).digest();
const parser=express.json({limit:'80kb'});
const require=createRequire(import.meta.url);
const browserLibrary=resolve(dirname(require.resolve('@simplewebauthn/browser')),'../dist/bundle/index.umd.min.js');
const local=name=>fileURLToPath(new URL(name,import.meta.url));
const noPasswordNotes={notePasswordSession(){}};
const cap=limit=>rateLimit({windowMs:60000,limit,standardHeaders:'draft-8',legacyHeaders:false});

export async function registerPasskeys(app,db,origin,{fixtureLoopback=false}={}){
 const loopback=fixtureLoopback&&/^http:\/\/localhost:[1-9]\d{0,4}$/.test(origin||'');
 if(origin!==ORIGIN&&!loopback)return noPasswordNotes;
 const rpID=new URL(origin).hostname;
 // Bind to the current account incarnation. An old credential cannot work for a
 // deleted username that's subsequently registered again, even before cleanup.
 await db.run('CREATE TABLE IF NOT EXISTS passkey_credentials (id TEXT PRIMARY KEY, login TEXT NOT NULL, account_salt TEXT NOT NULL, public_key TEXT NOT NULL, counter BIGINT NOT NULL)');

 const byBrowser=new Map(),byDevice=new Map(),recentPassword=new Map();
 function expire(now){
  for(const [key,flow] of byBrowser)if(flow.expires<=now){byBrowser.delete(key);byDevice.delete(flow.device);}
  for(const [key,expires] of recentPassword)if(expires<=now)recentPassword.delete(key);
 }
 function notePasswordSession(token){
  if(!validToken(token))return;
  const now=Date.now();expire(now);
  if(recentPassword.size>=1024)recentPassword.delete(recentPassword.keys().next().value);
  recentPassword.set(digest(token),now+RECENT_MS);
 }
 function lookup(body,key,map){
  const token=body?.[key];
  return validToken(token)?map.get(digest(token)):undefined;
 }
 function consume(flow){
  byBrowser.delete(flow.browser);byDevice.delete(flow.device);
 }
 function fresh(flow){return flow.expires>Date.now()&&byDevice.get(flow.device)===flow;}
 const handset=(req,res,next)=>{
  if(req.get('Origin'))return res.sendStatus(403);
  next();
 };
 const officialPage=(req,res,next)=>{
  if(req.get('Origin')!==origin)return res.sendStatus(403);
  next();
 };
 const accountFor=async(key,now)=>db.get('SELECT s.login,u.salt FROM sessions s JOIN users u ON u.login=s.login WHERE s.key=? AND s.expires>?',key,now);
 const pageHeaders=(req,res,next)=>{
  res.set({
   'Cache-Control':'no-store',
   'Referrer-Policy':'no-referrer',
   'Content-Security-Policy':"default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
   'Permissions-Policy':'publickey-credentials-get=(self), publickey-credentials-create=(self)',
   'X-Frame-Options':'DENY'
  });
  next();
 };
 app.get('/passkey',pageHeaders,(req,res)=>res.sendFile(local('./passkey.html')));
 app.get('/passkey-client.js',pageHeaders,(req,res)=>res.sendFile(local('./passkey-client.js')));
 app.get('/passkey-client.css',pageHeaders,(req,res)=>res.sendFile(local('./passkey-client.css')));
 app.get('/passkey-webauthn.js',pageHeaders,(req,res)=>res.sendFile(browserLibrary));

 app.post('/api/passkey/start',cap(30),handset,parser,async(req,res)=>{
  const mode=req.body?.mode;
  if(mode!=='login'&&mode!=='enroll')return res.sendStatus(400);
  const now=Date.now();expire(now);
  let account=null,session=null;
  if(mode==='enroll'){
   const token=req.get('Authorization')?.match(/^Bearer ([a-f0-9]{64})$/)?.[1];
   if(!token)return res.sendStatus(401);
   session=digest(token);
   account=await accountFor(session,now);
   if(!account)return res.sendStatus(401);
   if((recentPassword.get(session)||0)<=Date.now())return res.sendStatus(403);
  }
  if(byDevice.size>=512)return res.sendStatus(429);
  const browserToken=random(),deviceToken=random();
  const flow={mode,phase:'initial',expires:Date.now()+FLOW_MS,account,session,browser:digest(browserToken),device:digest(deviceToken)};
  byDevice.set(flow.device,flow);byBrowser.set(flow.browser,flow);
  res.json({browserToken,deviceToken,browserUrl:origin+'/passkey'});
 });
 app.post('/api/passkey/options',cap(60),officialPage,parser,async(req,res)=>{
  const flow=lookup(req.body,'browserToken',byBrowser);
  if(!flow||!fresh(flow))return res.sendStatus(410);
  if(flow.phase!=='initial')return res.sendStatus(409);
  flow.phase='preparing';
  try{
   let options;
   if(flow.mode==='enroll'){
    const {login,salt}=flow.account;
    const existing=await db.all('SELECT id FROM passkey_credentials WHERE login=? AND account_salt=? LIMIT 16',login,salt);
    if(existing.length>=16){flow.phase='failed';return res.sendStatus(409);}
    options=await generateRegistrationOptions({
     rpName:'Glass',rpID,userName:login,userID:handleFor(login,salt),
     attestationType:'none',timeout:120000,
     authenticatorSelection:{residentKey:'required',userVerification:'required'},
     excludeCredentials:existing.map(({id})=>({id}))
    });
   }else options=await generateAuthenticationOptions({rpID,userVerification:'required',timeout:120000});
   if(!fresh(flow))return res.sendStatus(410);
   flow.challenge=options.challenge;flow.phase='prepared';
   res.json({mode:flow.mode,options});
  }catch{flow.phase='failed';res.sendStatus(502);}
 });
 app.post('/api/passkey/finish',cap(60),officialPage,concurrent(8),parser,protectedWork(async(req,res)=>{
  const flow=lookup(req.body,'browserToken',byBrowser);
  if(!flow||!fresh(flow))return res.sendStatus(410);
  if(flow.phase!=='prepared')return res.sendStatus(409);
  flow.phase='verifying';
  const response=req.body?.response;
  const common={expectedChallenge:flow.challenge,expectedOrigin:origin,expectedRPID:rpID,requireUserVerification:true};
  delete flow.challenge;
  try{
   if(!credentialID(response?.id))throw new Error('Bad credential id');
   if(flow.mode==='enroll'){
    const {login,salt}=flow.account;
    if((recentPassword.get(flow.session)||0)<=Date.now())throw new Error('Password confirmation expired');
    const check=await verifyRegistrationResponse({...common,response});
    if(!check.verified||!fresh(flow)||(recentPassword.get(flow.session)||0)<=Date.now())throw new Error('Not verified');
    const {credential}=check.registrationInfo;
    // Keep the WebAuthn result and account/session eligibility tied together at the write.
    const committed=await db.run(
     'INSERT INTO passkey_credentials (id,login,account_salt,public_key,counter) SELECT ?,u.login,u.salt,?,? FROM users u JOIN sessions s ON s.login=u.login WHERE u.login=? AND u.salt=? AND s.key=? AND s.expires>? AND (SELECT COUNT(*) FROM passkey_credentials WHERE login=? AND account_salt=?)<16 ON CONFLICT(id) DO NOTHING',
     credential.id,Buffer.from(credential.publicKey).toString('base64'),credential.counter,login,salt,flow.session,Date.now(),login,salt);
    if(!committed.changes)throw new Error('Enrollment unavailable');
   }else{
    const found=await db.get('SELECT c.id,c.login,c.account_salt,c.public_key,c.counter FROM passkey_credentials c JOIN users u ON u.login=c.login AND u.salt=c.account_salt WHERE c.id=?',response.id);
    if(!found||response.response?.userHandle!==handleFor(found.login,found.account_salt).toString('base64url'))throw new Error('Credential unavailable');
    const counter=Number(found.counter);
    if(!Number.isSafeInteger(counter)||counter<0)throw new Error('Credential counter unavailable');
    const check=await verifyAuthenticationResponse({
      ...common,response,credential:{id:found.id,publicKey:Buffer.from(found.public_key,'base64'),counter}
    });
    if(!check.verified||!fresh(flow))throw new Error('Not verified');
    const changed=await db.run('UPDATE passkey_credentials SET counter=? WHERE id=? AND login=? AND account_salt=? AND counter=?',
      check.authenticationInfo.newCounter,found.id,found.login,found.account_salt,counter);
    if(!changed.changes)throw new Error('Credential changed');
    flow.account={login:found.login,salt:found.account_salt,id:found.id};
   }
   flow.phase='ready';res.json({ok:true});
  }catch{flow.phase='failed';res.sendStatus(401);}
 }));
 app.post('/api/passkey/poll',cap(180),handset,parser,async(req,res)=>{
  const flow=lookup(req.body,'deviceToken',byDevice);
  if(!flow||!fresh(flow))return res.json({state:'expired'});
  if(flow.phase==='failed'){consume(flow);return res.json({state:'failed'});}
  if(flow.phase!=='ready')return res.json({state:'pending'});
  consume(flow); // only this caller can claim the result, even while the database awaits
  if(flow.mode==='enroll')return res.json({state:'ready'});
  const {login,salt,id}=flow.account,token=random();
  try{
   const committed=await db.run(
    'INSERT INTO sessions (key,login,expires) SELECT ?,u.login,? FROM users u JOIN passkey_credentials c ON c.login=u.login AND c.account_salt=u.salt WHERE u.login=? AND u.salt=? AND c.id=?',
    digest(token),Date.now()+SESSION_MS,login,salt,id);
   if(!committed.changes)return res.json({state:'failed'});
   res.json({state:'ready',login,token});
  }catch{res.json({state:'failed'});}
 });
 return {notePasswordSession};
}
