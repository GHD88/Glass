import {createHash} from 'node:crypto';
import {readFile,mkdir,writeFile,copyFile} from 'node:fs/promises';
import {resolve,dirname,join} from 'node:path';
import {fileURLToPath,pathToFileURL} from 'node:url';

const defaultRoot=dirname(fileURLToPath(import.meta.url));
const installerName='Glass-1.0-Setup-x64.exe',manifestName='glass-update.json';
const versionPattern=/^\d+\.\d+\.\d+\.\d+$/;
const html=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const digest=b=>createHash('sha256').update(b).digest('hex');
const labelSize=b=>new Intl.NumberFormat('ru-RU',{minimumFractionDigits:1,maximumFractionDigits:1}).format(b/1_000_000)+' МБ';
const readJson=async p=>JSON.parse((await readFile(p,'utf8')).replace(/^\uFEFF/,''));
const must=(condition,message)=>{if(!condition)throw Error(message)};
const validText=(s,max)=>typeof s==='string'&&s.trim()===s&&s.length>0&&s.length<=max&&!/[\x00-\x1f]/.test(s);
export function releaseData(note,manifest,bytes){
 const rows=note?.releases;
 must(Array.isArray(rows)&&rows.length>0&&rows.length<=50,'Release history must contain 1–50 entries.');
 let seen=new Set(),lastStable=null;
 for(const row of rows){
   must(row&&(versionPattern.test(row.version)||/^Beta [1-9]\d*$/.test(row.version))&&!seen.has(row.version),'Release versions must be unique and valid.');
   must(validText(row.label,60)&&validText(row.title,100)&&validText(row.summary,500),'Invalid release note title, label or summary.');
   must(Array.isArray(row.highlights)&&row.highlights.length<=6&&row.highlights.every(h=>h&&validText(h.tag,30)&&validText(h.title,100)&&validText(h.text,350)),'Invalid release highlights.');
   if(versionPattern.test(row.version)){
     const a=row.version.split('.').map(Number);
     must(a.every(n=>Number.isSafeInteger(n)&&n<=65535),'Version is outside Windows file version range.');
     if(lastStable){const i=a.findIndex((n,j)=>n!==lastStable[j]);must(i>=0&&a[i]<lastStable[i],'Stable releases must be in decreasing version order.')}
     lastStable=a;
   }
   seen.add(row.version);
 }
 must(versionPattern.test(manifest?.version||'')&&manifest.version===rows[0].version,'Latest release notes version must match the packaged update manifest.');
 must(typeof manifest.signature==='string'&&/^[A-Za-z0-9+/]+={0,2}$/.test(manifest.signature)&&manifest.signature.length%4===0&&Buffer.from(manifest.signature,'base64').length>=128,'Packaged update manifest has no formatted signature.');
 must(Buffer.isBuffer(bytes)&&bytes.subarray(0,2).toString('ascii')==='MZ','Expected a Windows installer file.');
 must(Number.isSafeInteger(manifest.bytes)&&bytes.length===manifest.bytes,'Installer size differs from the update manifest.');
 must(/^[a-f0-9]{64}$/.test(manifest.sha256)&&digest(bytes)===manifest.sha256,'Installer SHA-256 differs from the update manifest.');
 return {latest:rows[0],history:rows.slice(1),hash:manifest.sha256,bytes:manifest.bytes};
}

