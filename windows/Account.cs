using System;
using System.Net.Http;
using System.Text;
using System.Security.Cryptography;
using System.IO;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    const string PublicAccountOrigin="https://glass-browser.host67.com";
    // Explicit user action only. Never read a form value or submit a form.
    async void FillSavedLogin(Page page,Args args){
        try{
            if(Frame.profileBlocked||incognito||!ModeActive||string.IsNullOrEmpty(accountToken)||page.view.IsDisposed||!page.view.Visible||!layout.ContainsKey(page.id))return;
            var core=page.view.CoreWebView2;
            var address=new Uri(core.Source);
            var origin=Convert.ToString(args["origin"]);
            if(address.Scheme!="https"||!String.Equals(address.GetLeftPart(UriPartial.Authority),origin,StringComparison.OrdinalIgnoreCase))return;
            var navigation=page.navigation;string href=core.Source;
            if(File.Exists(ProfileGatePath)&&!ReauthenticateProfile("GLASS — подтвердить заполнение пароля"))return;
            Page current;if(!pages.TryGetValue(page.id,out current)||current!=page||page.navigation!=navigation||page.view.IsDisposed||!page.view.Visible||!layout.ContainsKey(page.id)||core.Source!=href||Frame.profileBlocked)return;
            var values=json.Serialize(new{origin,login=(string)args["login"],secret=(string)args["secret"]});
            string result=await core.ExecuteScriptAsync(@"(v=>{
                if(window!==top||!isSecureContext||location.origin!==v.origin)return false;
                const usable=e=>!e.disabled&&!e.readOnly&&e.getClientRects().length&&getComputedStyle(e).visibility==='visible';
                const fields=[...document.querySelectorAll('input[type=password]')].filter(usable);
                if(fields.length!==1||fields[0].autocomplete==='new-password')return false;
                const password=fields[0],form=password.form;
                if(!form||new URL(form.action,location.href).origin!==v.origin)return false;
                const user=[...form.elements].find(e=>e instanceof HTMLInputElement&&['email','text','tel'].includes(e.type)&&usable(e));
                const set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
                if(user)set.call(user,v.login);
                set.call(password,v.secret);
                for(const field of [user,password])if(field)field.dispatchEvent(new Event('input',{bubbles:true}));
                return true;
            })("+values+")");
            if(result!="true")Note("Откройте форму входа на сохранённом сайте.");
        }catch(Exception){Note("Не удалось заполнить форму входа.");}
    }
    string accountToken, sessionOrigin, sessionLogin;
    string AccountPath {get{return Path.Combine(DeviceRoot,"account.location");}}
    void ForgetAccount(){
        CancelSyncWatch();accountToken=null;sessionOrigin=null;sessionLogin=null;
        try{File.Delete(AccountPath);}catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
    }
    void SaveAccount(Args args){
        if(accountToken==null||sessionOrigin==null||sessionLogin==null)return;
        try{
            string key=(string)args["key"];
            if(Convert.FromBase64String(key).Length!=32)return;
            WriteProtectedAccount(new{login=sessionLogin,server=sessionOrigin,token=accountToken,key});
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
    }
    void WriteProtectedAccount(object record){
        var data=Encoding.UTF8.GetBytes(json.Serialize(record));
        Directory.CreateDirectory(DeviceRoot);
        string temp=AccountPath+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllBytes(temp,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
            if(File.Exists(AccountPath))File.Replace(temp,AccountPath,null);
            else File.Move(temp,AccountPath);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void SaveGoogleSession(){
        if(incognito||sessionOrigin==null||sessionLogin==null||accountToken==null)return;
        try{WriteProtectedAccount(new{login=sessionLogin,server=sessionOrigin,token=accountToken,provider="google"});}
        catch(Exception e){System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
    }
    void RestoreAccount(){
        if(Frame.profileBlocked||incognito||accountToken!=null||!File.Exists(AccountPath))return;
        try{
            var data=json.Deserialize<Args>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(AccountPath),null,DataProtectionScope.CurrentUser)));
            sessionLogin=(string)data["login"];sessionOrigin=(string)data["server"];accountToken=(string)data["token"];
#if !TEST
            if(!String.Equals(sessionOrigin,PublicAccountOrigin,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
#endif
            string key=PasskeyValue(data,"key");
            if(key==null){
                if(PasskeyValue(data,"provider")!="google"||!PasskeyToken(accountToken)||sessionLogin==null||!System.Text.RegularExpressions.Regex.IsMatch(sessionLogin,@"\Ag_[a-f0-9]{28}\z"))throw new InvalidDataException();
            }else if(Convert.FromBase64String(key).Length!=32)throw new InvalidDataException();
            Send("accountRestore",new{login=sessionLogin,server=sessionOrigin,key});
        }catch(Exception){ForgetAccount();}
    }
    System.Threading.CancellationTokenSource syncWatch;
    void CancelSyncWatch(){if(syncWatch!=null){syncWatch.Cancel();syncWatch=null;}}
    async void WatchSync(Args args){
        var ticket=Number(args,"ticket");
        var version=Convert.ToString(args["version"]);
        string origin=sessionOrigin,token=accountToken;
        if(incognito||String.IsNullOrEmpty(origin)||String.IsNullOrEmpty(token)){
            Send("accountResult",new{action="watch",ticket,status=401});return;
        }
        CancelSyncWatch();
        var wait=syncWatch=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15));
        try{
            var endpoint=new Uri(origin,UriKind.Absolute);
#if TEST
            bool local=origin=="http://127.0.0.1:8461";
#else
            bool local=false;
#endif
            if(!local&&(origin!=PublicAccountOrigin||endpoint.Scheme!="https"||endpoint.UserInfo!=""||endpoint.AbsolutePath!="/"))
                throw new InvalidOperationException();
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
                client.MaxResponseContentBufferSize=1024;
                using(var reply=await client.PostAsync(new Uri(endpoint,"/api/sync/watch"),
                    new StringContent(json.Serialize(new{version}),Encoding.UTF8,"application/json"),wait.Token)){
                    if(syncWatch!=wait||IsDisposed||resetting||accountToken!=token)return;
                    if(!reply.IsSuccessStatusCode){Send("accountResult",new{action="watch",ticket,status=(int)reply.StatusCode});return;}
                    var data=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                    Send("accountResult",new{action="watch",ticket,version=Convert.ToString(data["version"]),status=200});
                }
            }
        }catch(Exception){
            if(syncWatch==wait&&!IsDisposed&&!resetting&&accountToken==token)Send("accountResult",new{action="watch",ticket,status=503});
        }finally{if(syncWatch==wait)syncWatch=null;wait.Dispose();}
    }
    bool accountPending,logoutPending;
    async void AccountRequest(Args args){
        var action=Convert.ToString(args["action"]);
        if(action=="identityProviders"){IdentityProviders(args);return;}
        if(action=="identityStart"){GoogleIdentityRequest(args);return;}
        if(action=="identityCancel"){CancelGoogleIdentity();return;}
        if(action=="passkeyStart"){PasskeyRequest(args);return;}
        if(action=="passkeyCancel"){CancelPasskey();return;}
        if(action=="logout")CancelGoogleIdentity();
        if(googleIdentityFlow!=null&&(action=="login"||action=="register")){Send("accountResult",new{action,status=429});return;}
        if(action=="watch"){WatchSync(args);return;}
        if(action=="watchCancel"){CancelSyncWatch();return;}
        if(accountPending){
            if(action=="logout"){logoutPending=true;return;}
            Send("accountResult",new{action,status=429});return;
        }
        accountPending=true;
        try{
            string origin=null;
#if TEST
            origin=Environment.GetEnvironmentVariable("GLASS_ACCOUNT_ORIGIN");
#endif
            if(String.IsNullOrEmpty(origin)){
                origin=PublicAccountOrigin;
            }
            bool auth=action=="login"||action=="register";
            if(!auth&&sessionOrigin!=null)origin=sessionOrigin;
            args.Remove("server");
            var endpoint=new Uri(origin,UriKind.Absolute);
            if(origin!="http://127.0.0.1:8461"&&(endpoint.Scheme!="https"||endpoint.UserInfo!=""||endpoint.AbsolutePath!="/"||endpoint.Query!=""||endpoint.Fragment!=""))throw new InvalidOperationException();
            Uri url=new Uri(new Uri(origin),action=="pull"||action=="push"||action=="historyIndex"?"/api/sync":"/api/account");
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(endpoint.IsLoopback?15:45);
                client.MaxResponseContentBufferSize=4194304;
                bool canRepeat=action=="login"||action=="pull"||action=="historyIndex";
                using(var reply=await PostAccountJson(client,url,json.Serialize(args),canRepeat,auth?null:accountToken,System.Threading.CancellationToken.None)){
                    if(!reply.IsSuccessStatusCode){if(!auth&&(int)reply.StatusCode==401)ForgetAccount();Send("accountResult",new{action,status=(int)reply.StatusCode});return;}
                    var result=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                    if(auth){
                        ForgetAccount();accountToken=(string)result["token"];sessionOrigin=origin;sessionLogin=(string)args["login"];
                        result=new Args{{"login",args["login"]},{"server",origin}};
                    }
                    result["action"]=action;result["status"]=200;
                    if(!IsDisposed&&!resetting)Send("accountResult",result);
                }
            }
        }catch(OperationCanceledException){
            if(!IsDisposed)Send("accountResult",new{action,status=503,network="timeout"});
        }catch(HttpRequestException error){
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if(!IsDisposed)Send("accountResult",new{action,status=503,network=NetworkFailureCode(error)});
        }catch(Exception error){
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if(!IsDisposed)Send("accountResult",new{action,status=503,network="response"});
        }
        finally{
            accountPending=false;
            if(action=="logout")ForgetAccount();
            if(logoutPending&&!IsDisposed&&!resetting){
                logoutPending=false;
                AccountRequest(new Args{{"action","logout"}});
            }
        }
    }
}
