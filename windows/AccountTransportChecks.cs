#if TEST
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
sealed partial class Glass {
    // Read-only provider discovery on a disposable profile. No login or account creation.
    async Task AccountLiveFixture(){
        Check("Disposable profile",DeviceRoot==System.IO.Path.Combine(Root,"testing")&&accountToken==null);
        await Eval("dismiss();accountPanel(false)");
        for(int i=0;i<220&&await Eval("glassIdentityCache!==null")!="true";i++)await Task.Delay(100);
        Log("Providers "+await Eval("[glassIdentityCache?.status,glassIdentityCache?.network]"));
        await AssertUI("Real provider discovery","glassIdentityCache.status===200&&!!glassIdentityCache.providers.google&&!!$('glassIdentityOptions')");
        await Eval("$('glassIdentityOptions').lastElementChild.click()");
        for(int i=0;i<220&&await Eval("glassIdentityRequest===null")!="true";i++)await Task.Delay(100);
        await AssertUI("Manual connectivity check","$('glassIdentityStatus').textContent.includes('доступен')&&!glassLogin");
        await WindowPreview("CheckServer");
        Log("ACCOUNT LIVE PASS");Close();
    }
    sealed class SampleService : HttpMessageHandler {
        public int calls;
        public int initial;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            if(req.RequestUri.Host!="sample.invalid"||req.Headers.ExpectContinue==true)throw new InvalidOperationException();
            if(++calls==1&&initial==0)throw new HttpRequestException("reset",new WebException("test",WebExceptionStatus.ConnectionClosed));
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)(calls==1?initial:200)));
        }
    }
    async Task LocalAccountSecurityFixture(){
        Check("Disposable profile",DeviceRoot==System.IO.Path.Combine(Root,"testing")&&accountToken==null);
        Check("Fixed account origin",ValidAccountOrigin(PublicAccountOrigin)&&!ValidAccountOrigin(PublicAccountOrigin+"/api")&&!ValidAccountOrigin("https://example.invalid")&&!ValidAccountOrigin("http://glass-browser.host67.com"));
        Check("Strict account identity",ValidAccountLogin("fixture-account")&&!ValidAccountLogin("fixture:other")&&!ValidAccountLogin("A")&&PasskeyToken(new string('t',64))&&!PasskeyToken("bad"));
        byte[] key=new byte[32];for(int i=0;i<key.Length;i++)key[i]=(byte)(i+17);
        string raw=Convert.ToBase64String(key),token=new string('t',64);
        accountToken=token;sessionLogin="fixture-account";sessionOrigin="http://127.0.0.1:8461";
        SaveAccount(new System.Collections.Generic.Dictionary<string,object>{{"login","other-account"},{"server",sessionOrigin},{"key",raw}});
        Check("Wrong login cannot remember vault key",!System.IO.File.Exists(AccountPath));
        SaveAccount(new System.Collections.Generic.Dictionary<string,object>{{"login",sessionLogin},{"server","https://example.invalid"},{"key",raw}});
        Check("Wrong origin cannot remember vault key",!System.IO.File.Exists(AccountPath));
        SaveAccount(new System.Collections.Generic.Dictionary<string,object>{{"login",sessionLogin},{"server",sessionOrigin},{"key",raw}});
        var cipher=System.IO.File.ReadAllBytes(AccountPath);
        Check("DPAPI record does not expose token or key",!System.Text.Encoding.UTF8.GetString(cipher).Contains(token)&&!System.Text.Encoding.UTF8.GetString(cipher).Contains(raw));
        var clear=ReadLocalProtected(AccountPath,null,65536);
        try{
            var saved=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(System.Text.Encoding.UTF8.GetString(clear));
            Check("DPAPI identity and key round trip",PasskeyValue(saved,"login")==sessionLogin&&PasskeyValue(saved,"token")==token&&PasskeyValue(saved,"key")==raw);
        }finally{Array.Clear(clear,0,clear.Length);}
        int epoch=accountEpoch;ForgetAccount();
        Check("Logout invalidates epoch and deletes saved session",accountToken==null&&accountEpoch!=epoch&&!System.IO.File.Exists(AccountPath)&&System.IO.File.Exists(AccountForgottenPath)&&!AccountCurrent(epoch));
        // Simulate a deletion failure leaving a prior encrypted record. Never
        // open a network session: restore must see the marker and return first.
        System.IO.File.WriteAllBytes(AccountPath,cipher);
        RestoreAccount();
        Check("Signed-out marker blocks restoration of a leftover protected record",accountToken==null&&System.IO.File.Exists(AccountPath));
        WriteProtectedAccount(new{login="fixture-account",server="http://127.0.0.1:8461",token,key=raw});
        Check("Explicit new save clears logout marker",!System.IO.File.Exists(AccountForgottenPath)&&System.IO.File.Exists(AccountPath));
        ForgetAccount();Array.Clear(cipher,0,cipher.Length);Array.Clear(key,0,key.Length);
        // Import boundary on a dedicated synthetic directory, not browser profiles.
        string importRoot=System.IO.Path.Combine(DeviceRoot,"account-import-fixture");
        string profile=System.IO.Path.Combine(importRoot,"Default");
        System.IO.Directory.CreateDirectory(profile);
        string sample=System.IO.Path.Combine(profile,"Bookmarks");
        System.IO.File.WriteAllText(sample,"synthetic");
        Check("Ordinary bounded import document",ReadMigrationText(importRoot,sample,20)=="synthetic");
        bool outside=false,tooLarge=false,wrongType=false;
        try{MigrationPath(importRoot,System.IO.Path.Combine(importRoot,"..","account.location"),false);}catch(System.IO.IOException){outside=true;}
        try{ReadMigrationText(importRoot,sample,2);}catch(System.IO.IOException){tooLarge=true;}
        try{MigrationPath(importRoot,profile,false);}catch(System.IO.IOException){wrongType=true;}
        Check("Import outside root, over-limit, wrong type rejected",outside&&tooLarge&&wrongType);
        // Exercise the real native saved-login entry point against a disposable
        // HTTPS mapped fixture. No server, personal credential or actual account.
        string html="<title>Isolated Login Form</title><form action='/success'><input id='u' autocomplete='username'><input id='p' type='password' autocomplete='current-password'><button>Submit</button></form><script>window.sent=0;document.querySelector('form').addEventListener('submit',e=>{sent++;e.preventDefault()})</script>";
        System.IO.File.WriteAllText(System.IO.Path.Combine(DeviceRoot,"account-fill-fixture.html"),html);
        await Eval("dismiss();createNewTab(true,'https://sample.invalid/account-fill-fixture.html')");
        await WaitBackground("active()?.uri==='https://sample.invalid/account-fill-fixture.html'&&!active().isLoading");
        Page page=null;int id=json.Deserialize<int>(await Eval("activeTabId"));
        // Model navigation can settle before the native WebView controller is
        // initialized and laid out. Wait for the real mapped document.
        for(int i=0;i<100;i++){
            if(pages.TryGetValue(id,out page)&&page.loaded&&page.view.Visible&&page.view.CoreWebView2!=null&&page.view.CoreWebView2.Source=="https://sample.invalid/account-fill-fixture.html")break;
            await Task.Delay(100);
        }
        Check("Synthetic login page is native and visible",page!=null&&page.loaded&&page.view.Visible&&page.view.CoreWebView2!=null&&page.view.CoreWebView2.Source=="https://sample.invalid/account-fill-fixture.html");
        var core=page.view.CoreWebView2;
        accountToken=token;sessionOrigin="http://127.0.0.1:8461";sessionLogin="fixture-account";
        var args=new System.Collections.Generic.Dictionary<string,object>{{"origin","https://sample.invalid"},{"login","fixture-user"},{"secret","fixture-only-secret"}};
        FillSavedLogin(page,args);
        for(int i=0;i<40&&await core.ExecuteScriptAsync("document.getElementById('p').value==='fixture-only-secret'")!="true";i++)await Task.Delay(50);
        Check("Real native fill populates one login and password without submit",await core.ExecuteScriptAsync("u.value==='fixture-user'&&p.value==='fixture-only-secret'&&sent===0")=="true");
        await core.ExecuteScriptAsync("u.value='another-user';p.value='';");FillSavedLogin(page,args);await Task.Delay(300);
        Check("Different nonempty username not overwritten",await core.ExecuteScriptAsync("u.value==='another-user'&&p.value===''&&sent===0")=="true");
        await core.ExecuteScriptAsync("u.value='fixture-user';p.value='already-filled';");FillSavedLogin(page,args);await Task.Delay(300);
        Check("Nonempty password not overwritten",await core.ExecuteScriptAsync("p.value==='already-filled'&&sent===0")=="true");
        await core.ExecuteScriptAsync("u.value='';p.value='';p.autocomplete='section-login new-password';");FillSavedLogin(page,args);await Task.Delay(300);
        Check("New-password field rejected",await core.ExecuteScriptAsync("u.value===''&&p.value===''&&sent===0")=="true");
        await core.ExecuteScriptAsync("p.autocomplete='current-password';document.querySelector('form').action='https://other.invalid/'");FillSavedLogin(page,args);await Task.Delay(300);
        Check("Cross-origin form action rejected",await core.ExecuteScriptAsync("u.value===''&&p.value===''&&sent===0")=="true");
        ForgetAccount();
    }
    async Task AccountTransportFixture(){
        foreach(bool safe in new[]{true,false})foreach(int code in new[]{502,503,504,401,409,429,0}){
            var service=new SampleService{initial=code};
            int expected=safe&&(AccountTransient(code)||code==0)?200:code;
            using(var client=new HttpClient(service)){
                try{
                    using(var result=await PostAccountJson(client,new Uri("https://sample.invalid/api/account"),"{}",safe,null,CancellationToken.None)){
                        Check("Response "+code+" safe="+safe,(int)result.StatusCode==expected&&service.calls==(expected==200?2:1));
                    }
                }catch(HttpRequestException e){Check("No duplicate registration",!safe&&code==0&&service.calls==1&&NetworkFailureCode(e)=="reset");}
            }
        }
        await LocalAccountSecurityFixture();
        await AssertUI("Name resolution and reset are distinct","glassConnectionError({network:'reset'})!==glassConnectionError({network:'dns'})");
        Log("ACCOUNT TRANSPORT PASS");Close();
    }
}
#endif
