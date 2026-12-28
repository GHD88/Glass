using System;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    sealed class DomainWarningRequest {
        public string id,uri,host,source;
        public ulong navigation;
        public DateTime expires;
    }
    bool domainProtection=true,domainProtectionSetup;
    bool? domainSmartScreenRequested;
    Timer domainRefreshTimer;
    void ConfigureDomainProtection(Args args){
        domainProtection=!args.ContainsKey("enabled")||!(args["enabled"] is bool)|| (bool)args["enabled"];
        if(!domainProtectionSetup){
            domainProtectionSetup=true;
            domainRefreshTimer=new Timer{Interval=(int)GlassDomainList.RefreshInterval.TotalMilliseconds};
            domainRefreshTimer.Tick+=delegate{RefreshDomainStatus();};
            Activated+=delegate{if(!incognito&&domainProtection)RefreshDomainStatus();};
            FormClosing+=delegate{if(domainRefreshTimer!=null){domainRefreshTimer.Stop();domainRefreshTimer.Dispose();domainRefreshTimer=null;}};
        }
        if(domainRefreshTimer!=null){if(domainProtection&&!incognito)domainRefreshTimer.Start();else domainRefreshTimer.Stop();}
        RefreshDomainStatus();
    }
    async void RefreshDomainStatus(){
        if(IsDisposed||Disposing)return;
        Send("domainReputationStatus",GlassDomainList.Status(domainProtection,domainSmartScreenRequested));
#if !TEST
        // Private mode never starts a fetch. No background startup or hidden
        // proxy, no blocking on navigation; the regular shell refreshes a fixed list.
        if(domainProtection&&!incognito&&ready&&ModeActive&&!FrameIconic()&&surface.Visible)
            await GlassDomainList.Refresh(Root,DeviceRoot);
#endif
        if(!IsDisposed&&!Disposing)Send("domainReputationStatus",GlassDomainList.Status(domainProtection,domainSmartScreenRequested));
    }
    void AttachDomainFrames(Page p,CoreWebView2 core){
        // Prevent known listed sites from appearing inside another site's
        // frame. No heuristic blocking, no prompt per frame, no lookup or
        // catch-all resource interception. Top-level decisions stay separate.
        core.FrameNavigationStarting+=(sender,e)=>{
            if(!domainProtection)return;
            Page live;
            if(!pages.TryGetValue(p.id,out live)||!ReferenceEquals(live,p)){e.Cancel=true;return;}
            if(GlassDomainList.MatchDetail(e.Uri)!=null)e.Cancel=true;
        };
    }
    bool BlockDomainNavigation(Page p,CoreWebView2NavigationStartingEventArgs e){
        // While a warning is open, a previous document cannot redirect itself
        // out of the interstitial. Only a new browser navigation/decision clears it.
        if(p.domainWarning!=null){e.Cancel=true;return true;}
        if(p.domainPermit!=null){
            string permit=p.domainPermit;p.domainPermit=null;
            if(String.Equals(permit,e.Uri,StringComparison.Ordinal))return false;
        }
        if(!domainProtection)return false;
        var listed=GlassDomainList.MatchDetail(e.Uri);
        if(listed==null)return false;
        e.Cancel=true; // Before WebView2 sends the top-level request.
        p.domainCancelled=true;p.domainCancelledNavigation=e.NavigationId;
        p.pending=e.Uri;p.loading=false;p.navigation=e.NavigationId;p.status=0;
        if(p.id<=0){
            // Embedded assistant panes do not use the normal tab interstitial.
            Note("Переход остановлен: домен есть в списке предупреждений "+listed.Source+" ("+listed.Host+").");
            Send(6,new{tabId=p.id,uri=p.committedUri??"",title=p.committedTitle??"",canGoBack=false,canGoForward=false,isLoading=false,status=0});
            return true;
        }
        var warning=new DomainWarningRequest{
            id=Guid.NewGuid().ToString("N"),uri=e.Uri,host=GlassDomainList.HostOf(e.Uri),source=listed.Source,
            navigation=e.NavigationId,expires=DateTime.UtcNow.AddMinutes(5)
        };
        p.domainWarning=warning;
        p.view.Visible=false;
        if(p.provisionalPopup){p.provisionalPopup=false;Send("popupReady",new{tabId=p.id});}
        Send("domainReputationWarning",new{tabId=p.id,request=warning.id,uri=warning.uri,host=warning.host,source=warning.source});
        return true;
    }
    void CompleteDomainDecision(Page p,Args args){
        var warning=p==null?null:p.domainWarning;
        if(warning==null||!args.ContainsKey("request")||!(args["request"] is string)||
            !String.Equals(warning.id,(string)args["request"],StringComparison.Ordinal))return;
        if(!ready||!shellPresented||shellFailed||!ModeActive||FrameIconic()||p.view.IsDisposed||
            p.navigation!=warning.navigation||p.pending!=warning.uri)return;
        bool allow=args.ContainsKey("allow")&&args["allow"] is bool&&(bool)args["allow"];
        if(allow&&DateTime.UtcNow>warning.expires){Note("Предупреждение устарело. Проверьте адрес заново.");return;}
        p.domainWarning=null; // Consume before executing. No permanent domain exception.
        if(!allow)return;
        p.domainPermit=warning.uri;
        NavigateTab(p,warning.uri);
    }
}
