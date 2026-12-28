using System;
using System.Net.Http;
using System.Text;
using System.Security.Cryptography;
using System.IO;
using System.Threading;
using System.Text.RegularExpressions;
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
            var navigation=page.navigation;string href=core.Source,session=accountToken;int epoch=accountEpoch;
            var login=PasskeyValue(args,"login");var secret=PasskeyValue(args,"secret");
            if(login==null||login.Length>512||secret==null||secret.Length<1||secret.Length>4096)return;
            if(File.Exists(ProfileGatePath)&&!ReauthenticateProfile("GLASS — подтвердить заполнение пароля"))return;
            Page current;if(!pages.TryGetValue(page.id,out current)||current!=page||page.navigation!=navigation||page.view.IsDisposed||!page.view.Visible||!layout.ContainsKey(page.id)||core.Source!=href||Frame.profileBlocked||epoch!=accountEpoch||session!=accountToken)return;
            var values=json.Serialize(new{origin,href,login,secret});
            string result=await core.ExecuteScriptAsync(@"(v=>{
                if(window!==top||!isSecureContext||location.origin!==v.origin||location.href!==v.href||document.visibilityState!=='visible')return false;
                const usable=e=>{const r=e.getBoundingClientRect(),s=getComputedStyle(e);return !e.disabled&&!e.readOnly&&e.getClientRects().length&&r.width>0&&r.height>0&&r.right>0&&r.bottom>0&&r.left<innerWidth&&r.top<innerHeight&&s.visibility==='visible'&&s.opacity!=='0';};
                const fields=[...document.querySelectorAll('input[type=password]')].filter(usable);
                if(fields.length!==1||/(?:^|\s)new-password(?:$|\s)/i.test(fields[0].autocomplete)||fields[0].value)return false;
                const password=fields[0],form=password.form;
                if(!form||new URL(form.action,location.href).origin!==v.origin)return false;
                const users=[...form.elements].filter(e=>e instanceof HTMLInputElement&&['email','text','tel'].includes(e.type)&&usable(e));
                const named=users.filter(e=>/(?:^|\s)username(?:$|\s)/i.test(e.autocomplete));
                if(named.length>1||(!named.length&&users.length>1))return false;
                const user=named[0]||users[0];
                if(user&&user.value&&user.value!==v.login)return false;
                const set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
                const fillUser=user&&!user.value;
                if(fillUser)set.call(user,v.login);
                set.call(password,v.secret);
                for(const field of [fillUser?user:null,password])if(field)field.dispatchEvent(new Event('input',{bubbles:true}));
                return true;
            })("+values+")");
            if(result!="true")Note("Откройте форму входа на сохранённом сайте.");
        }catch(Exception){Note("Не удалось заполнить форму входа.");}
    }
    string accountToken, sessionOrigin, sessionLogin;
    int accountEpoch;
    CancellationTokenSource accountRequestCancel;
    string AccountPath {get{return Path.Combine(DeviceRoot,"account.location");}}
    string AccountForgottenPath {get{return Path.Combine(DeviceRoot,"account.signed-out");}}
    static bool ValidAccountLogin(string login){return login!=null&&Regex.IsMatch(login,@"\A[a-z0-9._-]{3,32}\z");}
    static bool ValidAccountOrigin(string origin){
#if TEST
        if(origin=="http://127.0.0.1:8461")return true;
#endif
        return String.Equals(origin,PublicAccountOrigin,StringComparison.Ordinal);
    }
    bool AccountUiAllowed(){return !incognito&&!IsDisposed&&!Disposing&&!resetting&&!shellFailed&&!Frame.profileBlocked&&!Frame.profilePromptOpen;}
    bool AccountCurrent(int epoch){return !incognito&&!IsDisposed&&!Disposing&&!resetting&&epoch==accountEpoch;}
    void CancelAccountRequest(){var flow=accountRequestCancel;if(flow!=null&&!flow.IsCancellationRequested)flow.Cancel();}
    void ForgetAccount(){
        CancelSyncWatch();accountEpoch++;accountToken=null;sessionOrigin=null;sessionLogin=null;
        if(incognito)return;
        // A separate local marker makes a failed deletion fail closed on next startup.
        // Leave it until an explicitly new session is successfully saved.
        bool marked=false,removed=false;
        try{
            WithLocalSecurity("account",()=>{
                if(File.Exists(AccountPath)||File.Exists(AccountForgottenPath)){
                    try{if(!File.Exists(AccountForgottenPath))WriteLocalProtected(AccountForgottenPath,Encoding.UTF8.GetBytes("signed-out"),null);marked=File.Exists(AccountForgottenPath);}catch(Exception){}
                    try{
                        if(File.Exists(AccountPath)&&(File.GetAttributes(AccountPath)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                        File.Delete(AccountPath);removed=!File.Exists(AccountPath);
                    }catch(Exception){}
                }else removed=true;
                return true;
            });
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
        if(!marked&&!removed)Note("Не удалось удалить сохранённый вход. Проверьте доступ к локальным файлам Glass.");
    }
    void SaveAccount(Args args){
        if(!AccountUiAllowed()||!PasskeyToken(accountToken)||!ValidAccountOrigin(sessionOrigin)||!ValidAccountLogin(sessionLogin)||
           PasskeyValue(args,"login")!=sessionLogin||PasskeyValue(args,"server")!=sessionOrigin)return;
        byte[] raw=null;
        try{
            string key=PasskeyValue(args,"key");
            if(key==null||key.Length!=44)return;
            raw=Convert.FromBase64String(key);if(raw.Length!=32)return;
            WriteProtectedAccount(new{login=sessionLogin,server=sessionOrigin,token=accountToken,key});
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
        finally{if(raw!=null)Array.Clear(raw,0,raw.Length);}
    }
    void WriteProtectedAccount(object record){
        var clear=Encoding.UTF8.GetBytes(json.Serialize(record));
        try{
            if(clear.Length>8192)throw new InvalidDataException();
            WithLocalSecurity("account",()=>{
                WriteLocalProtected(AccountPath,clear,null);
                if(File.Exists(AccountForgottenPath)){
                    if((File.GetAttributes(AccountForgottenPath)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                    File.Delete(AccountForgottenPath);
                }
                return true;
            });
        }finally{Array.Clear(clear,0,clear.Length);}
    }
    void SaveGoogleSession(){
        if(!AccountUiAllowed()||!ValidAccountOrigin(sessionOrigin)||!ValidAccountLogin(sessionLogin)||!PasskeyToken(accountToken))return;
        try{WriteProtectedAccount(new{login=sessionLogin,server=sessionOrigin,token=accountToken,provider="google"});}
        catch(Exception e){System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
    }
    void RestoreAccount(){
        if(!AccountUiAllowed()||accountToken!=null||!File.Exists(AccountPath)||File.Exists(AccountForgottenPath))return;
        byte[] clear=null,keyBytes=null;
        try{
            var data=WithLocalSecurity("account",()=>{
                if(File.Exists(AccountForgottenPath))return null;
                clear=ReadLocalProtected(AccountPath,null,65536);
                return json.Deserialize<Args>(Encoding.UTF8.GetString(clear));
            });
            if(data==null)return;
            string login=PasskeyValue(data,"login"),origin=PasskeyValue(data,"server"),token=PasskeyValue(data,"token"),key=PasskeyValue(data,"key");
            if(!ValidAccountOrigin(origin)||!ValidAccountLogin(login)||!PasskeyToken(token))throw new InvalidDataException();
            if(key==null){
                if(PasskeyValue(data,"provider")!="google")throw new InvalidDataException();
            }else{
                if(key.Length!=44)throw new InvalidDataException();
                keyBytes=Convert.FromBase64String(key);if(keyBytes.Length!=32)throw new InvalidDataException();
            }
            if(!AccountUiAllowed()||File.Exists(AccountForgottenPath))return;
            accountEpoch++;sessionLogin=login;sessionOrigin=origin;accountToken=token;
            Send("accountRestore",new{login,server=origin,key});
        }catch(Exception e){
            // Preserve a possibly recoverable DPAPI record instead of destroying it
            // automatically on transient IO or invalid content. No session is restored.
            accountToken=null;sessionOrigin=null;sessionLogin=null;
            System.Diagnostics.Debug.WriteLine(e.GetType().Name);
            Note("Не удалось восстановить вход Glass. Войдите снова.");
        }finally{if(clear!=null)Array.Clear(clear,0,clear.Length);if(keyBytes!=null)Array.Clear(keyBytes,0,keyBytes.Length);}
    }
    System.Threading.CancellationTokenSource syncWatch;
    void CancelSyncWatch(){if(syncWatch!=null){syncWatch.Cancel();syncWatch=null;}}
    async void WatchSync(Args args){
        var ticket=Number(args,"ticket");
        var version=Convert.ToString(args["version"]);
        string origin=sessionOrigin,token=accountToken;
        if(!AccountUiAllowed()||!ValidAccountOrigin(origin)||!PasskeyToken(token)){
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
                    if(syncWatch!=wait||!AccountUiAllowed()||accountToken!=token)return;
                    if(!reply.IsSuccessStatusCode){Send("accountResult",new{action="watch",ticket,status=(int)reply.StatusCode});return;}
                    var data=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                    Send("accountResult",new{action="watch",ticket,version=Convert.ToString(data["version"]),status=200});
                }
            }
        }catch(Exception){
            if(syncWatch==wait&&AccountUiAllowed()&&accountToken==token)Send("accountResult",new{action="watch",ticket,status=503});
        }finally{if(syncWatch==wait)syncWatch=null;wait.Dispose();}
    }
    bool accountPending;
    async void LogoutAccount(){
        if(!AccountUiAllowed())return;
        // Invalidate pending replies before revoking the captured server session.
        CancelGoogleIdentity();CancelPasskey();CancelAccountRequest();
        string token=accountToken,origin=sessionOrigin;
        ForgetAccount();int epoch=accountEpoch;
        int status=200;
        if(PasskeyToken(token)&&ValidAccountOrigin(origin)){
            try{
                using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                    client.Timeout=TimeSpan.FromSeconds(15);client.MaxResponseContentBufferSize=65536;
                    using(var reply=await PostAccountJson(client,new Uri(new Uri(origin),"/api/account"),"{\"action\":\"logout\"}",false,token,CancellationToken.None)){
                        if(!reply.IsSuccessStatusCode&&(int)reply.StatusCode!=401)status=(int)reply.StatusCode;
                    }
                }
            }catch(Exception){status=503;}
        }
        if(AccountCurrent(epoch)&&accountToken==null){
            Send("accountResult",new{action="logout",status});
            if(status!=200)Note("Вход завершён локально, но сервер Glass пока не подтвердил завершение сеанса.");
        }
    }
    async void AccountRequest(Args args){
        if(!AccountUiAllowed())return;
        var action=PasskeyValue(args,"action");
        if(action=="identityProviders"){IdentityProviders(args);return;}
        if(action=="identityStart"){GoogleIdentityRequest(args);return;}
        if(action=="identityCancel"){CancelGoogleIdentity();return;}
        if(action=="passkeyStart"){PasskeyRequest(args);return;}
        if(action=="passkeyCancel"){CancelPasskey();return;}
        if(action=="logout"){LogoutAccount();return;}
        if(action=="watch"){WatchSync(args);return;}
        if(action=="watchCancel"){CancelSyncWatch();return;}
        var ticket=Number(args,"ticket");
        bool auth=action=="login"||action=="register";
        if(!auth&&action!="pull"&&action!="push"&&action!="historyIndex"&&action!="load"&&action!="save")return;
        if(accountPending||auth&&(googleIdentityFlow!=null||passkeyFlow!=null)){
            Send("accountResult",new{action,ticket,status=429});return;
        }
        if(auth&&(!ValidAccountLogin(PasskeyValue(args,"login"))||String.IsNullOrEmpty(PasskeyValue(args,"password"))||PasskeyValue(args,"password").Length>128)){
            Send("accountResult",new{action,ticket,status=400});return;
        }
        if(!auth&&(!ValidAccountOrigin(sessionOrigin)||!PasskeyToken(accountToken))){
            Send("accountResult",new{action,ticket,status=401});return;
        }
        int epoch=accountEpoch;string token=accountToken;
        var flow=new CancellationTokenSource();accountRequestCancel=flow;accountPending=true;
        try{
            string origin=auth?PublicAccountOrigin:sessionOrigin;
#if TEST
            if(auth&&Environment.GetEnvironmentVariable("GLASS_ACCOUNT_ORIGIN")=="http://127.0.0.1:8461")origin="http://127.0.0.1:8461";
#endif
            if(!ValidAccountOrigin(origin))throw new InvalidDataException();
            args.Remove("server");args.Remove("ticket");
            var endpoint=new Uri(origin,UriKind.Absolute);
            Uri url=new Uri(endpoint,action=="pull"||action=="push"||action=="historyIndex"?"/api/sync":"/api/account");
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(endpoint.IsLoopback?15:45);
                client.MaxResponseContentBufferSize=4194304;
                bool canRepeat=action=="login"||action=="pull"||action=="historyIndex";
                using(var reply=await PostAccountJson(client,url,json.Serialize(args),canRepeat,auth?null:token,flow.Token)){
                    flow.Token.ThrowIfCancellationRequested();
                    if(!AccountCurrent(epoch))return;
                    if(!AccountUiAllowed())throw new OperationCanceledException();
                    if(!reply.IsSuccessStatusCode){
                        if(!auth&&(int)reply.StatusCode==401)ForgetAccount();
                        Send("accountResult",new{action,ticket,status=(int)reply.StatusCode});return;
                    }
                    var result=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                    flow.Token.ThrowIfCancellationRequested();
                    if(!AccountCurrent(epoch))return;
                    if(!AccountUiAllowed())throw new OperationCanceledException();
                    if(result==null)throw new InvalidDataException();
                    if(auth){
                        string login=PasskeyValue(args,"login"),issued=PasskeyValue(result,"token");
                        if(PasskeyValue(result,"login")!=login||!PasskeyToken(issued))throw new InvalidDataException();
                        ForgetAccount();accountToken=issued;sessionOrigin=origin;sessionLogin=login;
                        result=new Args{{"login",login},{"server",origin}};
                    }
                    result.Remove("token");result["action"]=action;result["ticket"]=ticket;result["status"]=200;
                    if(AccountUiAllowed())Send("accountResult",result);
                }
            }
        }catch(OperationCanceledException){
            if(AccountCurrent(epoch))Send("accountResult",new{action,ticket,status=503,network="timeout"});
        }catch(HttpRequestException error){
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if(AccountCurrent(epoch))Send("accountResult",new{action,ticket,status=503,network=NetworkFailureCode(error)});
        }catch(Exception error){
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if(AccountCurrent(epoch))Send("accountResult",new{action,ticket,status=503,network="response"});
        }finally{
            if(accountRequestCancel==flow){accountRequestCancel=null;accountPending=false;}
            flow.Dispose();
        }
    }
}
