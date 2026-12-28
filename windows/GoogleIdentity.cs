using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    CancellationTokenSource googleIdentityFlow;
    static string IdentityUrl64(byte[] value){return Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');}
    static string IdentityRandom(){var data=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(data);return IdentityUrl64(data);}
    static string IdentityChallenge(string verifier){using(var sha=SHA256.Create())return IdentityUrl64(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));}
    static bool IdentityFlag(Args args,string name){object v;return args!=null&&args.TryGetValue(name,out v)&&v is bool&&(bool)v;}
    static Args IdentityObject(Args args,string name){object v;return args!=null&&args.TryGetValue(name,out v)?v as Args:null;}
    static bool IdentityTicket(string t){Guid parsed;return Guid.TryParseExact(t,"D",out parsed);}
    Uri IdentityOrigin(){
#if TEST
        if(Environment.GetEnvironmentVariable("GLASS_ACCOUNT_ORIGIN")=="http://127.0.0.1:8461")return new Uri("http://127.0.0.1:8461");
#endif
        return new Uri(PublicAccountOrigin);
    }
    void CancelGoogleIdentity(){if(googleIdentityFlow!=null&&!googleIdentityFlow.IsCancellationRequested)googleIdentityFlow.Cancel();}
    async void IdentityProviders(Args args){
        var ticket=PasskeyValue(args,"ticket");if(!IdentityTicket(ticket)||!AccountUiAllowed())return;
        var original=accountToken;int epoch=accountEpoch;
        var providers=new Args();
        string network=null;
        int status=0;
        try{
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(20);client.MaxResponseContentBufferSize=65536;
                Args result;
                using(var reply=await PostAccountJson(client,new Uri(IdentityOrigin(),"/api/identity/providers"),"{}",true,original,CancellationToken.None)){
                    status=(int)reply.StatusCode;
                    result=reply.IsSuccessStatusCode?json.Deserialize<Args>(await reply.Content.ReadAsStringAsync()):null;
                }
                var source=IdentityObject(result,"providers");
                if(status==200&&source==null)network="response";
                if(source!=null)foreach(var name in new[]{"google","yandex","apple"}){
                    var data=IdentityObject(source,name);
                    providers[name]=new{signIn=name=="google"&&IdentityFlag(data,"signIn"),link=name=="google"&&IdentityFlag(data,"link"),connected=original!=null&&IdentityFlag(data,"connected")};
                }
            }
        }catch(OperationCanceledException){network="timeout";}
        catch(HttpRequestException e){network=NetworkFailureCode(e);}
        catch(Exception){network="response";}
        if(AccountUiAllowed()&&accountEpoch==epoch&&accountToken==original)Send("identityProviders",new{ticket,providers,status,network});
    }
    static HttpListener ReserveIdentityCallback(out string redirect){
        redirect=null;
        for(int i=0;i<5;i++){
            int port;
            var reserve=new TcpListener(IPAddress.Loopback,0);
            try{reserve.Start();port=((IPEndPoint)reserve.LocalEndpoint).Port;}finally{reserve.Stop();}
            var listener=new HttpListener();var origin="http://127.0.0.1:"+port;
            listener.Prefixes.Add(origin+"/");
            try{listener.Start();redirect=origin+"/oauth/google/callback";return listener;}
            catch(HttpListenerException){listener.Close();}
        }
        throw new IOException("Loopback listener unavailable.");
    }
    static string IdentityQuery(string uri,IDictionary<string,string> values){
        var parts=new List<string>();foreach(var pair in values)parts.Add(Uri.EscapeDataString(pair.Key)+"="+Uri.EscapeDataString(pair.Value));return uri+"?"+String.Join("&",parts.ToArray());
    }
    static void LaunchGoogleExternalBrowser(string url){
        // Never open provider authentication in Glass/WebView2, even if Glass is default.
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}){
            if(String.IsNullOrEmpty(root))continue;
            foreach(var relative in new[]{@"Google\Chrome\Application\chrome.exe",@"Microsoft\Edge\Application\msedge.exe"}){
                var browser=Path.Combine(root,relative);if(!File.Exists(browser))continue;
                Process.Start(new ProcessStartInfo(browser,"\""+url+"\""){UseShellExecute=false});return;
            }
        }
        throw new IOException("External Chrome or Edge is required.");
    }
    static string IdentitySingle(HttpListenerRequest req,string key){var values=req.QueryString.GetValues(key);return values!=null&&values.Length==1?values[0]:null;}
    static void IdentityResponse(HttpListenerContext context,int status,string message){
        try{
            byte[] body=Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Glass</title><p>"+WebUtility.HtmlEncode(message)+"</p>");
            var r=context.Response;r.StatusCode=status;r.ContentType="text/html; charset=utf-8";r.Headers["Cache-Control"]="no-store";r.Headers["Referrer-Policy"]="no-referrer";r.Headers["Content-Security-Policy"]="default-src 'none'; frame-ancestors 'none'";r.ContentLength64=body.Length;r.OutputStream.Write(body,0,body.Length);r.Close();
        }catch(HttpListenerException){}catch(ObjectDisposedException){}catch(IOException){}
    }
    static async Task<string> IdentityCallback(HttpListener listener,string redirect,string state,CancellationToken cancel){
        var expected=new Uri(redirect);
        using(cancel.Register(()=>{try{listener.Stop();}catch(ObjectDisposedException){}})){
            while(true){
                cancel.ThrowIfCancellationRequested();HttpListenerContext context;
                try{context=await listener.GetContextAsync();}catch(HttpListenerException){cancel.ThrowIfCancellationRequested();throw;}
                var req=context.Request;var matches=req.HttpMethod=="GET"&&req.Url!=null&&req.Url.Host==expected.Host&&req.Url.Port==expected.Port&&req.Url.AbsolutePath==expected.AbsolutePath&&req.RemoteEndPoint!=null&&IPAddress.IsLoopback(req.RemoteEndPoint.Address);
                if(!matches||IdentitySingle(req,"state")!=state){IdentityResponse(context,404,"Этот запрос не относится к текущему входу Glass.");continue;}
                if(IdentitySingle(req,"error")!=null){IdentityResponse(context,200,"Вход отменён. Вернитесь в Glass.");throw new OperationCanceledException();}
                var code=IdentitySingle(req,"code");
                if(String.IsNullOrEmpty(code)||code.Length>4096){IdentityResponse(context,400,"Не удалось получить подтверждение Google.");throw new IOException("Invalid OAuth callback.");}
                IdentityResponse(context,200,"Google вернул ответ. Вернитесь в Glass, чтобы увидеть результат проверки.");return code;
            }
        }
    }
    async void GoogleIdentityRequest(Args args){
        var ticket=PasskeyValue(args,"ticket");var mode=PasskeyValue(args,"mode");
        if(!AccountUiAllowed()||!IdentityTicket(ticket)||PasskeyValue(args,"provider")!="google"||(mode!="login"&&mode!="link"))return;
        var original=accountToken;
        if(googleIdentityFlow!=null||passkeyFlow!=null||accountPending||(mode=="login"&&original!=null)||(mode=="link"&&original==null)){Send("identityResult",new{ticket,state="error",status=409});return;}
        var flow=new CancellationTokenSource(TimeSpan.FromMinutes(4));googleIdentityFlow=flow;
        try{
            string redirect;using(var listener=ReserveIdentityCallback(out redirect))
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(18);client.MaxResponseContentBufferSize=65536;
                var origin=IdentityOrigin();var verifier=IdentityRandom();var codeChallenge=IdentityChallenge(verifier);var state=IdentityRandom();
                var start=await PostPasskey(client,origin,"/api/identity/google/start",new{mode,redirectUri=redirect,codeChallenge},mode=="link"?original:null,flow.Token);
                flow.Token.ThrowIfCancellationRequested();if(PasskeySessionChanged(original))throw new OperationCanceledException();
                object status;
                if(start!=null&&start.TryGetValue("status",out status)){Send("identityResult",new{ticket,state="error",status});return;}
                var clientId=PasskeyValue(start,"clientId");var nonce=PasskeyValue(start,"nonce");var flowToken=PasskeyValue(start,"flowToken");
                if(PasskeyValue(start,"state")!="ready"||clientId==null||!Regex.IsMatch(clientId,@"\A[A-Za-z0-9_-]+\.apps\.googleusercontent\.com\z")||!PasskeyToken(nonce)||!PasskeyToken(flowToken))throw new IOException("Provider is unavailable.");
                var url=IdentityQuery("https://accounts.google.com/o/oauth2/v2/auth",new Dictionary<string,string>{{"client_id",clientId},{"redirect_uri",redirect},{"response_type","code"},{"scope","openid"},{"code_challenge",codeChallenge},{"code_challenge_method","S256"},{"state",state},{"nonce",nonce},{"prompt","select_account"}});
                flow.Token.ThrowIfCancellationRequested();LaunchGoogleExternalBrowser(url);
                var code=await IdentityCallback(listener,redirect,state,flow.Token);
                flow.Token.ThrowIfCancellationRequested();if(PasskeySessionChanged(original))throw new OperationCanceledException();
                var result=await PostPasskey(client,origin,"/api/identity/google/finish",new{flowToken,code,codeVerifier=verifier},mode=="link"?original:null,flow.Token);
                flow.Token.ThrowIfCancellationRequested();if(PasskeySessionChanged(original))throw new OperationCanceledException();
                if(result!=null&&result.TryGetValue("status",out status)){Send("identityResult",new{ticket,state="error",status});return;}
                if(PasskeyValue(result,"state")!="ready"||PasskeyValue(result,"provider")!="google")throw new IOException("Provider result unavailable.");
                if(mode=="login"){
                    var login=PasskeyValue(result,"login");var token=PasskeyValue(result,"token");
                    if(login==null||!Regex.IsMatch(login,@"\A[a-z0-9._-]{3,32}\z")||!PasskeyToken(token))throw new IOException("Invalid Glass session.");
                    ForgetAccount();accountToken=token;sessionOrigin=origin.GetLeftPart(UriPartial.Authority);sessionLogin=login;SaveGoogleSession();
                    Send("identityResult",new{ticket,state="ready",login,server=sessionOrigin});
                }else Send("identityResult",new{ticket,state="ready"});
                // Return to the app only after the server has confirmed the authorization.
                try{
                    if(!IsDisposed&&!resetting){
                        if(WindowState==System.Windows.Forms.FormWindowState.Minimized)WindowState=System.Windows.Forms.FormWindowState.Normal;
                        Activate();
                    }
                }catch(InvalidOperationException){/* Authorization is complete even if focus is unavailable. */}
            }
        }catch(OperationCanceledException){if(!IsDisposed&&!resetting)Send("identityResult",new{ticket,state="cancelled"});}
        catch(Exception e){Debug.WriteLine(e.GetType().Name);if(!IsDisposed&&!resetting)Send("identityResult",new{ticket,state="error",status=503});}
        finally{if(googleIdentityFlow==flow)googleIdentityFlow=null;flow.Dispose();}
    }
}