export function renderPage(template,data){
 const {latest,history,hash,bytes}=data,ver=html(latest.version),size=html(labelSize(bytes));
 const notes=(latest.highlights.length?
   '<ul class="release-highlights">'+latest.highlights.map(x=>'<li><span>'+html(x.tag)+'</span><h3>'+html(x.title)+'</h3><p>'+html(x.text)+'</p></li>').join('')+'</ul>':'');
 const older=history.length?'<details class="release-archive"><summary class="release-archive-toggle"><span class="release-archive-copy"><span class="release-archive-show">Показать предыдущие выпуски</span><span class="release-archive-hide">Свернуть предыдущие выпуски</span><span class="release-archive-count">В архиве: '+history.length+'</span></span></summary><div class="release-archive-list">'+history.map(x=>
   '<details class="release-entry"><summary><span class="release-version">'+html(x.version)+'</span><span class="release-entry-name">'+html(x.title)+'</span></summary><p>'+html(x.summary)+'</p>'+(x.highlights.length?'<ul>'+x.highlights.map(h=>'<li><strong>'+html(h.title)+'.</strong> '+html(h.text)+'</li>').join('')+'</ul>':'')+'</details>'
 ).join('')+'</div></details>':'';
 const tokens={
  RELEASE_VERSION:ver,RELEASE_SIZE:size,RELEASE_HASH:html(hash),
  RELEASE_NOTES:'<section id="releases" class="wrap release-section" aria-labelledby="releases-heading"><div class="release-heading"><p class="overline">История версий</p><h2 id="releases-heading">Что нового</h2><p>Главные изменения, которые уже вошли в сборки Glass для Windows.</p></div><article class="release-featured"><div class="release-topline"><span class="release-status">'+html(latest.label)+'</span><span class="release-version">'+ver+'</span><span>Windows x64 · '+size+'</span></div><h3>'+html(latest.title)+'</h3><p class="release-summary">'+html(latest.summary)+'</p>'+notes+'<div class="release-checksum"><a href="SHA256.txt" download>Контрольная сумма установщика</a></div></article>'+older+'</section>'
 };
 const seen=new Set();
 const result=template.replace(/@@([A-Z_]+)@@/g,(_,name)=>{must(Object.hasOwn(tokens,name),'Unknown release template token: '+name);seen.add(name);return tokens[name]});
 for(const name of Object.keys(tokens))must(seen.has(name),'Missing release template token: '+name);
 return result;
}

export async function build({root=defaultRoot,input=join(root,'dist'),output=join(root,'dist'),check=false}={}){
 const [notes,manifest,installer,template]=await Promise.all([readJson(join(root,'changelog.json')),readJson(join(input,manifestName)),readFile(join(input,installerName)),readFile(join(root,'index.template.html'),'utf8')]);
 const data=releaseData(notes,manifest,installer);
 const page=renderPage(template,data);
 const checksum=data.hash+'  '+installerName+'\n';
 if(check){
   must(await readFile(join(output,'index.html'),'utf8')===page,'Generated index.html is stale; run the site release build.');
   must(await readFile(join(output,'SHA256.txt'),'utf8')===checksum,'Published checksum file is stale; run the site release build.');
   if(resolve(input)!==resolve(output)){
     must(Buffer.compare(await readFile(join(output,installerName)),installer)===0,'Staged installer bytes differ.');
     must(Buffer.compare(await readFile(join(output,manifestName)),await readFile(join(input,manifestName)))===0,'Staged update manifest differs.');
   }
 }else{
   await mkdir(output,{recursive:true});
   if(resolve(input)!==resolve(output)){
     await copyFile(join(input,installerName),join(output,installerName));
     await copyFile(join(input,manifestName),join(output,manifestName));
   }
   await writeFile(join(output,'index.html'),page,'utf8');
   await writeFile(join(output,'SHA256.txt'),checksum,'utf8');
 }
 return {version:data.latest.version,bytes:data.bytes,sha256:data.hash,signatureVerified:false};
}

if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
 try{
   let args=process.argv.slice(2), opts={};
   if(args[0]==='--check'){opts.check=true;args=args.slice(1)}
   must(args.length<=2,'Usage: node build.mjs [--check] [artifact-directory [output-directory]]');
   if(args[0])opts.input=resolve(args[0]);
   if(args[1])opts.output=resolve(args[1]);
   const r=await build(opts);
   console.log('Glass '+r.version+' | '+r.bytes+' bytes | '+r.sha256);
   console.log('Notes, artifact size and SHA-256 match. Validate update signature separately via the existing browser release verifier.');
 }catch(e){console.error(e.message);process.exitCode=1}
}
