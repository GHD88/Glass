import express from 'express';
import {randomBytes,createHash} from 'node:crypto';
import {OAuth2Client} from 'google-auth-library';

const ORIGIN='https://glass-browser.host67.com';
const FLOW_MS=5*60_000, SESSION_MS=30*86400_000, REAUTH_MS=5*60_000;
const random=()=>randomBytes(32).toString('hex');
const digest=text=>createHash('sha256').update(text).digest('hex');
const sha256Challenge=text=>createHash('sha256').update(text).digest('base64url');
const hexToken=text=>typeof text==='string'&&/^[a-f0-9]{64}$/.test(text);
const verifierValid=text=>typeof text==='string'&&/^[A-Za-z0-9._~-]{43,128}$/.test(text);
const challengeValid=text=>typeof text==='string'&&/^[A-Za-z0-9_-]{43}$/.test(text);
const clientIdValid=text=>typeof text==='string'&&/^[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com$/.test(text);
const redirectValid=text=>{
    if(typeof text!=='string')return false;
    const port=text.match(/^http:\/\/127\.0\.0\.1:([1-9][0-9]{3,4})\/oauth\/google\/callback$/)?.[1];
    return !!port&&+port>=1024&&+port<=65535;
};
const parser=express.json({limit:'16kb'});
const unavailable={status:'setup_required',signIn:false,link:false,connected:false};

const unavailableError=()=>Object.assign(new Error('Google provider unavailable'),{unavailable:true});
function providerOutage(error,duringExchange){
    for(let cause=error,depth=0;cause&&depth<4;cause=cause.cause,depth++){
        const status=cause.response?.status;
        if(Number.isInteger(status))return status===408||status===429||status>=500;
        if(/^(?:EAI_AGAIN|ENOTFOUND|ETIMEDOUT|ECONNRESET|ECONNREFUSED|EHOSTUNREACH|ENETUNREACH|EPIPE|CERT_|ERR_TLS_|UNABLE_TO_VERIFY_|SELF_SIGNED_|DEPTH_ZERO_)/.test(cause.code||''))return true;
    }
    return duringExchange&&!error?.response;
}

export async function exchangeGoogle({clientId,clientSecret,redirectUri,code,codeVerifier}){
    const client=new OAuth2Client(clientId,clientSecret,redirectUri);
    let tokens;
    try{({tokens}=await client.getToken({code,codeVerifier,redirect_uri:redirectUri}))}
    catch(error){
        if(providerOutage(error,true))throw unavailableError();
        throw error;
    }
    if(!tokens.id_token)throw new Error('No identity token');
    let ticket;
    try{ticket=await client.verifyIdToken({idToken:tokens.id_token,audience:clientId})}
    catch(error){
        // Certificate retrieval can also fail; never treat an invalid signature,
        // invalid audience or malformed token as a recoverable provider failure.
        if(providerOutage(error,false))throw unavailableError();
        throw error;
    }
    return ticket.getPayload();
}

export async function registerIdentity(app,db,env,limit,exchange=exchangeGoogle){
    const clientId=env.GLASS_GOOGLE_CLIENT_ID;
    const secret=env.GLASS_GOOGLE_CLIENT_SECRET;
    const enabled=env.GLASS_ORIGIN===ORIGIN&&clientIdValid(clientId)&&typeof secret==='string'&&secret.length>0;
    if(enabled)await db.run('CREATE TABLE IF NOT EXISTS google_identities (subject TEXT PRIMARY KEY, login TEXT NOT NULL UNIQUE REFERENCES users(login) ON DELETE CASCADE)');
    const flows=new Map(),recentPassword=new Map();let exchanges=0;
    function cleanup(now){for(const [token,flow] of flows)if(flow.expires<=now)flows.delete(token);for(const [key,until] of recentPassword)if(until<=now)recentPassword.delete(key)}
    function notePasswordSession(token){if(!enabled||!hexToken(token))return;const now=Date.now();cleanup(now);if(recentPassword.size>=1024)recentPassword.delete(recentPassword.keys().next().value);recentPassword.set(digest(token),now+REAUTH_MS);}
    function sessionKey(req){const token=req.get('Authorization')?.match(/^Bearer ([a-f0-9]{64})$/)?.[1];return token?digest(token):null}
    async function freshPasswordAccount(key){if(!key||(recentPassword.get(key)||0)<=Date.now())return null;return db.get('SELECT u.login,u.salt FROM sessions s JOIN users u ON u.login=s.login WHERE s.key=? AND s.expires>?',key,Date.now())}
    // Native calls only. No CORS, page-facing session or credential exchange.
    const nativeOnly=(req,res,next)=>req.get('Origin')?res.sendStatus(403):next();
    app.post('/api/identity/providers',limit(30),nativeOnly,parser,async(req,res)=>{
        let connected=false,link=false;
        if(enabled){
            const key=sessionKey(req);
            if(key){connected=!!await db.get('SELECT i.login FROM google_identities i JOIN users u ON u.login=i.login JOIN sessions s ON s.login=i.login WHERE s.key=? AND s.expires>?',key,Date.now());link=!connected&&!!await freshPasswordAccount(key);}
        }
        res.json({version:1,providers:{google:enabled?{status:'available',signIn:true,link,connected}:unavailable,yandex:unavailable,apple:unavailable}});
    });
    app.post('/api/identity/google/start',limit(20),nativeOnly,parser,async(req,res)=>{
        if(!enabled)return res.status(503).json({state:'setup_required'});
        const {mode,redirectUri,codeChallenge}=req.body||{};
        if(!['login','link'].includes(mode)||(mode==='login'&&req.get('Authorization'))||!redirectValid(redirectUri)||!challengeValid(codeChallenge))return res.sendStatus(400);
        const now=Date.now();cleanup(now);
        const key=mode==='link'?sessionKey(req):null,account=mode==='link'?await freshPasswordAccount(key):null;
        if(mode==='link'&&!account)return res.sendStatus(403);
        if(flows.size>=512)return res.sendStatus(429);
        const flowToken=random(),nonce=random();
        flows.set(digest(flowToken),{mode,key,account,redirectUri,codeChallenge,nonce,expires:now+FLOW_MS});
        res.json({state:'ready',flowToken,clientId,nonce});
    });
    app.post('/api/identity/google/finish',limit(20),nativeOnly,parser,async(req,res)=>{
        if(!enabled)return res.status(503).json({state:'setup_required'});
        const {flowToken,code,codeVerifier}=req.body||{};
        if(!hexToken(flowToken)||typeof code!=='string'||code.length<1||code.length>4096||!verifierValid(codeVerifier))return res.sendStatus(400);
        const key=digest(flowToken),flow=flows.get(key);
        if(!flow||flow.expires<=Date.now()){flows.delete(key);return res.status(410).json({state:'expired'})}
        if(flow.mode==='login'&&req.get('Authorization'))return res.sendStatus(400);
        if(flow.mode==='link'&&sessionKey(req)!==flow.key)return res.sendStatus(403);
        // Bind to the original native-generated challenge before consuming.
        if(sha256Challenge(codeVerifier)!==flow.codeChallenge)return res.sendStatus(401);
        if(exchanges>=8){res.set('Retry-After','5');return res.sendStatus(429)}
        flows.delete(key); // one-time before any provider or DB await
        let claims;
        ++exchanges;
        try{
            claims=await exchange({clientId,clientSecret:secret,redirectUri:flow.redirectUri,code,codeVerifier});
        }catch(error){
            if(error?.unavailable)return res.status(503).json({state:'provider_unavailable'});
            return res.status(401).json({state:'provider_rejected'});
        }finally{--exchanges}
        if(!claims||!['accounts.google.com','https://accounts.google.com'].includes(claims.iss)||
            claims.aud!==clientId||!Number.isSafeInteger(claims.exp)||claims.exp<=Math.floor(Date.now()/1000)||
            claims.nonce!==flow.nonce||typeof claims.sub!=='string'||claims.sub.length<1||claims.sub.length>255||
            flow.expires<=Date.now())return res.status(401).json({state:'provider_rejected'});
        if(flow.mode==='link'){
            const account=await freshPasswordAccount(flow.key);
            if(!account||account.login!==flow.account.login||account.salt!==flow.account.salt)return res.sendStatus(403);
            const linked=await db.run('INSERT INTO google_identities (subject,login) SELECT ?,u.login FROM users u JOIN sessions s ON s.login=u.login WHERE u.login=? AND u.salt=? AND s.key=? AND s.expires>? ON CONFLICT DO NOTHING',claims.sub,account.login,account.salt,flow.key,Date.now());
            if(!linked.changes)return res.status(409).json({state:'already_linked'});
            return res.json({state:'ready',provider:'google'});
        }
        const token=random();
        const login=await db.googleAccount(claims.sub,digest(token),Date.now()+SESSION_MS);
        if(typeof login!=='string'||!/^[a-z0-9._-]{3,32}$/.test(login))return res.sendStatus(502);
        res.json({state:'ready',provider:'google',login,token});
    });
    return {notePasswordSession};
}
