// Two isolated browsers, real server, disposable DB. The only substitute is the native HTTPS / secure-storage bridge.
const {chromium,webkit}=require('playwright-core')
const {spawn}=require('node:child_process'),path=require('node:path'),{pathToFileURL}=require('node:url')
const assert=require('node:assert/strict')
const port=process.env.QA_WEBKIT?'28417':'28416'
const host='http://127.0.0.1:'+port
const root=path.resolve(__dirname,'..')
const env={...process.env}
for(const k of Object.keys(env))if(/^(DATABASE|GLASS|SMTP|HOST67|GOOGLE)/.test(k))delete env[k]
const srv=spawn(process.execPath,[path.join(root,'service/server.mjs')],{env:{...env,PORT:port,GLASS_DB:':memory:'},stdio:['ignore','pipe','inherit']})
const boot=new Promise((ok,no)=>{srv.stdout.on('data',v=>{if(v.toString().includes('service ready'))ok()});srv.on('exit',()=>no(Error('server stopped')))})
const errors=[]
async function device(browser){
 let stored={}
 const p=await browser.newPage({viewport:{width:390,height:844},hasTouch:true,isMobile:true})
 p.on('pageerror',e=>{errors.push(e.message);console.error(e.message)})
 await p.exposeFunction('bridge',async({action,ticket,token,body,session})=>{
    if(action==='restore')return {data:stored,status:200,ticket}
    if(action==='remember'){stored=session;return {status:200,ticket}}
    if(action==='forget'){stored={};return {status:200,ticket}}
    const endpoint=['register','login','logout'].includes(action)?'account':'sync'
    const res=await fetch(host+'/api/'+endpoint,{method:'POST',headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:JSON.stringify({...body,action})})
    return {ticket,status:res.status,data:res.ok?await res.json():{}}
 })
 await p.addInitScript(()=>{window.GlassAndroid={postMessage:s=>{
    const packet=JSON.parse(s)
    if(packet.message==='account')window.bridge(packet.args).then(args=>window.receive({message:'accountResult',args}))
 }}})
 await p.goto(pathToFileURL(path.join(root,'mobile/index.html')).href)
 return p
}
const act=(p,a)=>p.locator('[data-do="'+a+'"]:visible').first().click({timeout:6000})
const waitSync=async p=>{
 await p.waitForFunction(()=>document.querySelector('#cloudState')?.textContent.includes('Обновлено в'),null,{timeout:35000}).catch(async e=>{console.error(await p.evaluate(()=>[$('cloudState')?.textContent,sheet,!!crypto.subtle,!!crypto.randomUUID]));throw e})
}
async function account(p,register){
 if(!await p.locator('[data-do=account]:visible').count())await act(p,'menu')
 await act(p,'account')
 if(register)await act(p,'register')
 await p.fill('[name=username]','mobile_test')
 await p.fill('[name=password]','Example testing device only 432')
 await p.click('#cloudLogin .primary')
 await waitSync(p)
}
;(async()=>{
 let browser
 try{
    await boot
    browser=process.env.QA_WEBKIT?await webkit.launch():await chromium.launch({channel:'chrome'})
    const phone=await device(browser),tablet=await device(browser)
    await phone.evaluate(async()=>{
       room().quick.push({uri:'https://example.org/',title:'Тест'})
       room().groups.push({title:'Чтение',links:[...room().quick]})
       state.theme='Emerald';save()
       await write('favorites',s=>s.put(room().quick[0]))
       await write('history',s=>{for(let i=0;i<1007;i++)s.add({uri:'https://example.org/'+i,title:'Тест',timestamp:new Date(Date.now()-i*500000)})})
       navigate('https://example.org/')
    })
    await account(phone,true)
    await act(phone,'credentials');await act(phone,'password')
    await phone.fill('#credentialForm [name=site]','https://example.org')
    await phone.fill('#credentialForm [name=login]','fixture')
    await phone.fill('#credentialForm [name=secret]','Secret for this test 9348')
    await phone.click('#credentialForm .primary')
    await phone.waitForSelector('[data-do=password][data-id="0"]',{timeout:8000})
    await account(tablet,false)
    const result=await tablet.evaluate(async()=>{const db=await database;return [state.theme,room().quick.length,room().groups[0]?.title,...await Promise.all(['history','favorites'].map(k=>new Promise(ok=>{const r=db.transaction(k).objectStore(k).count();r.onsuccess=()=>ok(r.result)})))]})
    assert.deepEqual(result,['Emerald',1,'Чтение',1007,1])
    await tablet.screenshot({path:'account-'+port+'.png'})
    await act(tablet,'peers');assert(await tablet.locator('[data-do=peer]').count()>0)
    await act(tablet,'close');await act(tablet,'account');await act(tablet,'credentials')
    await tablet.locator('[data-do=password][data-id="0"]').click()
    assert.equal(await tablet.inputValue('[name=secret]'),'Secret for this test 9348')
    assert(!await tablet.evaluate(()=>/Secret for this test|Example testing device/.test(JSON.stringify(localStorage))))
    await tablet.reload()
    await tablet.waitForFunction(()=>cloud.loginName()==='mobile_test')
    await act(tablet,'account');await waitSync(tablet)
    await act(tablet,'signOut');await act(tablet,'confirmLeave')
    await tablet.waitForSelector('#cloudLogin');await tablet.reload()
    await tablet.waitForTimeout(500)
    assert.equal(await tablet.evaluate(()=>cloud.loginName()),'')
    assert.deepEqual(errors,[])
    console.log('PASS account, 1007 visits, bookmark, groups, theme, remote tab, password, restore and logout')
 }finally{if(browser)await browser.close();srv.kill()}
})().catch(err=>{console.error(err.stack);process.exitCode=1})

