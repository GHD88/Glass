using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass{
    // Experimental per-target network cookie restriction. Never read or
    // rewrite Cookie/Set-Cookie. No CDP traffic at all for the default OFF
    // option, other than the existing initial retry evidence lease.
    sealed class CookiePrivacyGate{
        internal Page page;
        internal CoreWebView2 core;
        internal readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        internal string origin="";
        internal bool desired,applied,known=true,failed,busy,slow,cookieNetwork,retryNetwork,reloadNeeded,navigationPrepared;
        internal ulong navigation;
        internal TaskCompletionSource<bool> work;
        internal string lastStatus,lastOrigin;
    }
    readonly Dictionary<CoreWebView2,CookiePrivacyGate> cookieGates=new Dictionary<CoreWebView2,CookiePrivacyGate>();
    readonly HashSet<string> cookieCompatibility=new HashSet<string>(StringComparer.Ordinal);
    bool cookiePrivacyEnabled;
    static string CookiePrivacyOrigin(string value){
        Uri u;
        if(String.IsNullOrEmpty(value)||value.Length>8192||!Uri.TryCreate(value,UriKind.Absolute,out u)||
            (u.Scheme!="https"&&u.Scheme!="http")||String.IsNullOrEmpty(u.Host)||!String.IsNullOrEmpty(u.UserInfo))return "";
        // Exact scheme/host/port, not last-two-label approximation. Chromium
        // itself owns schemeful-site and public suffix classification.
        string host=u.IdnHost.ToLowerInvariant();
        if(u.HostNameType==UriHostNameType.IPv6&&!host.StartsWith("["))host="["+host+"]";
        return u.Scheme+"://"+host+(u.IsDefaultPort?"":":"+u.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    bool CookieGateLive(CookiePrivacyGate g){
        CookiePrivacyGate live;
        return g!=null&&!IsDisposed&&!Disposing&&!g.page.view.IsDisposed&&cookieGates.TryGetValue(g.core,out live)&&object.ReferenceEquals(g,live);
    }
    bool CookiePrivacyWanted(string origin){return cookiePrivacyEnabled&&origin.Length>0&&!cookieCompatibility.Contains(origin);}
    string CookiePrivacyStatus(CookiePrivacyGate g){
        if(g.busy)return g.slow?"timeout":"pending";
        if(g.failed||!g.known)return g.desired?"unsupported":"off-unconfirmed";
        if(!cookiePrivacyEnabled)return g.reloadNeeded?"off-reload":"off";
        if(g.origin.Length==0)return "unknown";
        if(g.reloadNeeded||g.applied!=g.desired)return "reload";
        return g.desired?"restricted":"exception";
    }
    void ReportCookiePrivacy(CookiePrivacyGate g){
        if(!CookieGateLive(g)||(!cookiePrivacyEnabled&&!g.cookieNetwork&&!g.busy&&!g.reloadNeeded&&g.lastStatus==null))return;
        string status=CookiePrivacyStatus(g);
        if(g.lastStatus==status&&g.lastOrigin==g.origin)return;
        g.lastStatus=status;g.lastOrigin=g.origin;
        Send("cookiePrivacyState",new{tabId=g.page.id,origin=g.origin,status});
    }
    void ApplyCookiePrivacyOptions(Args a){
        object raw;
        bool enabled=a.TryGetValue("cookieRestriction",out raw)&&raw is bool&&(bool)raw;
        var list=new HashSet<string>(StringComparer.Ordinal);
        object items;
        if(a.TryGetValue("cookieCompatibility",out items)&&items is System.Collections.ArrayList)
            foreach(var item in (System.Collections.ArrayList)items){
                var origin=CookiePrivacyOrigin(item as string);
                if(origin.Length>0)list.Add(origin);
                if(list.Count>=200)break;
            }
        if(enabled==cookiePrivacyEnabled&&cookieCompatibility.SetEquals(list))return;
        cookiePrivacyEnabled=enabled;cookieCompatibility.Clear();foreach(var origin in list)cookieCompatibility.Add(origin);
        foreach(var g in cookieGates.Values.ToArray()){
            if(!CookieGateLive(g))continue;
            QueueCookiePrivacy(g,CookiePrivacyWanted(g.origin));
            ReportCookiePrivacy(g);
        }
    }
    void AttachCookiePrivacy(Page p,CoreWebView2 core){
        if(p.id<1)return; // separate embedded assistant views are not advertised as covered
        var g=new CookiePrivacyGate{page=p,core=core,origin=CookiePrivacyOrigin(p.pending)};
        cookieGates.Add(core,g);
        p.view.Disposed+=delegate{cookieGates.Remove(core);};
    }
    void CookiePrivacyNavigationStarting(Page p,CoreWebView2 core,CoreWebView2NavigationStartingEventArgs e){
        CookiePrivacyGate g;
        // The native navigation owner invokes this only after external URI,
        // suspicious-domain and privacy-surface checks have allowed it.
        if(e.Cancel||!cookieGates.TryGetValue(core,out g)||!CookieGateLive(g)||g.page!=p)return;
        g.origin=CookiePrivacyOrigin(e.Uri);
        bool wanted=CookiePrivacyWanted(g.origin);
        g.navigation=e.NavigationId;
        // Do not cancel/replay a navigation (POST, redirect or auth).
        // If command acknowledgement was not already present, the
        // current document is not advertised as covered until a reload.
        g.navigationPrepared=!g.busy&&!g.failed&&g.known&&g.applied==wanted;
        if(cookiePrivacyEnabled&&!g.navigationPrepared)g.reloadNeeded=true;
        QueueCookiePrivacy(g,wanted);
        ReportCookiePrivacy(g);
    }
    void CookiePrivacyNavigationCompleted(Page p,CoreWebView2 core,CoreWebView2NavigationCompletedEventArgs e){
        CookiePrivacyGate g;
        if(!cookieGates.TryGetValue(core,out g)||!CookieGateLive(g)||g.page!=p||g.navigation!=e.NavigationId)return;
        string actual;
        try{actual=CookiePrivacyOrigin(core.Source);}catch(Exception){return;}
        if(actual!=g.origin){
            g.origin=actual;g.navigationPrepared=false;
            if(cookiePrivacyEnabled)g.reloadNeeded=true;
            QueueCookiePrivacy(g,CookiePrivacyWanted(actual));
        }else if(e.IsSuccess&&g.navigationPrepared&&!g.busy&&!g.failed&&g.known&&g.applied==g.desired){
            g.reloadNeeded=false;
        }
        if(e.IsSuccess&&cookiePrivacyEnabled&&g.desired&&g.reloadNeeded&&!g.navigationPrepared&&foreground.Contains(p.id))
            Note("Для этой страницы настройка cookie вступит в силу после обновления");
        ReportCookiePrivacy(g);
    }
    Task<bool> QueueCookiePrivacy(CookiePrivacyGate g,bool wanted,bool retry=false){
        if(!CookieGateLive(g))return Task.FromResult(false);
        bool changed=g.desired!=wanted;
        if(changed){
            g.desired=wanted;g.reloadNeeded=true;g.navigationPrepared=false;g.failed=false;
        }
        if(g.busy){ReportCookiePrivacy(g);return g.work.Task;}
        if(!changed&&!retry&&(g.failed||g.known&&g.applied==wanted)){
            ReportCookiePrivacy(g);return Task.FromResult(!g.failed);
        }
        // A no-op when the default remains OFF. Retry only on explicit
        // user action or a mode/origin change, not every request or frame.
        if(!wanted&&g.known&&!g.applied&&!g.cookieNetwork){
            g.failed=false;ReportCookiePrivacy(g);return Task.FromResult(true);
        }
        g.busy=true;g.slow=false;g.failed=false;
        var done=new TaskCompletionSource<bool>();
        g.work=done;
        RunCookiePrivacy(g,done);
        ObserveCookiePrivacyDelay(g,done);
        ReportCookiePrivacy(g);
        return done.Task;
    }
    async void ObserveCookiePrivacyDelay(CookiePrivacyGate g,TaskCompletionSource<bool> done){
        if(await Task.WhenAny(done.Task,Task.Delay(2000))==done.Task)return;
        if(CookieGateLive(g)&&object.ReferenceEquals(g.work,done)&&g.busy){
            g.slow=true;ReportCookiePrivacy(g);
        }
    }
    static string CookieControlArguments(bool enabled){
        return enabled?"{\"enableThirdPartyCookieRestriction\":true,\"disableThirdPartyCookieMetadata\":true,\"disableThirdPartyCookieHeuristics\":true}":
            "{\"enableThirdPartyCookieRestriction\":false,\"disableThirdPartyCookieMetadata\":false,\"disableThirdPartyCookieHeuristics\":false}";
    }
    async Task ReleaseCookieNetworkLocked(CookiePrivacyGate g){
        if(!g.cookieNetwork)return;
        // Initial background recovery shares this network domain. Revert
        // cookie controls only while its evidence handlers still need it.
        if(g.retryNetwork)await g.core.CallDevToolsProtocolMethodAsync("Network.setCookieControls",CookieControlArguments(false));
        else await g.core.CallDevToolsProtocolMethodAsync("Network.disable","{}");
        g.cookieNetwork=false;g.applied=false;g.known=true;
    }
    async void RunCookiePrivacy(CookiePrivacyGate g,TaskCompletionSource<bool> done){
        bool success=false;
        try{
            while(CookieGateLive(g)){
                bool target=g.desired;
                await g.serial.WaitAsync();
                try{
                    if(!CookieGateLive(g))return;
                    // Re-read after the gate: another input may have changed
                    // the target while initial network recovery was in flight.
                    target=g.desired;
                    try{
                        if(target){
                            if(!g.cookieNetwork){
                                g.cookieNetwork=true;
                                await g.core.CallDevToolsProtocolMethodAsync("Network.enable","{}");
                            }
                            await g.core.CallDevToolsProtocolMethodAsync("Network.setCookieControls",CookieControlArguments(true));
                            g.applied=true;g.known=true;
                        }else{
                            await ReleaseCookieNetworkLocked(g);
                            g.applied=false;g.known=true;
                        }
                        g.failed=false;
                    }catch(Exception){g.known=false;g.failed=true;}
                    // Release an acquired domain on rejected experimental
                    // commands; C# 5 requires await outside catch/finally.
                    if(g.failed&&CookieGateLive(g))try{await ReleaseCookieNetworkLocked(g);}catch(Exception){}
                }finally{g.serial.Release();}
                if(g.desired!=target)continue;
                success=!g.failed&&g.known&&g.applied==g.desired;break;
            }
        }finally{
            g.busy=false;g.slow=false;
            done.TrySetResult(success);
            ReportCookiePrivacy(g);
        }
    }
    async Task PrepareInitialCookiePrivacy(Page p,CoreWebView2 core){
        CookiePrivacyGate g;
        if(!cookiePrivacyEnabled||!cookieGates.TryGetValue(core,out g)||!CookieGateLive(g))return;
        g.origin=CookiePrivacyOrigin(p.pending);
        var work=QueueCookiePrivacy(g,CookiePrivacyWanted(g.origin));
        await Task.WhenAny(work,Task.Delay(750)); // do not stall navigation forever
    }
    async void ReloadCookiePrivacy(Page p,Args a){
        if(p==null||p.id<1||!p.loaded||p.loading||p.view.IsDisposed){Note("Дождитесь загрузки веб-вкладки");return;}
        var core=p.view.CoreWebView2;CookiePrivacyGate g;
        if(!cookieGates.TryGetValue(core,out g)||!CookieGateLive(g))return;
        string origin=CookiePrivacyOrigin(core.Source),expected=ArcString(a,"origin",2048);
        if(origin.Length==0||origin!=expected)return;
        ulong navigation=p.navigation;
        g.origin=origin;
        var task=QueueCookiePrivacy(g,CookiePrivacyWanted(origin),true);
        if(await Task.WhenAny(task,Task.Delay(2500))!=task||!await task){
            Note("Не удалось подтвердить режим cookie. Можно открыть новую вкладку или выключить эксперимент.");
            return;
        }
        if(!CookieGateLive(g)||p.navigation!=navigation||p.loading||CookiePrivacyOrigin(core.Source)!=origin)return;
        ReloadTab(p); // explicit user button; never auto-reload a document or form
    }
    async Task<string> EnableInitialRetryCookieNetwork(CoreWebView2 core){
        CookiePrivacyGate g;
        if(!cookieGates.TryGetValue(core,out g))return await core.CallDevToolsProtocolMethodAsync("Network.enable","{}");
        g.retryNetwork=true;
        await g.serial.WaitAsync();
        try{return await core.CallDevToolsProtocolMethodAsync("Network.enable","{}");}
        finally{g.serial.Release();}
    }
    async Task DisableInitialRetryCookieNetwork(CoreWebView2 core,Task enabling){
        if(enabling!=null)try{await enabling;}catch(Exception){}
        CookiePrivacyGate g;
        if(!cookieGates.TryGetValue(core,out g)){
            try{await core.CallDevToolsProtocolMethodAsync("Network.disable","{}");}catch(Exception){}
            return;
        }
        g.retryNetwork=false;
        await g.serial.WaitAsync();
        try{
            if(CookieGateLive(g)){
                if(g.failed&&g.cookieNetwork&&!g.busy)
                    await ReleaseCookieNetworkLocked(g);
                else if(!g.cookieNetwork&&(!g.desired||g.failed))
                    await core.CallDevToolsProtocolMethodAsync("Network.disable","{}");
            }
        }catch(Exception){}
        finally{g.serial.Release();}
    }
}
