#if TEST
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Forms;
sealed partial class Glass{
    async Task WaitProfileFixture(Func<bool> condition){
        for(int i=0;i<150;i++){if(condition())return;await Task.Delay(120);}
        if(!condition())throw new TimeoutException("Profile fixture state");
    }
    async Task ProfileSecurityFixture(bool reopened){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        profileFixturePin="58392047";cardFixtureMode=true;
        if(reopened){
            Check("Startup native gate authorized current protected generation",File.Exists(ProfileGatePath)&&profileApprovedGeneration==ReadProfileGate().Generation&&!profileBlocked&&ui!=null);
            Check("DPAPI local card wallet reopens without cloud",ReadLocalCards().Count==1&&ReadLocalCards()[0].Number.EndsWith("1111"));
            ProfileLockCommand("profileLockDisable");
            Check("PIN explicitly disabled only after native reauthentication",!File.Exists(ProfileGatePath)&&profileApprovedGeneration=="");
            Log("PROFILE SECURITY REOPEN PASS");Close();return;
        }
        await Eval("dismiss();window.profileQaErrors=[];addEventListener('error',e=>profileQaErrors.push(e.message));act('configPage','Сайты')");
        await AssertUI("Profile lock and cards settings present","!!document.querySelector('[data-act=profileLockEnable]')&&!!document.querySelector('[data-act=cardsManage]')");
        Check("No profile lock by default",!File.Exists(ProfileGatePath));
        await AssertUI("Optional at startup", "document.querySelector('[data-act=profileLockEnable]').textContent.includes('Выключен')&&!document.querySelector('[data-act=profileLockNow]')");
        await Eval("window.vaultUnlocked=false;glassAuthorizeVaultEdit(()=>window.vaultUnlocked=true)");
        for(int i=0;i<50&&await Eval("vaultUnlocked")!="true";i++)await Task.Delay(50);
        await AssertUI("Password editing without opt-in does not require setting up a PIN","vaultUnlocked");
        Check("Reject obvious PINs",!ValidProfilePin("12345678")&&!ValidProfilePin("00000000")&&!ValidProfilePin("123456")&&ValidProfilePin(profileFixturePin));
        await Eval("document.querySelector('[data-act=profileLockEnable]').click()");
        await WaitProfileFixture(()=>File.Exists(ProfileGatePath)&&profileApprovedGeneration!="");
        var gate=ReadProfileGate();
        Check("Protected verifier persisted; no plaintext PIN",gate!=null&&gate.Generation==profileApprovedGeneration&&!Encoding.UTF8.GetString(File.ReadAllBytes(ProfileGatePath)).Contains(profileFixturePin));
        await AssertUI("Settings show explicit lock and disable","!!document.querySelector('[data-act=profileLockNow]')&&!!document.querySelector('[data-act=profileLockDisable]')");
        var bad=VerifyProfilePin("29048163");Check("Wrong PIN rejected and rate limit persisted",!bad.Success&&ReadProfileGate().Attempts==1&&ReadProfileGate().RetryTicks>DateTime.UtcNow.Ticks);
        Check("Backoff blocks immediate correct retry",!VerifyProfilePin(profileFixturePin).Success);
        await Task.Delay(1300);
        var right=VerifyProfilePin(profileFixturePin);Check("Correct PIN succeeds and clears failed attempts",right.Success&&ReadProfileGate().Attempts==0);
        ProfileLockCommand("profileLockNow");
        Check("Native lock covered surface and required PIN",profileFixtureBlockedObserved&&!profileBlocked&&surface.Visible&&profileApprovedGeneration==ReadProfileGate().Generation&&profileApprovedGeneration!=gate.Generation);
        await AssertUI("Shell returns after native unlock","active()?.config&&section==='Сайты'");
        await Eval("window.vaultAuthResult=null;chrome.webview.addEventListener('message',e=>{if(e.data.message==='vaultEditAuthorized')vaultAuthResult=e.data.args});host('vaultEditAuthorize',{ticket:703})");
        await WaitBackground("vaultAuthResult?.ticket===703&&vaultAuthResult.ok===true");
        await AssertUI("Native reauth grants only opaque vault edit ticket","Object.keys(vaultAuthResult).sort().join(',')==='ok,ticket'");
        Check("Reject invalid card numbers",!ValidCardNumber("4111111111111112")&&!ValidCardNumber("0000000000000000")&&ValidCardNumber("4111111111111111"));
        await Eval("document.querySelector('[data-act=cardsManage]').click()");
        await WaitProfileFixture(()=>File.Exists(LocalCardPath)&&ReadLocalCards().Count==1);
        Check("Native card entry stored masked selection and protected record",ReadLocalCards().Count==1&&ReadLocalCards()[0].ToString().Contains("1111")&&!ReadLocalCards()[0].ToString().Contains("4111111111111111")&&!Encoding.UTF8.GetString(File.ReadAllBytes(LocalCardPath)).Contains("4111111111111111"));
        Check("No CVV property on card data",typeof(LocalCard).GetProperties().All(x=>x.Name!="Cvv"&&x.Name!="CVV"));
        string html="<title>Isolated Card Form</title><form action='/success' id='form'><input autocomplete='cc-number' id='num' type='text'><input autocomplete='cc-name' id='holder'><input autocomplete='cc-exp-month' id='month'><input autocomplete='cc-exp-year' id='year'><input autocomplete='cc-csc' id='csc'><button>Submit</button></form><script>window.sent=0;document.getElementById('form').addEventListener('submit',e=>{sent++;e.preventDefault()})</script>";
        File.WriteAllText(Path.Combine(DeviceRoot,"card-fixture.html"),html);
        await Eval("createNewTab(true,'https://sample.invalid/card-fixture.html')");
        await WaitBackground("active()?.uri==='https://sample.invalid/card-fixture.html'&&!active().isLoading");
        int id=json.Deserialize<int>(await Eval("activeTabId"));Page p;
        Check("Local synthetic HTTPS page loaded",pages.TryGetValue(id,out p)&&p.loaded&&p.view.Visible);
        var core=p.view.CoreWebView2;
        await Eval("act('access')");
        await AssertUI("Explicit card fill command in site permissions","!!document.querySelector('[data-act=cardsFill]')");
        await Eval("document.querySelector('[data-act=cardsFill]').click()");
        for(int i=0;i<120;i++){if(await core.ExecuteScriptAsync("document.getElementById('num').value.length===16")=="true")break;await Task.Delay(170);}
        Check("Actual native selection fills number and holder with no CVV or submit",await core.ExecuteScriptAsync("document.getElementById('num').value==='4111111111111111'&&document.getElementById('holder').value==='SYNTHETIC TEST'&&document.getElementById('csc').value===''&&sent===0")=="true");
        string v=json.Serialize(new{origin="https://sample.invalid",href="https://sample.invalid/card-fixture.html",number="4111111111111111",holder="TEST",month=12,year=DateTime.UtcNow.Year+1});
        Check("Nonempty fields not overwritten",await core.ExecuteScriptAsync(LocalCardFillScript+"("+v+")")=="\"fields\"");
        await core.ExecuteScriptAsync("for(const e of document.querySelectorAll('input'))e.value='';document.getElementById('form').action='https://other.invalid/'");
        Check("External form action rejected",await core.ExecuteScriptAsync(LocalCardFillScript+"("+v+")")=="\"origin\"");
        await core.ExecuteScriptAsync("document.getElementById('form').action='/success';document.getElementById('num').style.display='none'");
        Check("Hidden card field rejected",await core.ExecuteScriptAsync(LocalCardFillScript+"("+v+")")=="\"fields\"");
        Check("Rejected fills do not submit or insert",await core.ExecuteScriptAsync("document.getElementById('num').value===''&&document.getElementById('csc').value===''&&sent===0")=="true");
        await AssertUI("No JavaScript errors","profileQaErrors.length===0");
        Log("PROFILE SECURITY PASS");Close();
    }
}
#endif
