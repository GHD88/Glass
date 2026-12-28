using System;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    // WebView2 exposes the target name, not Chromium's new-tab disposition.
    // Convert trusted middle clicks into a normal user-initiated new-window
    // request with a per-view name. No web-message or host-object access.
    async Task<string> AttachBackgroundLinks(CoreWebView2 core){
        string marker="GlassBackground_"+Guid.NewGuid().ToString("N");
        string script=@"(()=>{
            const marker=__MARKER__,openWindow=window.open.bind(window);
            window.addEventListener('auxclick',e=>{
                if(!e.isTrusted||e.button!==1||e.defaultPrevented)return;
                const a=e.composedPath().find(x=>x instanceof Element&&x.matches('a[href],area[href]'));
                if(!a||a.hasAttribute('download'))return;
                let href;try{href=new URL(a.getAttribute('href'),document.baseURI)}catch{return}
                if(href.protocol!=='https:'&&href.protocol!=='http:')return;
                e.preventDefault();
                openWindow(href.href,marker);
            },true);
        })()".Replace("__MARKER__",json.Serialize(marker));
        try{await core.AddScriptToExecuteOnDocumentCreatedAsync(script);}
        catch(Exception error){System.Diagnostics.Debug.WriteLine(error);return null;}
        return marker;
    }
    void HandleLinkPopup(CoreWebView2NewWindowRequestedEventArgs e,string marker,CoreWebView2 core,Page source=null){
        e.Handled=true;
        if(!e.IsUserInitiated)return;
        if(!IsWeb(e.Uri)){
            // NewWindowRequested exposes the actual initiating frame on current
            // runtimes. Never substitute the top-level site's identity for it.
            try{
                var frame=e.OriginalSourceFrameInfo;
                if(frame!=null&&(frame.FrameKind==CoreWebView2FrameKind.MainFrame||frame.FrameKind==CoreWebView2FrameKind.Iframe))
                    QueueExternalApp(e.Uri,frame.Source,true,false,core);
            }catch(NotImplementedException){}catch(System.Runtime.InteropServices.COMException){}
            return;
        }
        bool background=marker!=null&&String.Equals(e.Name,marker,StringComparison.Ordinal);
#if TEST
        Log("Popup background="+background+" initiated="+e.IsUserInitiated);
#endif
        // Capture the original page origin before the target navigation or redirect.
        string downloadOrigin=DownloadOrigin(source!=null&&source.committed?source.committedUri:core.Source);
        Send("popup",new{uri=e.Uri,background,sourceTab=source==null?0:source.id,downloadOrigin});
    }
}
