#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    int foregroundSlowResources;
    bool ForegroundPopupFixtureResponse(CoreWebView2WebResourceRequestedEventArgs e,CoreWebView2Environment env){
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--foreground-popup-fixture")<0||e.Request.Uri!="https://popup-fixture.invalid/slow-image.png")return false;
        foregroundSlowResources++;Log("Mock slow image started");
        var deferral=e.GetDeferral();
        CompleteSlowPopupResource(e,env,deferral);
        return true;
    }
    async void CompleteSlowPopupResource(CoreWebView2WebResourceRequestedEventArgs e,CoreWebView2Environment env,CoreWebView2Deferral deferral){
        try{
            await Task.Delay(6500);
            var pixel=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR1sAAAAASUVORK5CYII=");
            e.Response=env.CreateWebResourceResponse(new MemoryStream(pixel),200,"OK","Content-Type: image/png\r\nCache-Control: no-store\r\nContent-Length: "+pixel.Length+"\r\n");
        }catch(Exception){}
        finally{foregroundSlowResources--;deferral.Complete();Log("Mock slow image completed");}
    }
    async Task ForegroundPopupFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        File.WriteAllText(Path.Combine(DeviceRoot,"foreground-parent.html"),"<title>Foreground parent</title><a id='blank' href='foreground-child.html' target='_blank'>Open new tab</a><br><a id='direct' href='foreground-direct.html'>Open here</a>");
        File.WriteAllText(Path.Combine(DeviceRoot,"foreground-child.html"),"<title>Foreground child</title><h1>Real page</h1><img src='https://popup-fixture.invalid/slow-image.png'>");
        File.WriteAllText(Path.Combine(DeviceRoot,"foreground-direct.html"),"<title>Foreground direct</title>Direct");
        await Eval("dismiss();window.qaForegroundParent=createNewTab(true,'https://sample.invalid/foreground-parent.html')");
        int id=Int32.Parse(await Eval("qaForegroundParent"));Page p=null;
        for(int i=0;i<100;i++){if(pages.TryGetValue(id,out p)&&p.loaded&&p.committed)break;await Task.Delay(150);}
        Check("Parent page ready",p!=null&&p.committed&&shellPresented);
        var core=p.view.CoreWebView2;
        await Eval("window.qaCount=tabs.size");
        await MiddleClick(core,ClickPoint("#blank"),"left");
        bool waitFailed=false;
        try{await WaitBackground("activeTabId!==qaForegroundParent&&active().uri.endsWith('foreground-child.html')");}
        catch(InvalidOperationException){waitFailed=true;}
        if(waitFailed){
            Log("Shell tabs "+await Eval("[...tabs].map(([id,t])=>({id,uri:t.uri,popup:t.popupIntent,loading:t.isLoading,failure:t.failure}))"));
            foreach(var q in pages.Values){
                string source=(q.loaded&&!q.view.IsDisposed)?q.view.CoreWebView2.Source:"not loaded";
                Log("Native page "+q.id+" loaded="+q.loaded+" loading="+q.loading+" committed="+q.committed+" provisional="+q.provisionalPopup+" visible="+q.view.Visible+" nav="+q.navigation+" source="+source);
            }
            throw new InvalidOperationException("Foreground popup timed out");
        }
        await AssertUI("Ordinary target blank is selected before assets finish","active().isLoading&&tabs.size===qaCount+1");
        Check("Slow resource still pending at foreground selection",foregroundSlowResources>0);
        int selected=Int32.Parse(await Eval("activeTabId"));
        await MiddleClick(ui.CoreWebView2,ClickPoint("#tab-"+id+" [data-act=switch]"),"left");
        await AssertUI("Left click on existing tab selects it immediately","activeTabId===qaForegroundParent");
        for(int i=0;i<100&&pages[selected].loading;i++)await Task.Delay(100);
        await AssertUI("Delayed resources cannot steal focus back","activeTabId===qaForegroundParent");
        await Eval("window.qaCount=tabs.size");
        await MiddleClick(core,ClickPoint("#blank"),"middle");
        await WaitBackground("tabs.size===qaCount+1");
        await Task.Delay(500);
        await AssertUI("Wheel-click stays background during document readiness","activeTabId===qaForegroundParent&&[...tabs.values()].slice(-1)[0].uri.endsWith('foreground-child.html')");
        int bg=Int32.Parse(await Eval("[...tabs.keys()].slice(-1)[0]"));
        Page backgroundPage=null;for(int i=0;i<250;i++){if(pages.TryGetValue(bg,out backgroundPage)&&!backgroundPage.loading&&backgroundPage.committed)break;await Task.Delay(100);}
        Check("Background tab actually loaded",backgroundPage!=null&&backgroundPage.committed&&!backgroundPage.loading);
        await AssertUI("Wheel-click stays background after full load","activeTabId===qaForegroundParent");
        await MiddleClick(core,ClickPoint("#direct"),"left");
        await WaitBackground("activeTabId===qaForegroundParent&&active().uri.endsWith('foreground-direct.html')");
        await AssertUI("Ordinary same-tab link remains selected","activeTabId===qaForegroundParent&&tabs.size===qaCount+1");
        await Eval("act('home');pref.spaces[pref.space].quick=[{title:'Quick',uri:'https://sample.invalid/foreground-direct.html'}];drawHome()");
        await MiddleClick(ui.CoreWebView2,ClickPoint("#quick [data-act=quick]"),"left");
        await WaitBackground("activeTabId===qaForegroundParent&&active().uri.endsWith('foreground-direct.html')&&!active().home");
        await AssertUI("Left quick link opens active tab","activeTabId===qaForegroundParent");
        await Eval("window.qaFailureOpener=activeTabId;window.qaFailure=createNewTab(false);Object.assign(tabs.get(qaFailure),{home:false,uri:'https://sample.invalid/failed.html',popupIntent:{foreground:true,opener:qaFailureOpener}});handleDesktopEvent('pageError',{tabId:qaFailure,kind:'timeout',uri:'https://sample.invalid/failed.html'})");
        await AssertUI("Ordinary popup failure is selected and can be retried","activeTabId===qaFailure&&active().failure==='timeout'&&!active().popupIntent");
        await Eval("window.qaBackgroundFailure=createNewTab(false);Object.assign(tabs.get(qaBackgroundFailure),{home:false,uri:'https://sample.invalid/failed-middle.html',popupIntent:{foreground:false,opener:qaFailure}});handleDesktopEvent('pageError',{tabId:qaBackgroundFailure,kind:'timeout',uri:'https://sample.invalid/failed-middle.html'})");
        await AssertUI("Wheel-click failure stays background","activeTabId===qaFailure&&!tabs.get(qaBackgroundFailure).popupIntent");
        Log("Foreground popup fixture done");Close();
    }
}
#endif
