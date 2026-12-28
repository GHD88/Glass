#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task WaitPrivacySite(Page p,CoreWebView2 core,string uri,ulong old){
        for(int i=0;i<180;i++){
            if(!p.loading&&p.committed&&p.navigation!=old&&core.Source==uri&&p.completedNavigation==p.navigation&&
                await core.ExecuteScriptAsync("document.readyState==='complete'")=="true")return;
            await Task.Delay(100);
        }
        Check("Privacy navigation completed",false);
    }
    async Task CheckPrivacyDocument(CoreWebView2 core,bool restricted,string label){
        string actual=await core.ExecuteScriptAsync("JSON.stringify([!!window.qaExecuted,!!window.qaRtcApi,!!document.querySelector('#qaFrame').contentWindow.qaExecuted,!!document.querySelector('#qaFrame').contentWindow.qaRtcApi])");
        string expected=restricted?"[false,false,false,false]":"[true,true,true,true]";
        Check(label+" native script setting",core.Settings.IsScriptEnabled!=restricted);
        Check(label+" main and same-origin iframe script marker / WebRTC API attempt",json.Deserialize<string>(actual)==expected);
    }
    async Task SelectPrivacyEntry(CoreWebView2 core,string label,bool confirm){
        privacySurfaceFixtureConfirm=()=>confirm;
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");
        await WaitContext();
        var item=contextMenu.menu.Items.Cast<ToolStripItem>().SingleOrDefault(x=>x.Text==label);
        Check("Native site menu exposes current JavaScript mode",item!=null&&item.Enabled);
        item.PerformClick();
        for(int i=0;i<80&&contextMenu!=null;i++)await Task.Delay(80);
        await Task.Delay(300);
        Check("Native menu closes before changing JavaScript mode",contextMenu==null);
    }
    async Task PrivacySurfaceFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Rules use exact scheme host port",PrivacySurfaceOrigin("https://SAMPLE.invalid/x?q=1")=="https://sample.invalid"&&
            PrivacySurfaceOrigin("http://sample.invalid")!="https://sample.invalid"&&
            PrivacySurfaceOrigin("https://sample.invalid:8443")!="https://sample.invalid"&&
            PrivacySurfaceOrigin("https://user@sample.invalid/")==null&&PrivacySurfaceOrigin("file:///C:/test")==null);
        const string page="https://sample.invalid/privacy-main.html",other="https://sample-frame.invalid/privacy-main.html";
        // Script marker only: no ICE, candidates, local IP, camera or microphone.
        const string script="<script>window.qaExecuted=true;window.qaRtcApi=typeof RTCPeerConnection==='function';</script>";
        File.WriteAllText(Path.Combine(DeviceRoot,"privacy-frame.html"),"<!doctype html><title>Frame</title>"+script);
        File.WriteAllText(Path.Combine(DeviceRoot,"privacy-main.html"),"<!doctype html><title>Privacy fixture</title><div id=qaPlain style='height:140px;padding:20px'>Synthetic public page</div><iframe id=qaFrame src='privacy-frame.html'></iframe>"+script);
        TopMost=true;Activate();Size=new System.Drawing.Size(1100,800);
        await Eval("dismiss();window.qaPrivacy=createNewTab(true,'"+page+"')");
        int id=Int32.Parse(await Eval("qaPrivacy"));Page p=null;
        for(int i=0;i<180;i++){if(pages.TryGetValue(id,out p)&&p.loaded&&p.view.Visible&&!p.loading&&p.committed)break;await Task.Delay(100);}
        Check("Synthetic page opened",p!=null&&p.committed&&p.view.Visible);
        var core=p.view.CoreWebView2;
        await WaitPrivacySite(p,core,page,0);
        await CheckPrivacyDocument(core,false,"Default");
        await SelectPrivacyEntry(core,"Без JavaScript и сторонних встраиваний",false);
        Check("Declined opt-in remains normal",!PrivacySurfaceRestricted(p,page)&&core.Settings.IsScriptEnabled);
        ulong old=p.navigation;
        await SelectPrivacyEntry(core,"Без JavaScript и сторонних встраиваний",true);
        await WaitPrivacySite(p,core,page,old);
        Check("Rule targeted only selected origin",PrivacySurfaceRestricted(p,page)&&!PrivacySurfaceRestricted(p,other));
        await CheckPrivacyDocument(core,true,"Opt-in");
        // New same origin document and reload remain restricted.
        old=p.navigation;core.Navigate(page+"?next=1");await WaitPrivacySite(p,core,page+"?next=1",old);
        await CheckPrivacyDocument(core,true,"Same origin");
        old=p.navigation;core.Reload();await WaitPrivacySite(p,core,page+"?next=1",old);
        await CheckPrivacyDocument(core,true,"Reload");
        old=p.navigation;core.Navigate(other);await WaitPrivacySite(p,core,other,old);
        await CheckPrivacyDocument(core,false,"Other origin");
        old=p.navigation;core.Navigate(page);await WaitPrivacySite(p,core,page,old);
        await CheckPrivacyDocument(core,true,"Return to selected origin");
        old=p.navigation;
        await SelectPrivacyEntry(core,"Разрешить скрипты и встраивания",true);
        await WaitPrivacySite(p,core,page,old);
        await CheckPrivacyDocument(core,false,"Restored");
        Check("Rule removed",!PrivacySurfaceRestricted(p,page));
        Check("Shell remains script-enabled",ui.CoreWebView2.Settings.IsScriptEnabled&&await Eval("typeof active==='function'")=="true");
        // Cross-origin frame script is observed only through the host-side API.
        string cross="https://sample.invalid/privacy-cross-main.html";
        File.WriteAllText(Path.Combine(DeviceRoot,"privacy-cross-main.html"),"<!doctype html><title>Cross frame fixture</title><div id=qaPlain style='height:140px;padding:20px'>Synthetic cross frame page</div><iframe name=qaCross src='https://sample-frame.invalid/privacy-frame.html'></iframe>"+script);
        CoreWebView2Frame crossFrame=null;
        core.FrameCreated+=(sender,e)=>{crossFrame=e.Frame;};
        old=p.navigation;core.Navigate(cross);await WaitPrivacySite(p,core,cross,old);
        Check("Cross-origin frame created",crossFrame!=null&&crossFrame.IsDestroyed()==0);
        Check("Cross-origin frame ordinary script runs",await crossFrame.ExecuteScriptAsync("!!window.qaExecuted")=="true");
        bool crossCanceled=false;
        core.FrameNavigationStarting+=(sender,e)=>{if(e.Uri=="https://sample-frame.invalid/privacy-frame.html"&&e.Cancel)crossCanceled=true;};
        old=p.navigation;crossFrame=null;
        await SelectPrivacyEntry(core,"Без JavaScript и сторонних встраиваний",true);await WaitPrivacySite(p,core,cross,old);
        Check("Restricted main script blocked",await core.ExecuteScriptAsync("!!window.qaExecuted")=="false");
        Check("Cross-origin frame navigation canceled by native event",crossCanceled);
        string crossMarker=null;
        if(crossFrame!=null&&crossFrame.IsDestroyed()==0)try{crossMarker=await crossFrame.ExecuteScriptAsync("!!window.qaExecuted");}catch{}
        Check("Canceled cross-origin frame never runs its script",crossMarker!="true");
        // Synthetic HTTPS responses, intercepted before network. A restricted
        // origin redirects to a different unrestricted origin and back.
        const string originA="https://privacy-a.invalid",originB="https://privacy-b.invalid";
        foreach(string host in new[]{originA,originB})core.AddWebResourceRequestedFilter(host+"/*",CoreWebView2WebResourceContext.Document);
        core.WebResourceRequested+=(sender,e)=>{
            var u=new Uri(e.Request.Uri);
            if(u.Host!="privacy-a.invalid"&&u.Host!="privacy-b.invalid")return;
            if(u.AbsolutePath=="/redirect"){
                string destination=u.Host=="privacy-a.invalid"?originB:originA;
                e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(),302,"Found","Location: "+destination+"/main\r\nCache-Control: no-store\r\nContent-Length: 0\r\n");
            }else{
                var body=System.Text.Encoding.UTF8.GetBytes("<!doctype html><title>Redirect fixture</title><div id=qaPlain style='height:140px;padding:20px'>Synthetic redirect site</div>"+script);
                e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(body),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n");
            }
        };
        old=p.navigation;core.Navigate(originA+"/main");await WaitPrivacySite(p,core,originA+"/main",old);
        old=p.navigation;await SelectPrivacyEntry(core,"Без JavaScript и сторонних встраиваний",true);await WaitPrivacySite(p,core,originA+"/main",old);
        Check("Synthetic redirect source restricted",await core.ExecuteScriptAsync("!!window.qaExecuted")=="false");
        old=p.navigation;core.Navigate(originA+"/redirect");await WaitPrivacySite(p,core,originB+"/main",old);
        Check("Redirect to unrestricted origin restores JavaScript",core.Settings.IsScriptEnabled&&await core.ExecuteScriptAsync("!!window.qaExecuted")=="true");
        old=p.navigation;core.Navigate(originB+"/redirect");await WaitPrivacySite(p,core,originA+"/main",old);
        Check("Redirect to restricted origin blocks JavaScript",!core.Settings.IsScriptEnabled&&await core.ExecuteScriptAsync("!!window.qaExecuted")=="false");
        privacySurfaceFixtureConfirm=null;
        Log("PASS Privacy surface fixture");Close();
    }
}
#endif
