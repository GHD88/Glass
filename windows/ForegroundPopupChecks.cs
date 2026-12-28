#if TEST
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    int foregroundSlowResources, foregroundSlowCompleted;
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
        finally{foregroundSlowResources--;foregroundSlowCompleted++;deferral.Complete();Log("Mock slow image completed");}
    }
    static int RetryFixtureUnusedPort(){
        var socket=new TcpListener(IPAddress.Loopback,0);
        socket.Start();
        try{return ((IPEndPoint)socket.LocalEndpoint).Port;}
        finally{socket.Stop();}
    }
    int retryFixtureMainGets;
    async void RetryFixtureRespond(TcpClient socket){
        try{
            using(socket)
            using(var stream=socket.GetStream())
            using(var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true)){
                var lineJob=reader.ReadLineAsync();
                if(await Task.WhenAny(lineJob,Task.Delay(5000))!=lineJob)return;
                string first=await lineJob;
                if(String.IsNullOrEmpty(first))return;
                if(first.StartsWith("GET /glass-retry ",StringComparison.Ordinal))Interlocked.Increment(ref retryFixtureMainGets);
                for(int i=0;i<100;i++){
                    var row=reader.ReadLineAsync();
                    if(await Task.WhenAny(row,Task.Delay(5000))!=row)return;
                    if(String.IsNullOrEmpty(await row))break;
                }
                var content=Encoding.UTF8.GetBytes("<title>Recovered background</title><p>Recovered via GET</p>");
                var header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Length: "+content.Length+"\r\n\r\n");
                await stream.WriteAsync(header,0,header.Length);
                await stream.WriteAsync(content,0,content.Length);
            }
        }catch(Exception){}
    }
    async void RetryFixtureServe(TcpListener listener){
        try{
            while(true){var client=await listener.AcceptTcpClientAsync();RetryFixtureRespond(client);}
        }catch(SocketException){}catch(ObjectDisposedException){}
    }
    async Task BackgroundRetryFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        int port=RetryFixtureUnusedPort();
        string url="http://127.0.0.1:"+port+"/glass-retry";
        await Eval("dismiss();window.qaRetryOpener=activeTabId;window.qaRetryTab=createNewTab(false,"+jsQuote(url)+")");
        await WaitBackground("!!tabs.get(qaRetryTab)?.failure");
        int id=Int32.Parse(await Eval("qaRetryTab"));
        await AssertUI("Real connection failure stays in the background","activeTabId===qaRetryOpener&&typeof tabs.get(qaRetryTab).backgroundRetryToken==='string'");
        Check("Host granted one retry for failed initial GET",autoRetryOffers.ContainsKey(id)&&autoRetryOffers[id].uri==url);
        var original=pages[id];
        var server=new TcpListener(IPAddress.Loopback,port);
        server.Start();
        try{
            RetryFixtureServe(server);
            await Eval("switchToTab(qaRetryTab)");
            await WaitBackground("activeTabId===qaRetryTab&&!active().failure&&!active().isLoading&&active().title==='Recovered background'");
            Check("Native GET succeeded on selection",pages[id]!=original&&pages[id].committed&&!pages[id].loading&&retryFixtureMainGets==1&&!autoRetryOffers.ContainsKey(id));
            var committed=pages[id];
            await Eval("switchToTab(qaRetryOpener);switchToTab(qaRetryTab)");
            await Task.Delay(500);
            Check("Loaded page did not reload",pages[id]==committed&&retryFixtureMainGets==1);
        }finally{server.Stop();}
        await Eval("switchToTab(qaRetryOpener);window.qaSecondRetry=createNewTab(false,"+jsQuote("http://127.0.0.1:"+RetryFixtureUnusedPort()+"/glass-retry")+")");
        await WaitBackground("typeof tabs.get(qaSecondRetry)?.backgroundRetryToken==='string'");
        int second=Int32.Parse(await Eval("qaSecondRetry"));
        var failed=pages[second];
        await Eval("switchToTab(qaSecondRetry)");
        await WaitBackground("activeTabId===qaSecondRetry&&active().failure==='network'&&!active().backgroundRetryToken&&!active().backgroundRetryPending");
        Check("Failed retry is not offered again",pages[second]!=failed&&!autoRetryOffers.ContainsKey(second));
        var again=pages[second];
        await Eval("switchToTab(qaRetryOpener);switchToTab(qaSecondRetry)");
        await Task.Delay(500);
        Check("Second selection does not loop",pages[second]==again&&!autoRetryOffers.ContainsKey(second));
        Log("Background retry native fixture done");Close();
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
        await AssertUI("Ordinary target blank is selected before assets finish","active().isLoading&&tabs.size===qaCount+1&&!$('tab-'+activeTabId).arrival&&userTabEntries().map(([id])=>id).indexOf(activeTabId)===userTabEntries().map(([id])=>id).indexOf(qaForegroundParent)+1");
        Check("Slow resource has not completed at foreground selection",foregroundSlowCompleted==0);
        for(int i=0;i<50&&foregroundSlowResources==0;i++)await Task.Delay(100);
        Check("Mock slow resource actually starts and remains pending",foregroundSlowResources>0&&foregroundSlowCompleted==0);
        int selected=Int32.Parse(await Eval("activeTabId"));
        await MiddleClick(ui.CoreWebView2,ClickPoint("#tab-"+id+" [data-act=switch]"),"left");
        await AssertUI("Left click on existing tab selects it immediately","activeTabId===qaForegroundParent");
        for(int i=0;i<100&&pages[selected].loading;i++)await Task.Delay(100);
        await AssertUI("Delayed resources cannot steal focus back","activeTabId===qaForegroundParent");
        await Eval("window.qaCount=tabs.size;window.qaBackgroundBefore=new Set(tabs.keys())");
        await MiddleClick(core,ClickPoint("#blank"),"middle");
        await WaitBackground("tabs.size===qaCount+1");
        await Task.Delay(500);
        await AssertUI("Wheel-click stays background during document readiness","activeTabId===qaForegroundParent&&[...tabs].find(([id])=>!qaBackgroundBefore.has(id))[1].uri.endsWith('foreground-child.html')");
        int bg=Int32.Parse(await Eval("[...tabs.keys()].find(id=>!qaBackgroundBefore.has(id))"));
        Page backgroundPage=null;for(int i=0;i<250;i++){if(pages.TryGetValue(bg,out backgroundPage)&&!backgroundPage.loading&&backgroundPage.committed)break;await Task.Delay(100);}
        Check("Background tab actually loaded",backgroundPage!=null&&backgroundPage.committed&&!backgroundPage.loading);
        await AssertUI("Wheel-click stays background after full load","activeTabId===qaForegroundParent");
        await Eval("window.qaBgOrdinary=createNewTab(false,'https://sample.invalid/foreground-child.html')");
        int ordinary=Int32.Parse(await Eval("qaBgOrdinary"));Page ordinaryPage=null;
        bool parked=false;
        for(int i=0;i<120;i++){
            if(pages.TryGetValue(ordinary,out ordinaryPage)&&ordinaryPage.loading&&ordinaryPage.parkedPopup&&foregroundSlowResources>0){parked=true;break;}
            await Task.Delay(100);
        }
        Check("Fresh ordinary background controller loads while completely clipped",parked&&ordinaryPage.view.Visible&&ordinaryPage.view.Left<0&&ordinaryPage.view.Region!=null&&!ordinaryPage.view.TabStop);
        for(int i=0;i<250&&ordinaryPage.loading;i++)await Task.Delay(100);
        Check("Ordinary background navigation finished and parked controller was hidden",ordinaryPage.committed&&!ordinaryPage.loading&&!ordinaryPage.parkedPopup&&!ordinaryPage.view.Visible);
        await AssertUI("Ordinary new background tab does not steal focus","activeTabId===qaForegroundParent&&!tabs.get(qaBgOrdinary).failure&&!tabs.get(qaBgOrdinary).isLoading");
        await Eval("switchToTab(qaBgOrdinary)");
        await AssertUI("Switching to already loaded background tab needs no retry","activeTabId===qaBgOrdinary&&!active().failure&&!active().isLoading");
        Check("Same native controller remains",pages[ordinary]==ordinaryPage);
        await Eval("switchToTab(qaForegroundParent);closeTab(qaBgOrdinary,false)");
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
