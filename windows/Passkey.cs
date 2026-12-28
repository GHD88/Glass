using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    CancellationTokenSource passkeyFlow;
    Form passkeyWindow;

    static string PasskeyValue(Args data,string name){
        object v;
        return data!=null&&data.TryGetValue(name,out v)?v as string:null;
    }
    static bool PasskeyToken(string s){return s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9_-]{32,128}\z");}

    void CancelPasskey(){
        var flow=passkeyFlow;
        if(flow!=null&&!flow.IsCancellationRequested)flow.Cancel();
        var prompt=passkeyWindow;
        passkeyWindow=null;
        if(prompt!=null&&!prompt.IsDisposed)prompt.Close();
    }

    async Task<Args> PostPasskey(HttpClient client,Uri origin,string path,object body,string bearer,CancellationToken cancel){
        using(var req=new HttpRequestMessage(HttpMethod.Post,new Uri(origin,path))){
            req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
            if(bearer!=null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            using(var reply=await client.SendAsync(req,cancel)){
                if(!reply.IsSuccessStatusCode)return new Args{{"status",(int)reply.StatusCode}};
                return json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
            }
        }
    }

    async Task ShowPasskeyWindow(Uri address,string browserToken,CancellationToken cancel){
        var prompt=new Form{Text="Ключ доступа · Glass",StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,Size=new Size(540,570),
            MinimumSize=new Size(450,360),BackColor=dark,Icon=Icon};
        var view=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=dark,AllowExternalDrop=false};
        prompt.Controls.Add(view);
        passkeyWindow=prompt;
        prompt.FormClosed+=delegate{
            if(passkeyWindow!=prompt)return;
            passkeyWindow=null;
            if(passkeyFlow!=null)passkeyFlow.Cancel();
        };
        prompt.Show(this);
        string data=Data;
#if TEST
        data=Path.Combine(Root,"testing");
#endif
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"PasskeyWeb"));
        cancel.ThrowIfCancellationRequested();
        await view.EnsureCoreWebView2Async(env);
        cancel.ThrowIfCancellationRequested();
        var core=view.CoreWebView2;
        core.Settings.AreHostObjectsAllowed=false;
        core.Settings.IsWebMessageEnabled=true;
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.AreBrowserAcceleratorKeysEnabled=false;
        core.Settings.IsStatusBarEnabled=false;
        core.NewWindowRequested+=(s,e)=>{e.Handled=true;};
        core.FrameNavigationStarting+=(s,e)=>{e.Cancel=true;};
        core.NavigationStarting+=(s,e)=>{e.Cancel=!String.Equals(e.Uri,address.AbsoluteUri,StringComparison.Ordinal);};
        var navigated=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        core.NavigationCompleted+=(s,e)=>{
            if(cancel.IsCancellationRequested)return;
            if(!e.IsSuccess||core.Source!=address.AbsoluteUri){navigated.TrySetResult(false);return;}
            if(navigated.Task.IsCompleted)return;
            core.PostWebMessageAsJson(json.Serialize(new{type="glassPasskeyBootstrap",browserToken}));
            navigated.TrySetResult(true);
        };
        using(cancel.Register(()=>navigated.TrySetCanceled())){
            core.Navigate(address.AbsoluteUri);
            if(!await navigated.Task)throw new IOException("Passkey page not available.");
        }
    }

    async void PasskeyRequest(Args args){
        var mode=PasskeyValue(args,"mode");
        var ticket=PasskeyValue(args,"ticket");
        if(!AccountUiAllowed()||!IdentityTicket(ticket)||(mode!="login"&&mode!="enroll"))return;
        if(passkeyFlow!=null||googleIdentityFlow!=null||accountPending||mode=="login"&&accountToken!=null||mode=="enroll"&&accountToken==null){
            Send("passkeyResult",new{ticket,state="error",status=409});return;
        }
        var flow=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        passkeyFlow=flow;
        string original=accountToken;
        string hostOrigin=PublicAccountOrigin;
#if TEST
        if(Environment.GetEnvironmentVariable("GLASS_ACCOUNT_ORIGIN")=="http://127.0.0.1:8461")hostOrigin="http://127.0.0.1:8461";
#endif
        try{
            var origin=new Uri(hostOrigin);
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize=65536;
                var start=await PostPasskey(client,origin,"/api/passkey/start",new{mode},mode=="enroll"?original:null,flow.Token);
                flow.Token.ThrowIfCancellationRequested();if(PasskeySessionChanged(original))throw new OperationCanceledException();
                object status;
                if(start!=null&&start.TryGetValue("status",out status)){
                    Send("passkeyResult",new{ticket,state="error",status});return;
                }
                var address=new Uri(origin,"/passkey");
                var browserToken=PasskeyValue(start,"browserToken");
                var deviceToken=PasskeyValue(start,"deviceToken");
                if(!PasskeyToken(browserToken)||!PasskeyToken(deviceToken)||browserToken==deviceToken||
                    !String.Equals(PasskeyValue(start,"browserUrl"),address.AbsoluteUri,StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid passkey flow.");
                await ShowPasskeyWindow(address,browserToken,flow.Token);
                while(!flow.IsCancellationRequested){
                    await Task.Delay(2250,flow.Token);
                    if(PasskeySessionChanged(original))throw new OperationCanceledException();
                    var reply=await PostPasskey(client,origin,"/api/passkey/poll",new{deviceToken},null,flow.Token);
                    flow.Token.ThrowIfCancellationRequested();if(PasskeySessionChanged(original))throw new OperationCanceledException();
                    var state=PasskeyValue(reply,"state");
                    if(state=="pending")continue;
                    if(state!="ready"){
                        if(reply!=null&&reply.TryGetValue("status",out status))Send("passkeyResult",new{ticket,state="error",status});
                        else Send("passkeyResult",new{ticket,state="error",status=410});
                        return;
                    }
                    if(mode=="login"){
                        var login=PasskeyValue(reply,"login");
                        var token=PasskeyValue(reply,"token");
                        if(login==null||!Regex.IsMatch(login,@"\A[a-z0-9._-]{3,32}\z")||!PasskeyToken(token))
                            throw new InvalidDataException("Invalid account response.");
                        // Keep the new session memory-only until the existing vault is unlocked.
                        ForgetAccount();accountToken=token;sessionOrigin=hostOrigin;sessionLogin=login;
                        Send("passkeyResult",new{ticket,state="ready",mode,login,server=hostOrigin});
                    }else Send("passkeyResult",new{ticket,state="ready",mode});
                    return;
                }
            }
        }catch(OperationCanceledException){
            if(!IsDisposed&&!resetting)Send("passkeyResult",new{ticket,state="cancelled"});
        }catch(Exception e){
            System.Diagnostics.Debug.WriteLine(e.GetType().Name);
            if(!IsDisposed&&!resetting)Send("passkeyResult",new{ticket,state="error",status=503});
        }finally{
            if(passkeyFlow==flow){CancelPasskey();passkeyFlow=null;}
            flow.Dispose();
        }
    }

    bool PasskeySessionChanged(string expected){return !AccountUiAllowed()||accountToken!=expected;}
}
