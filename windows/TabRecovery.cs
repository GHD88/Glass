using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using RetryArgs=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    static readonly TimeSpan TabStartupTimeout=TimeSpan.FromSeconds(20);

    static async Task<T> AwaitTabStartup<T>(Task<T> operation,Task deadline){
        await AwaitTabStartup((Task)operation,deadline);
        return await operation;
    }
    static async Task AwaitTabStartup(Task operation,Task deadline){
        if(await Task.WhenAny(operation,deadline)==operation || operation.IsCompleted){
            await operation;
            return;
        }
        // WebView2 startup accepts no cancellation token. Observe a late fault, but
        // never let it act on this tab once the caller disposed the stale controller.
        ObserveLateFault(operation);
        throw new TimeoutException();
    }
    static void ObserveLateFault(Task operation){
        operation.ContinueWith(fault=>{var ignored=fault.Exception;},CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }

    void RefreshFailedTabEnvironment(Lazy<Task<CoreWebView2Environment>> environment,bool force){
        if(object.ReferenceEquals(environment,webEnv)&&environment!=null&&
            (force||(environment.IsValueCreated&&(environment.Value.IsFaulted||environment.Value.IsCanceled))))
            webEnv=NewContentEnvironment();
    }

    // Each accepted navigation starts a new episode; a late completion must not
    // change the newly navigated/recreated page, even when its tab id is reused.
    void ResetPageRendererProbe(Page p){
        p.rendererProbeTicket++;
        p.rendererProbePending=p.rendererProbeSlow=p.rendererProbeNotified=false;
    }
    bool IsCurrentRendererProbe(Page p,ulong navigation,int ticket){
        Page live;
        return !IsDisposed&&!Disposing&&!shellFailed&&p!=null&&p.view!=null&&!p.view.IsDisposed&&
            pages.TryGetValue(p.id,out live)&&object.ReferenceEquals(live,p)&&
            p.navigation==navigation&&p.rendererProbeTicket==ticket;
    }
    void NotifyPageUnresponsive(Page p){
        if(!p.rendererProbeSlow||p.rendererProbeNotified||!ModeActive||FrameIconic()||
            p.view==null||p.view.IsDisposed||!p.view.Visible||!layout.ContainsKey(p.id))return;
        p.rendererProbeNotified=true;
        Note("Страница долго не отвечает. Можно подождать или обновить её.");
    }
    async void ProbePageResponsiveness(Page p,CoreWebView2 core,ulong navigation,int ticket){
        if(!IsCurrentRendererProbe(p,navigation,ticket)||p.rendererProbePending)return;
        p.rendererProbePending=true;
        try{
            if(p.view.CoreWebView2!=core||core.IsSuspended)return;
            var ping=core.ExecuteScriptAsync("document.readyState");
            // Do not block or replace the WebView. A bounded timer raises one
            // warning; keep this single probe alive to detect a late recovery.
            if(await Task.WhenAny(ping,Task.Delay(8000))!=ping&&!ping.IsCompleted){
                if(IsCurrentRendererProbe(p,navigation,ticket)){
                    p.rendererProbeSlow=true;
                    NotifyPageUnresponsive(p);
                }
            }
            await ping;
            if(IsCurrentRendererProbe(p,navigation,ticket)){
                p.rendererProbeSlow=p.rendererProbeNotified=false;
            }
        }catch(Exception){
            // A probe error alone proves neither process exit nor data loss.
            // ProcessFailed's genuine-exit path owns disposal and retry.
            if(IsCurrentRendererProbe(p,navigation,ticket)){
                p.rendererProbeSlow=true;
                NotifyPageUnresponsive(p);
            }
        }finally{
            if(IsCurrentRendererProbe(p,navigation,ticket))p.rendererProbePending=false;
        }
    }

    sealed class AutomaticRetryOffer {
        public string token,uri;
        public Page page;
        public ulong navigation;
        public bool popup;
        public int sourceTab;
        public string sourceOrigin;
    }
    readonly Dictionary<int,AutomaticRetryOffer> autoRetryOffers=new Dictionary<int,AutomaticRetryOffer>();
    sealed class InitialRetryEvidence {
        public CoreWebView2 core;
        public CoreWebView2DevToolsProtocolEventReceiver requests,failures;
        public EventHandler<CoreWebView2DevToolsProtocolEventReceivedEventArgs> requestHandler,failureHandler;
        public string frame,request,error;
    }
    static string RetryField(RetryArgs args,string key){
        object value;
        return args!=null&&args.TryGetValue(key,out value)?value as string:null;
    }
    async void DisableInitialRetryNetwork(CoreWebView2 core,Task enabling=null){
        // Initial retry evidence and the optional cookie mode share the
        // Network domain. The serialized lease prevents either disabling
        // the other while its operation/handlers are still live.
        await DisableInitialRetryCookieNetwork(core,enabling);
    }
    void StopInitialRetryEvidence(Page p){
        var proof=p.retryEvidence;
        p.retryEvidence=null;
        if(proof==null)return;
        try{if(proof.requests!=null&&proof.requestHandler!=null)proof.requests.DevToolsProtocolEventReceived-=proof.requestHandler;}catch(Exception){}
        try{if(proof.failures!=null&&proof.failureHandler!=null)proof.failures.DevToolsProtocolEventReceived-=proof.failureHandler;}catch(Exception){}
        DisableInitialRetryNetwork(proof.core);
    }
    void ClearInitialRetry(Page p){
        if(p!=null){p.retryInitialUri=null;p.retryInitialNavigation=0;StopInitialRetryEvidence(p);}
    }
    async Task StartInitialRetryEvidence(Page p,CoreWebView2 core){
        if(p.retryInitialUri==null)return;
        Task<string> enable=null;
        try{
            var frame=core.CallDevToolsProtocolMethodAsync("Page.getFrameTree","{}");
            enable=EnableInitialRetryCookieNetwork(core);
            var both=Task.WhenAll(frame,enable);
            if(await Task.WhenAny(both,Task.Delay(500))!=both){
                // Optional evidence must not stall normal navigation.
                ObserveLateFault(both);
                DisableInitialRetryNetwork(core,enable);
                return;
            }
            await both;
            if(p.view.IsDisposed||p.retryInitialUri==null){DisableInitialRetryNetwork(core);return;}
            var tree=json.Deserialize<RetryArgs>(await frame);
            var main=(RetryArgs)((RetryArgs)tree["frameTree"])["frame"];
            string frameId=RetryField(main,"id");
            if(String.IsNullOrEmpty(frameId)){DisableInitialRetryNetwork(core);return;}
            var proof=new InitialRetryEvidence{core=core,frame=frameId};
            p.retryEvidence=proof;
            proof.requests=core.GetDevToolsProtocolEventReceiver("Network.requestWillBeSent");
            proof.failures=core.GetDevToolsProtocolEventReceiver("Network.loadingFailed");
            proof.requestHandler=(sender,e)=>{
                if(p.retryEvidence!=proof||p.retryInitialUri==null)return;
                try{
                    var data=json.Deserialize<RetryArgs>(e.ParameterObjectAsJson);
                    if(RetryField(data,"type")!="Document"||RetryField(data,"frameId")!=proof.frame)return;
                    var request=(RetryArgs)data["request"];
                    Uri expected,actual;
                    if(!Uri.TryCreate(p.retryInitialUri,UriKind.Absolute,out expected)||
                        !Uri.TryCreate(RetryField(request,"url"),UriKind.Absolute,out actual)||!expected.Equals(actual))return;
                    if(RetryField(request,"method")!="GET"){ClearInitialRetry(p);return;}
                    if(data.ContainsKey("redirectResponse")){ClearInitialRetry(p);return;}
                    proof.request=RetryField(data,"requestId");
                    proof.error=null;
                }catch(Exception){}
            };
            proof.failureHandler=(sender,e)=>{
                if(p.retryEvidence!=proof||p.retryInitialUri==null||String.IsNullOrEmpty(proof.request))return;
                try{
                    var data=json.Deserialize<RetryArgs>(e.ParameterObjectAsJson);
                    object cancel;
                    if(RetryField(data,"type")=="Document"&&RetryField(data,"requestId")==proof.request&&
                        !(data.TryGetValue("canceled",out cancel)&&cancel is bool&&(bool)cancel))
                        proof.error=RetryField(data,"errorText");
                }catch(Exception){}
            };
            proof.requests.DevToolsProtocolEventReceived+=proof.requestHandler;
            proof.failures.DevToolsProtocolEventReceived+=proof.failureHandler;
        }catch(Exception){
            // Preserve the known native status path even if optional CDP fails.
            if(p.retryEvidence!=null)StopInitialRetryEvidence(p);
            else if(enable!=null)DisableInitialRetryNetwork(core,enable);
        }
    }
    void TrackInitialRetry(Page p,CoreWebView2NavigationStartingEventArgs e){
        if(p.retryInitialUri==null)return;
        Uri opened,requested;
        // Navigate(uri) is an explicit GET. Do not retry redirects, form/script
        // navigation, or a request that no longer matches that first URL.
        if(p.retryInitialNavigation!=0||p.committed||e.IsRedirected||
            !Uri.TryCreate(p.retryInitialUri,UriKind.Absolute,out opened)||
            !Uri.TryCreate(e.Uri,UriKind.Absolute,out requested)||!opened.Equals(requested)){
            ClearInitialRetry(p);return;
        }
        p.retryInitialNavigation=e.NavigationId;
    }
    static bool TransientInitialFailure(CoreWebView2WebErrorStatus status,InitialRetryEvidence proof){
        switch(status.ToString()){
            case "ServerUnreachable":case "Timeout":case "ConnectionAborted":
            case "ConnectionReset":case "Disconnected":case "CannotConnect":
            case "HostNameNotResolved":return true;
            case "Unknown":
                // Chromium often maps connection refusal to Unknown. Only an
                // exact initial main-frame GET's transport error may opt in.
                if(proof==null||String.IsNullOrEmpty(proof.request))return false;
                switch(proof.error){
                    case "net::ERR_CONNECTION_REFUSED":case "net::ERR_CONNECTION_RESET":
                    case "net::ERR_CONNECTION_ABORTED":case "net::ERR_CONNECTION_CLOSED":
                    case "net::ERR_CONNECTION_FAILED":case "net::ERR_INTERNET_DISCONNECTED":
                    case "net::ERR_NAME_NOT_RESOLVED":case "net::ERR_ADDRESS_UNREACHABLE":
                    case "net::ERR_NETWORK_CHANGED":case "net::ERR_TIMED_OUT":
                    case "net::ERR_CONNECTION_TIMED_OUT":return true;
                    default:return false;
                }
            default:return false;
        }
    }
    string OfferInitialRetry(Page p,bool keepPage,ulong navigation){
        // No committed document or transfer may be replaced. An offer is bound
        // to the failing page and one navigation, and never stored on disk.
        if(IsDisposed||Disposing||shellFailed||p.id<=0||!IsWeb(p.retryInitialUri)||
            p.committed||p.domainWarning!=null||p.domainCancelled||p.downloadNavigationKnown||
            p.downloadNavigation!=0||p.navigation!=navigation||p.retryInitialNavigation!=navigation)return "";
        Page live;
        if(keepPage&&(!pages.TryGetValue(p.id,out live)||!object.ReferenceEquals(live,p)||p.loading))return "";
        if(!keepPage&&pages.ContainsKey(p.id))return "";
        var offer=new AutomaticRetryOffer{token=Guid.NewGuid().ToString("N"),uri=p.retryInitialUri,page=keepPage?p:null,
            navigation=navigation,popup=p.popupCandidate,sourceTab=p.popupSourceTab,sourceOrigin=p.popupDownloadOrigin};
        ClearInitialRetry(p);
        autoRetryOffers[p.id]=offer;
        return offer.token;
    }
    void RetryBackgroundPage(int id,string token){
        AutomaticRetryOffer offer;
        if(id<=0||!autoRetryOffers.TryGetValue(id,out offer)||String.IsNullOrEmpty(token)||offer.token!=token){
            Send("backgroundRetryResult",new{tabId=id,token,started=false});return;
        }
        autoRetryOffers.Remove(id); // Consume before any new work, even if stale.
        Page p;
        pages.TryGetValue(id,out p);
        if(!object.ReferenceEquals(p,offer.page)||p!=null&&(p.navigation!=offer.navigation||p.loading||
            p.committed||p.view==null||p.view.IsDisposed||p.domainWarning!=null||p.domainCancelled||p.downloadNavigationKnown||p.downloadNavigation!=0||TransferNeedsView(id))){
            Send("backgroundRetryResult",new{tabId=id,token,started=false});return;
        }
        if(p!=null){
            pages.Remove(id);
            ForgetTranslation(id);
            if(!p.view.IsDisposed)p.view.Dispose();
        }
        Send("backgroundRetryResult",new{tabId=id,token,started=true});
        // A selected retry never reuses the background offer flag. Existing
        // automatic creation recovery also gets no second chance here.
        // Retain original popup download classification even though the shell
        // has already shown its failed tab; the second attempt has no offer.
        Open(id,offer.uri,offer.popup,offer.sourceTab,offer.sourceOrigin,1,false);
    }

    void NavigateTab(Page p,string uri){
        p.domainWarning=null;
        p.pending=uri;
        if(!p.loaded||p.view.IsDisposed)return;
        try {
            Resume(p);
            p.view.CoreWebView2.Navigate(uri);
        } catch(Exception) { FailTab(p,"renderer"); }
    }
    void ReloadTab(Page p){
        if(p.domainWarning!=null){NavigateTab(p,p.domainWarning.uri);return;}
        if(!p.loaded||p.view.IsDisposed)return;
        try {
            Resume(p);
            p.view.CoreWebView2.Reload();
        } catch(Exception) { FailTab(p,"renderer"); }
    }
    void FailTab(Page p,string kind){
        Page live;
        if(IsDisposed||Disposing||!pages.TryGetValue(p.id,out live)||
            !object.ReferenceEquals(live,p))return;
        ResetPageRendererProbe(p);
        pages.Remove(p.id);
        ForgetTranslation(p.id);
        if(!p.view.IsDisposed)p.view.Dispose();
        RecordIssue("Ошибка вкладки: "+kind);
        string retryToken=p.navigation==0?OfferInitialRetry(p,false,0):"";
        ClearInitialRetry(p);
        Send("pageError",new{tabId=p.id,kind,uri=p.pending,retryToken});
    }
}
