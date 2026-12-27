#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task SecurityAuditFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();window.securityErrors=[];addEventListener('error',e=>securityErrors.push(e.message));act('configPage','Сайты')");
        await AssertUI("Password settings available","!!document.querySelector('[data-act=passwordGenerate]')&&!!document.querySelector('[data-act=passwordAuditToggle]')&&!!document.querySelector('[data-act=passwordOpen]')");
        await AssertUI("Password generator starts with strong random sample","(()=>{let s=glassPasswordGenerate();return s.length===20&&/[A-Z]/.test(s)&&/[a-z]/.test(s)&&/[0-9]/.test(s)&&/[^A-Za-z0-9]/.test(s)})()");
        await AssertUI("Generator 64 characters and fresh randomness","(()=>{let arr=Array.from({length:64},()=>glassPasswordGenerate(64));return arr.every(x=>x.length===64)&&new Set(arr).size===64})()");
        await AssertUI("Invalid lengths rejected","[0,11,65,20.5,NaN].every(x=>{try{glassPasswordGenerate(x);return false}catch{return true}})");
        await Eval("document.querySelector('[data-act=passwordGenerate]').click()");
        await AssertUI("Generator dialog uses masked input","modal==='passwordGenerate'&&$('generatedSecret').type==='password'&&$('generatedSecret').value.length===20");
        await Eval("$('generatedLength').value='32';$('generatedLength').dispatchEvent(new Event('change'));");
        await AssertUI("Generator length select works","$('generatedSecret').value.length===32");
        await Eval("$('generatedReveal').click()");
        await AssertUI("Explicit reveal","$('generatedSecret').type==='text'");
        await Eval("window.oldGenerator=$('generatedSecret').value;$('generatedRefresh').click()");
        await AssertUI("Regeneration hides previous secret","$('generatedSecret').value!==oldGenerator&&$('generatedSecret').type==='password'");
        await Eval("delete window.oldGenerator;dismiss();");
        await AssertUI("Generator removed on dismiss","!$('generatedSecret')");
        await AssertUI("Plain domain no warning","glassDomainSafety('https://example.invalid')===null");
        await AssertUI("Uniform Cyrillic IDN advisory only","glassDomainSafety('https://пример.рф').level==='idn'");
        await AssertUI("Mixed Latin Cyrillic flagged","glassDomainSafety('https://аbc.invalid').level==='mixed'");
        await AssertUI("Mixed Greek Latin flagged","glassDomainSafety('https://αpp.invalid').level==='mixed'");
        await AssertUI("ASCII subdomain not false positive","glassDomainSafety('https://www.пример.рф').level==='idn'");
        await AssertUI("Invalid input no crash","glassDecodeIdn('xn--zzzzzzzzzzzzzzzzz')===''&&glassDomainSafety('invalid')===null");
        await Eval("act('home');$('protocol').title='Адрес HTTPS';glassPaintDomainSafety({uri:'https://аbc.invalid'})");
        await AssertUI("Mixed-domain indicator visible in trusted browser chrome","$('protocol').classList.contains('domainWarning')&&$('protocol').title.includes('xn--')");
        await Eval("glassPaintDomainSafety({home:true});");
        await AssertUI("Clears stale indicator","!$('protocol').classList.contains('domainWarning')");
        await Eval("act('configPage','Сайты');window.testAuditCtx={accounts:[{id:'A',origin:'https://one.invalid',login:'alpha',secret:'qwerty123456'},{id:'B',origin:'https://two.invalid',login:'beta',secret:'qwerty123456'},{id:'C',origin:'https://three.invalid',login:'delta',secret:'J8yFs@4kkZ7+upQdrG2'}],privateReady:true,passwords:true,historyCount:0};window.testAuditNetwork=0;window.testAuditVault=createGlassVault({read:()=>{testAuditNetwork++;throw Error('Network forbidden')},seal:()=>{testAuditNetwork++;throw Error('Network forbidden')},request:()=>{testAuditNetwork++;throw Error('Network forbidden')},say:()=>{},current:c=>c===testAuditCtx,refresh:()=>{}});window.testAuditRoot=document.createElement('div');testAuditRoot.innerHTML='<p id=\"cloudState\"></p>';$('sectionBody').append(testAuditRoot);pref.pc.passwordAudit=true;testAuditVault.render(testAuditRoot,testAuditCtx)");
        await AssertUI("Audit counts weak and reuse locally","$('passwordAuditSummary').textContent.includes('2 · повторяющихся записей 2')&&Array.from(document.querySelectorAll('.passwordFinding')).length===2");
        await AssertUI("No password in document text or network","!testAuditRoot.textContent.includes('qwerty123456')&&testAuditNetwork===0");
        await Eval("$('runPasswordAudit').click()");
        await AssertUI("Manual audit does not use network","testAuditNetwork===0&&document.querySelectorAll('.passwordFinding').length===2");
        await Eval("$('newCredential').click();$('credentialGenerate').click()");
        await AssertUI("Generate directly in credential form, no implicit save","document.querySelector('#credentialForm input[name=secret]').value.length===20&&testAuditNetwork===0&&testAuditCtx.accounts.length===3");
        await Eval("$('credentialCancel').click();testAuditRoot.remove();pref.pc.passwordAudit=false;testAuditRoot=document.createElement('div');testAuditRoot.innerHTML='<p id=\"cloudState\"></p>';$('sectionBody').append(testAuditRoot);testAuditVault.render(testAuditRoot,testAuditCtx)");
        await AssertUI("Audit disabled suppresses automatic findings","document.querySelectorAll('.passwordFinding').length===0&&$('passwordAuditSummary').textContent.includes('выключена')");
        await Eval("$('runPasswordAudit').click()");
        await AssertUI("Manual check still available on opt out","document.querySelectorAll('.passwordFinding').length===2&&testAuditNetwork===0");
        await Eval("testAuditRoot.remove();testAuditCtx.accounts=[];delete window.testAuditCtx;delete window.testAuditVault;delete window.testAuditRoot;");
        await AssertUI("No JavaScript errors","securityErrors.length===0");
        Log("SECURITY AUDIT PASS");Close();
    }
}
#endif
