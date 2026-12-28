#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    bool DownloadFlowFixtureResponse(CoreWebView2WebResourceRequestedEventArgs e,CoreWebView2Environment env){
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--download-flow-fixture")<0&&Array.IndexOf(Environment.GetCommandLineArgs(),"--download-history-reopen-fixture")<0)return false;
        Uri uri;
        if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out uri)||uri.Host!="download-fixture.invalid"&&uri.Host!="download-cdn.invalid")return false;
        if(uri.AbsolutePath=="/"&&uri.Host=="download-fixture.invalid"){var home=System.Text.Encoding.UTF8.GetBytes("<title>Source site</title>Source site fixture");e.Response=env.CreateWebResourceResponse(new MemoryStream(home),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n");return true;}
        if(uri.AbsolutePath=="/download-page.html"){
            byte[] html=File.ReadAllBytes(Path.Combine(Root,"testing","download-page.html"));
            e.Response=env.CreateWebResourceResponse(new MemoryStream(html),200,"OK","Content-Type: text/html; charset=utf-8\r\nContent-Length: "+html.Length+"\r\nCache-Control: no-store\r\n");
            Log("Fixture page response");return true;
        }
        Log("Fixture request "+uri.AbsolutePath);
        if(uri.AbsolutePath=="/asset-redirect"){
            e.Response=env.CreateWebResourceResponse(new MemoryStream(),302,"Found","Location: https://download-cdn.invalid/package.zip?token=fixture-only\r\nContent-Length: 0\r\n");return true;
        }
        var files=new[]{"package.zip","document.pdf.exe","ordinary.txt"};
        string name=uri.AbsolutePath.TrimStart('/');
        if(!files.Contains(name))return false;
        var bytes=System.Text.Encoding.ASCII.GetBytes("Glass test payload: inert, never executed");
        e.Response=env.CreateWebResourceResponse(new MemoryStream(bytes),200,"OK","Content-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\""+name+"\"\r\nContent-Length: "+bytes.Length+"\r\nCache-Control: no-store\r\n");return true;
    }
    async Task WaitTransfer(int count){
        for(int i=0;i<120;i++){if(downloads.Count>=count&&downloads.Values.Count(x=>x.op.State==CoreWebView2DownloadState.Completed)>=count)return;await Task.Delay(100);}
        foreach(var d in downloads.Values)Log("Transfer state "+d.op.State+" reason "+d.op.InterruptReason+" bytes "+d.op.BytesReceived);throw new InvalidOperationException("Download transfer wait: "+downloads.Count);
    }
    async Task CheckDownloadFlow(CoreWebView2 core,string selector,string button,int expectedCount,string name){
        await Eval("window.qaStart=activeTabId;window.qaTabCount=tabs.size;window.qaSource=active().uri;window.qaSawFocusChange=false;window.qaVisibleCount=userTabEntries().length;window.qaSawPopup=false");
        await MiddleClick(core,ClickPoint(selector),button);
        for(int i=0;i<100;i++){
            if(await Eval("activeTabId!==qaStart")=="true")await Eval("qaSawFocusChange=true");
            if(await Eval("userTabEntries().length!==qaVisibleCount||[...tabs].some(([id,t])=>t.popupIntent&&!!$('tab-'+id))")=="true")await Eval("qaSawPopup=true");
            if(downloads.Count>=expectedCount&&downloads.Values.Count(x=>x.op.State==CoreWebView2DownloadState.Completed)>=expectedCount&&await Eval("tabs.size===qaTabCount")=="true")break;
            await Task.Delay(100);
        }
        await WaitTransfer(expectedCount);
        await AssertUI(name,"!qaSawFocusChange&&!qaSawPopup&&userTabEntries().length===qaVisibleCount&&activeTabId===qaStart&&tabs.size===qaTabCount&&active().uri===qaSource&&!active().failure&&!active().isLoading");
        foreach(var d in downloads.Values){
            Check("Download data is intact",File.Exists(d.op.ResultFilePath)&&File.ReadAllText(d.op.ResultFilePath)=="Glass test payload: inert, never executed");
        }
    }
    async Task DownloadFlowFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        int historyBefore=Directory.Exists(DownloadHistoryRoot)?Directory.GetFiles(DownloadHistoryRoot,"*.json").Length:0;
        Check("Normal HTTPS installer has no duplicate prompt",!DownloadNeedsReview("Glass.exe","https://github.com/GHD88/Glass/releases/download/test/Glass.exe","https://github.com/GHD88/Glass/releases"));
        Check("Normal HTTPS archive",!DownloadNeedsReview("archive.zip","https://example.test/archive.zip","https://example.test/"));
        Check("Non-HTTPS installer review",DownloadNeedsReview("app.exe","http://example.test/app.exe","http://example.test/"));
        Check("Double extension always review",DownloadNeedsReview("document.pdf.exe","https://example.test/document.pdf.exe","https://example.test/"));
        Check("Bidi-spoof always review",DownloadNeedsReview("report\u202e.txt","https://example.test/report","https://example.test/"));
        Check("Script always review",DownloadNeedsReview("script.ps1","https://example.test/script.ps1","https://example.test/"));
        Check("Open-file safety classification preserved",Risky("app.exe")&&Risky("script.ps1")&&!Risky("document.pdf"));
        File.WriteAllText(Path.Combine(Root,"testing","download-page.html"),"<html><body style='font:20px Arial'><a id='direct' href='ordinary.txt'>Direct text</a><br><a id='popup' href='asset-redirect' target='_blank'>Redirect installer</a><br><a id='middle' href='ordinary.txt'>Middle download</a><br><a id='danger' href='document.pdf.exe' target='_blank'>Suspicious file</a></body></html>");
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}window.qaSite=createNewTab(true,'https://download-fixture.invalid/download-page.html?private=fixture-only#fragment')");
        int id=Int32.Parse(await Eval("qaSite"));Page page=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(id,out page)&&page.loaded&&!page.loading&&page.view.CoreWebView2.Source=="https://download-fixture.invalid/download-page.html?private=fixture-only#fragment")break;await Task.Delay(100);}
        Check("Download fixture page loaded",page!=null&&page.loaded&&page.committed);
        var c=page.view.CoreWebView2;
        await CheckDownloadFlow(c,"#direct","left",1,"Direct download preserves original tab");
        await CheckDownloadFlow(c,"#popup","left",2,"Redirect target blank download never focuses new tab");
        await CheckDownloadFlow(c,"#middle","middle",3,"Middle download leaves no empty tab");
        await Eval("window.qaStart=activeTabId;window.qaTabCount=tabs.size;window.qaSource=active().uri;window.qaSawFocusChange=false;window.qaVisibleCount=userTabEntries().length;window.qaSawPopup=false");
        await MiddleClick(c,ClickPoint("#danger"),"left");
        for(int i=0;i<70;i++){if(await Eval("activeTabId!==qaStart")=="true")await Eval("qaSawFocusChange=true");
            if(await Eval("userTabEntries().length!==qaVisibleCount||[...tabs].some(([id,t])=>t.popupIntent&&!!$('tab-'+id))")=="true")await Eval("qaSawPopup=true");await Task.Delay(100);}
        Check("Suspicious package not added to downloads",downloads.Count==3);
        Log("Cancel state "+await Eval("[qaSawFocusChange,activeTabId,qaStart,tabs.size,qaTabCount,active().uri===qaSource,!!active().failure]"));
        await AssertUI("Canceled high-risk link stays original","!qaSawFocusChange&&!qaSawPopup&&userTabEntries().length===qaVisibleCount&&activeTabId===qaStart&&tabs.size===qaTabCount&&active().uri===qaSource&&!active().failure");
        await Task.Delay(1200);
        Check("Detached download views released",detachedDownloads.Count==0);
        Check("Direct, middle and redirected download use source page origin",downloads.Values.All(d=>d.sourceOrigin=="https://download-fixture.invalid"));
        Check("Source origin sanitizer strips path/query/fragment and rejects credentials",DownloadOrigin("https://example.test:8443/path?q=private#token")=="https://example.test:8443"&&DownloadOrigin("https://user:pw@example.test/a")==""&&DownloadOrigin("file:///C:/Test")=="");
        testDownloadActions=true;
        await Eval("library('downloads')");
        await WaitBackground("transfers.length===3&&transfers.every(x=>x.complete&&!x.active)&&document.querySelectorAll('#files .transferComplete').length===3");
        // Mimic a missed completion event: the prior snapshot still says
        // active while the real native transfer is already complete.
        var stale=downloads.Values.First();stale.complete=false;stale.active=true;stale.observed=true;dirty=false;lastTransferPayload=null;
        await Eval("transfers[0].complete=false;transfers[0].active=true;transferList()");
        await WaitBackground("transfers.every(x=>x.complete&&!x.active)&&document.querySelectorAll('#files .transferComplete').length===3");
        Check("Active polling repairs missed completion event",stale.complete&&!stale.active);
        await AssertUI("Completed rows have compact actions","document.querySelectorAll('#files [data-act=downloadMenu]').length===3&&!document.querySelector('#files [data-act=openFile]')&&[...document.querySelectorAll('#files .transferComplete small')].every(x=>x.textContent.includes('Скачано'))");
        await Eval("document.querySelector('#files [data-act=downloadMenu]').click()");
        await AssertUI("Context menu contains source and file actions","document.querySelector('#files [data-act=openFile]:not(:disabled)')&&document.querySelector('#files [data-act=showFile]:not(:disabled)')&&document.querySelector('#files [data-act=visitDownloadSource]:not(:disabled)')&&document.querySelector('#files [data-act=forgetDownload]:not(:disabled)')?true:false");
        await Eval("act('escape')");
        await AssertUI("Escape closes only context menu and returns focus","libraryType==='downloads'&&!document.querySelector('#files .downloadActions')&&document.activeElement?.dataset.act==='downloadMenu'");
        await Eval("transfers=[];transferList();host('downloads')");
        await WaitBackground("transfers.length===3&&transfers.every(x=>x.complete)&&document.querySelectorAll('#files .transferComplete').length===3");
        await AssertUI("Explicit refresh recovers stale shell list","transfers.length===3&&transfers.every(x=>x.complete&&!x.active)");
        await Snapshot("DownloadsComplete",ui.CoreWebView2);
        await Eval("document.querySelector('#files [data-act=downloadMenu]').click();document.querySelector('#files [data-act=openFile]').click();document.querySelector('#files [data-act=downloadMenu]').click();document.querySelector('#files [data-act=showFile]').click()");
        await Task.Delay(350);
        string log=File.ReadAllText(Path.Combine(Root,"run.log"));
        Check("Open and reveal actions reach native handler",log.Contains("Requested openFile")&&log.Contains("Requested showFile"));
        int before=log.Split(new[]{"Requested openFile"},StringSplitOptions.None).Length;
        var point=json.Deserialize<double[]>(await Eval(ClickPoint("#files .transferComplete b")));
        var shell=ui.CoreWebView2;
        await shell.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button="left",buttons=1,clickCount=1}));
        await shell.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0],y=point[1],button="left",buttons=0,clickCount=1}));
        await shell.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button="left",buttons=1,clickCount=2}));
        await shell.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0],y=point[1],button="left",buttons=0,clickCount=2}));
        await Task.Delay(400);
        log=File.ReadAllText(Path.Combine(Root,"run.log"));
        Check("Double click opens once",log.Split(new[]{"Requested openFile"},StringSplitOptions.None).Length==before+1);
        await Eval("closeLibrary(false);act('recentFiles')");
        await WaitBackground("!!$('recentList')&&document.querySelectorAll('#recentList .transferComplete').length===3");
        await AssertUI("Recent download footer has folder and history","document.querySelector('.recentDownloadFooter [data-act=folder]').getAttribute('aria-label')==='Папка загрузок'&&document.querySelector('.recentDownloadFooter [data-act=downloads]').getAttribute('aria-label')==='История загрузок'&&document.querySelectorAll('#recentList [data-act=downloadMenu]').length===3");
        await Eval("document.querySelector('#recentList [data-act=downloadMenu]').click()");
        await AssertUI("Recent menu has source action","!!document.querySelector('#recentList [data-act=visitDownloadSource]:not(:disabled)')");
        await Eval("act('escape');document.querySelector('.recentDownloadFooter [data-act=downloads]').click()");
        await WaitBackground("libraryType==='downloads'");
        await Eval("document.querySelector('#files [data-act=downloadMenu]').click();document.querySelector('#files [data-act=visitDownloadSource]').click()");
        await WaitBackground("active().uri==='https://download-fixture.invalid/'&&!active().isLoading");
        await AssertUI("Visit source opens the original site, not redirected asset","active().uri==='https://download-fixture.invalid/'&&libraryType===''");
        Check("History record count respects private mode",Directory.Exists(DownloadHistoryRoot)?Directory.GetFiles(DownloadHistoryRoot,"*.json").Length==historyBefore+(incognito?0:3):incognito&&historyBefore==0);
        if(!incognito)Check("Persisted records contain only source origin",Directory.GetFiles(DownloadHistoryRoot,"*.json").All(f=>{byte[] bytes=ReadHistoryRecordBytes(f);bool legacy;string raw=DecodeHistory(bytes,Path.GetFileNameWithoutExtension(f),out legacy);return HistoryProtected(bytes)&&!legacy&&!System.Text.Encoding.UTF8.GetString(bytes).Contains("https://download-fixture.invalid")&&raw.Contains("https://download-fixture.invalid")&&!raw.Contains("fixture-only")&&!raw.Contains("download-cdn.invalid")&&!raw.Contains("download-page.html")&&!raw.Contains("#fragment");}));
        Log("Download flow fixture done");Close();
    }
}
#endif
