#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task SiteNotificationsFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Canonical origin rejects credential and insecure arbitrary sites",NoticeOrigin("https://a@b.invalid/")==""&&NoticeOrigin("http://x.invalid/")==""&&NoticeOrigin("https://sample.invalid/x")=="https://sample.invalid");
        Check("Bidi/control spoofing stripped",NoticeText("A\u202eB\nC\u0001",20)=="AB C");
        Directory.CreateDirectory(Path.Combine(Root,"testing"));
        File.WriteAllText(Path.Combine(Root,"testing","notice.html"),"<html><head><title>Notification fixture</title></head><body>Local test</body></html>");
        await Eval("dismiss();navigate('https://sample.invalid/notice.html')");
        Page p=null;
        for(int i=0;i<80;i++){
            await Task.Delay(250);
            if(pages.TryGetValue(1,out p)&&p.loaded&&p.view.CoreWebView2!=null&&p.view.CoreWebView2.Source=="https://sample.invalid/notice.html"&&!p.loading)break;
        }
        Check("Actual local test content loaded",p!=null&&p.loaded&&!p.loading&&p.view.CoreWebView2.Source=="https://sample.invalid/notice.html");
        var c=p.view.CoreWebView2;
        // An explicit grant in this isolated TEST profile allows the document-
        // binding test to run even when Windows denies synthetic focus.
        await c.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications,"https://sample.invalid",CoreWebView2PermissionState.Allow);
        await c.ExecuteScriptAsync("window.n4=new Notification('Old document fixture')");
        for(int i=0;i<30&&siteToasts.Count==0;i++)await Task.Delay(150);
        Check("Notification exists before same-origin navigation",siteToasts.Count==1);
        var staleToast=siteToasts[0];
        File.WriteAllText(Path.Combine(DeviceRoot,"notice-next.html"),"<title>Same origin next</title>");
        c.Navigate("https://sample.invalid/notice-next.html");
        for(int i=0;i<50&&(!staleToast.IsDisposed||p.loading);i++)await Task.Delay(100);
        Check("Same-origin navigation retires the old document toast",staleToast.IsDisposed&&siteToasts.Count==0);
        await c.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications,"https://sample.invalid",CoreWebView2PermissionState.Default);
        c.Navigate("https://sample.invalid/notice.html");
        for(int i=0;i<60&&(p.loading||c.Source!="https://sample.invalid/notice.html");i++)await Task.Delay(100);
        Check("Returned to original test page",!p.loading&&c.Source=="https://sample.invalid/notice.html");
        // The permission fixture requires actual foreground and a trusted CDP
        // pointer event; programmatic DOM activation is deliberately insufficient.
        Frame.Activate();SetForegroundWindow(Frame.Handle);await Task.Delay(200);
        using(var other=new Form{Text="Isolated foreign foreground test",Size=new Size(220,100),ShowInTaskbar=false}){
            other.Show();other.Activate();SetForegroundWindow(other.Handle);
            for(int i=0;i<20&&NoticeForegroundWindow()!=other.Handle;i++)await Task.Delay(100);
            Log("Foreign test foreground="+(NoticeForegroundWindow()==other.Handle)+" frame="+(NoticeForegroundWindow()==Frame.Handle));
            Check("Unrelated foreground HWND cannot prompt",NoticeForegroundWindow()==other.Handle&&!CanPromptSitePermission(p,c,"https://sample.invalid"));
            other.Close();
        }
        Frame.Activate();SetForegroundWindow(Frame.Handle);await Task.Delay(200);
        Check("Actual foreground fixture window",NoticeForegroundWindow()==Frame.Handle);
        await c.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications,"https://sample.invalid",CoreWebView2PermissionState.Default);
        await c.ExecuteScriptAsync("document.body.innerHTML='<button style=position:fixed;left:8px;top:8px;width:120px;height:40px>Разрешить</button>';window.permissionResult='pending';document.querySelector('button').onclick=()=>{window.noticeGesture=navigator.userActivation.isActive;Notification.requestPermission().then(x=>permissionResult=x)}");
        var pressed="{\"type\":\"mousePressed\",\"x\":20,\"y\":20,\"button\":\"left\",\"clickCount\":1}";
        var released=pressed.Replace("mousePressed","mouseReleased");
        await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",pressed);
        await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",released);
        for(int i=0;i<30&&sitePermission==null;i++)await Task.Delay(150);
        Check("Trusted pointer activation",await c.ExecuteScriptAsync("noticeGesture")=="true");
        Check("Actual browser-owned origin permission card",sitePermission!=null&&sitePermission.Visible);
        Log("Permission click state: allow="+CanPromptSitePermission(p,c,"https://sample.invalid")+" foreground="+(NoticeForegroundWindow()==Frame.Handle)+" cardForeground="+(NoticeForegroundWindow()==sitePermission.Handle)+" layout="+layout.ContainsKey(p.id)+" keep="+foreground.Contains(p.id)+" visible="+p.view.Visible+" state="+await c.ExecuteScriptAsync("Notification.permission"));
        sitePermission.OpenRequested();
        for(int i=0;i<100;i++){if(await c.ExecuteScriptAsync("permissionResult")=="\"granted\"")break;await Task.Delay(100);}
        Log("Permission result state: "+await c.ExecuteScriptAsync("JSON.stringify([Notification.permission,permissionResult])"));
        var profilePermissions=await c.Profile.GetNonDefaultPermissionSettingsAsync();
        foreach(var setting in profilePermissions)if(setting.PermissionKind==CoreWebView2PermissionKind.Notifications&&NoticeOrigin(setting.PermissionOrigin)=="https://sample.invalid")Log("Test profile site permission: "+setting.PermissionState);
        Check("Explicit permission from custom prompt",await c.ExecuteScriptAsync("Notification.permission")=="\"granted\""&&await c.ExecuteScriptAsync("permissionResult")=="\"granted\"");
        await c.ExecuteScriptAsync("window.didShow=false;window.didClick=false;window.n=new Notification('Synthetic notice',{body:'Fixture-only message'});n.onshow=()=>didShow=true;n.onclick=()=>didClick=true");
        for(int i=0;i<30&&siteToasts.Count==0;i++)await Task.Delay(150);
        Check("Actual DOM notification raised native toast",siteToasts.Count==1&&siteToasts[0].Visible&&siteToasts[0].NativeTopMost&&!siteToasts[0].ShowInTaskbar);
        var t=siteToasts[0];var work=Screen.FromControl(Frame).WorkingArea;
        Check("Toast anchored to lower right working area",t.Right==work.Right-14&&t.Bottom==work.Bottom-14);
        using(var render=new Bitmap(t.Width,t.Height)){t.DrawToBitmap(render,new Rectangle(Point.Empty,render.Size));render.Save(Path.Combine(Root,"ToastFixture.png"));}
        for(int i=0;i<20;i++){if(await c.ExecuteScriptAsync("didShow")=="true")break;await Task.Delay(100);}
        Check("DOM show acknowledgment",await c.ExecuteScriptAsync("didShow")=="true");
        await Eval("act('arcNotifications')");
        await AssertUI("Compact notification centre is nonmodal flyout","modal==='arcNotifications'&&$('overlay').classList.contains('floating')&&$('dialog').getBoundingClientRect().width<=380&&$('dialog').getBoundingClientRect().height<=460");
        await AssertUI("Session-only marker, no retained body or title","$('arcNoticeList').textContent.includes('https://sample.invalid')&&!$('arcNoticeList').textContent.includes('Fixture-only message')&&!Object.values(localStorage).some(x=>x.includes('Synthetic notice')||x.includes('Fixture-only message'))");
        await WindowPreview("NoticeCentre");
        t.OpenRequested();
        for(int i=0;i<30;i++){if(await c.ExecuteScriptAsync("didClick")=="true")break;await Task.Delay(100);}
        Check("Native click -> real DOM click",await c.ExecuteScriptAsync("didClick")=="true"&&siteToasts.Count==0);
        await c.ExecuteScriptAsync("window.n2=new Notification('Close requested')");
        for(int i=0;i<20&&siteToasts.Count==0;i++)await Task.Delay(100);
        Check("Second real toast",siteToasts.Count==1);
        await c.ExecuteScriptAsync("n2.close()");
        for(int i=0;i<20&&siteToasts.Count>0;i++)await Task.Delay(100);
        Check("Page close request dismisses native toast",siteToasts.Count==0);
        WindowState=FormWindowState.Minimized;
        using(var other=new Form{Text="Isolated passive notice foreground test",Size=new Size(220,100),ShowInTaskbar=false}){
            other.Show();other.Activate();SetForegroundWindow(other.Handle);
            for(int i=0;i<20&&NoticeForegroundWindow()!=other.Handle;i++)await Task.Delay(100);
            Check("Independent window foreground before passive notice",NoticeForegroundWindow()==other.Handle);
            await c.ExecuteScriptAsync("window.n3=new Notification('Minimized fixture')");
            for(int i=0;i<30&&siteToasts.Count==0;i++)await Task.Delay(150);
            Check("Minimized browser can show toast without restoring",siteToasts.Count==1&&WindowState==FormWindowState.Minimized);
            Log("Passive foreground after toast: other="+(NoticeForegroundWindow()==other.Handle)+" toast="+(NoticeForegroundWindow()==siteToasts[0].Handle)+" frame="+(NoticeForegroundWindow()==Frame.Handle));
            Check("Passive minimized notice does not steal focus",NoticeForegroundWindow()==other.Handle);
            siteToasts[0].Close();other.Close();
        }
        WindowState=FormWindowState.Normal;
        ClearSiteNotices();
        await Eval("dismiss();act('arcNotifications')");
        await AssertUI("Volatile markers clear","!$('arcNoticeList').textContent.includes('sample.invalid')");
        Log("SITE NOTIFICATIONS PASS");Close();
    }
}
#endif
