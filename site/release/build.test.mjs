import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {mkdtemp,readFile,writeFile,mkdir,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {build,releaseData,renderPage} from './build.mjs';

const exe=Buffer.from('MZ synthetic test fixture; never runnable');
const sha256=createHash('sha256').update(exe).digest('hex');
const row=(version,title='Current')=>({version,label:'Public',title,summary:'Notes',highlights:[{tag:'Tabs',title:'New',text:'Faster'}]});
const note={releases:[row('1.0.0.11'),row('1.0.0.10'),row('Beta 7')]};
const manifest={version:'1.0.0.11',bytes:exe.length,sha256,signature:Buffer.alloc(256,42).toString('base64')};
const tpl='<html><a href="#releases">@@RELEASE_VERSION@@</a>@@RELEASE_NOTES@@<p>@@RELEASE_SIZE@@</p><code>@@RELEASE_HASH@@</code></html>';

test('matching version and installer render useful HTML with JavaScript off',()=>{
 const html=renderPage(tpl,releaseData(note,manifest,exe));
 assert.match(html,/id="releases"/);
 assert.match(html,/<details class="release-archive"><summary class="release-archive-toggle">/);
 assert.match(html,/<span class="release-archive-count">В архиве: 2<\/span>/);
 assert.match(html,/<details class="release-entry">/);
 assert.doesNotMatch(html,/<details[^>]*\sopen(?:[\s=>])/);
 assert.equal((html.match(/<details class="release-entry">/g)||[]).length,2);
 assert.match(html,/<h2 id="releases-heading">/);
 assert.match(html,/1\.0\.0\.11/);
 assert.match(html,/1\.0\.0\.10/);
 assert.match(html,/Beta 7/);
 assert.doesNotMatch(html,/<script|@@/);
});
test('single release omits the archive button',()=>{
 const result=renderPage(tpl,releaseData({releases:[note.releases[0]]},manifest,exe));
 assert.doesNotMatch(result,/release-archive|release-entry/);
});
test('unsigned manifest shape and mismatched version, size and digest fail closed',()=>{
 assert.throws(()=>releaseData(note,{...manifest,version:'1.0.0.12'},exe),/version/);
 assert.throws(()=>releaseData(note,{...manifest,signature:''},exe),/signature/);
 assert.throws(()=>releaseData(note,{...manifest,bytes:exe.length+1},exe),/size/);
 const changed=Buffer.from(exe);changed[3]^=1;
 assert.throws(()=>releaseData(note,manifest,changed),/SHA-256/);
 assert.throws(()=>releaseData({releases:[row('1.0.0.11'),row('1.0.0.12')]},manifest,exe),/decreasing/);
 assert.throws(()=>releaseData({releases:[row('1.0.0.11'),row('1.0.0.11')]},manifest,exe),/unique/);
});
test('release notes are escaped, never executable markup',()=>{
 const html=renderPage(tpl,releaseData({releases:[row('1.0.0.11','<img src=x onerror=alert(1)>')]},manifest,exe));
 assert.doesNotMatch(html,/<img/);
 assert.match(html,/&lt;img/);
});
test('fixture stages installer + manifest + HTML + checksum and rejects stale output',async()=>{
 const root=await mkdtemp(join(tmpdir(),'glass-site-test-'));
 try{
   const input=join(root,'artifacts'),output=join(root,'staging');
   await mkdir(input);await writeFile(join(root,'changelog.json'),JSON.stringify(note));await writeFile(join(root,'index.template.html'),tpl);
   await writeFile(join(input,'Glass-1.0-Setup-x64.exe'),exe);await writeFile(join(input,'glass-update.json'),JSON.stringify(manifest));
   const opt={root,input,output};
   await build(opt);
   assert.deepEqual(await readFile(join(output,'Glass-1.0-Setup-x64.exe')),exe);
   assert.equal(await readFile(join(output,'SHA256.txt'),'utf8'),sha256+'  Glass-1.0-Setup-x64.exe\n');
   await build({...opt,check:true});
   const old=await readFile(join(output,'index.html'),'utf8');
   await writeFile(join(input,'glass-update.json'),JSON.stringify({...manifest,version:'1.0.0.12'}));
   await assert.rejects(build(opt),/version/);
   assert.equal(await readFile(join(output,'index.html'),'utf8'),old);
   await writeFile(join(input,'glass-update.json'),JSON.stringify(manifest));
   await writeFile(join(output,'index.html'),'stale');
   await assert.rejects(build({...opt,check:true}),/stale/);
 }finally{await rm(root,{recursive:true,force:true})}
});
