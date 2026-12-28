import {createHash} from 'node:crypto';
import {isIP} from 'node:net';

// Only explicitly enumerated reverse-proxy addresses/netblocks are trusted.
// Hop counts alone trust the requester when the application port is reachable.
export function configureProxy(app,value){
 if(value===undefined||value===''){app.set('trust proxy',false);return;}
 const entries=value.split(',').map(x=>x.trim());
 if(entries.length>16||entries.some(x=>{
   const [ip,bits,...rest]=x.split('/');
   const family=isIP(ip);
   return !family||rest.length||(bits!==undefined&&(!/^\d{1,3}$/.test(bits)||Number(bits)<(family===4?8:16)||Number(bits)>(family===4?32:128)));
 }))throw Error('GLASS_TRUSTED_PROXIES must list explicit IP/CIDR addresses');
 app.set('trust proxy',entries);
}
export const digest=value=>createHash('sha256').update(value).digest('hex');
export function bearerKey(req){
 const token=req.get('Authorization')?.match(/^Bearer ([a-f0-9]{64})$/)?.[1];
 return token?digest(token):null;
}
export async function activeSession(db,key){
 if(!key)return null;
 return db.get('SELECT s.login FROM sessions s JOIN users u ON u.login=s.login WHERE s.key=? AND s.expires>?',key,Date.now());
}
// Password derivation can take a second, during which an administrator
// could delete/recreate the account. Never issue its session to another salt.
export async function issuePasswordSession(db,key,login,salt,expires){
 const issued=await db.run('INSERT INTO sessions (key,login,expires) SELECT ?,u.login,? FROM users u WHERE u.login=? AND u.salt=?',key,expires,login,salt);
 return Number(issued.changes)===1;
}
export function requireSession(db){
 return async(req,res,next)=>{
  const key=bearerKey(req),user=await activeSession(db,key);
  if(!user)return res.sendStatus(401);
  req.glassSession={key,login:user.login};next();
 };
}
// Admission before large body parsing; release on both completion and abort.
export function concurrent(max){
 let count=0;
 return (req,res,next)=>{
  if(count>=max){res.set('Retry-After','5');return res.sendStatus(429)}
  ++count;
  const lease={active:false,done:false,released:false,release(){
   if(this.released||this.active||!this.done)return;
   this.released=true;--count;res.off('close',end);res.off('finish',end);
  }};
  const end=()=>{lease.done=true;lease.release()};
  res.locals.glassLease=lease;
  res.once('close',end);res.once('finish',end);next();
 };
}
// A disconnected client must not free a slot while Sharp, SQL, provider
// verification or release assembly is still running.
export function protectedWork(handler){
 return async(req,res,next)=>{
  const lease=res.locals.glassLease;
  if(!lease||lease.released||res.destroyed)return;
  lease.active=true;
  try{return await handler(req,res,next)}finally{lease.active=false;lease.release()}
 };
}
export function rejectCompression(req,res,next){
 const encoding=req.get('Content-Encoding');
 if(encoding&&encoding.toLowerCase()!=='identity')return res.sendStatus(415);
 next();
}
export const VAULT_LIMIT={bytes:128*1024*1024,items:128};
export function quotaAllows({total,items,oldSize,newSize,maxBytes=VAULT_LIMIT.bytes,maxItems=VAULT_LIMIT.items}){
 // Legacy over-quota accounts can still pull and replace any blob without
 // increasing usage. New writes cannot grow past the per-account boundary.
 const previous=oldSize===null?0:oldSize;
 return (oldSize!==null||items<maxItems)&&(total-previous+newSize<=maxBytes||oldSize!==null&&newSize<=previous);
}
