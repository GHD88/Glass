#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    async Task WaitTray(Func<bool> condition){
        for(int i=0;i<60;i++){if(condition())return;await Task.Delay(150);}
        if(!condition())throw new TimeoutException("Tray state not reached");
    }
    async Task TrayBackgroundFixture(bool exitViaTray){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Primary ordinary window eligible",CanUseTrayBackground()&&!alternateOn);
        await Eval("dismiss();window.trayQaErrors=[];addEventListener('error',e=>trayQaErrors.push(e.message));act('configPage','Вкладки')");
        await AssertUI("Tray setting initially off","pref.pc.trayBackground!==true&&!!document.querySelector('[data-act=trayBackgroundToggle]')&&!document.querySelector('[data-act=trayBackgroundHide]')");
        Check("No icon by default",trayBackgroundIcon==null&&!trayHidden);
        await Eval("document.querySelector('[data-act=trayBackgroundToggle]').click()");
        await WaitTray(()=>trayBackgroundIcon!=null&&trayBackgroundIcon.Visible);
        await AssertUI("Tray preference and explicit hide command present","pref.pc.trayBackground===true&&JSON.parse(localStorage.getItem('glass.v1')).pc.trayBackground===true&&!!document.querySelector('[data-act=trayBackgroundHide]')");
        Check("Native tray icon and three commands created",trayBackgroundIcon.Visible&&trayBackgroundMenu.Items.Count==4);
        await Eval("document.querySelector('[data-act=trayBackgroundHide]').click()");
        await WaitTray(()=>trayHidden&&!Visible&&FrameUnavailable());
        Check("Explicit hide removes native frame while icon survives",trayHidden&&!Visible&&FrameUnavailable()&&trayBackgroundIcon.Visible);
        if(exitViaTray){
            FormClosed+=delegate{
                Check("Explicit native tray exit disposes all tray resources",trayBackgroundIcon==null&&trayBackgroundMenu==null&&trayBackgroundImage==null&&!trayHidden);
                Log("TRAY EXIT PASS");
            };
            trayBackgroundMenu.Items[3].PerformClick();
            return;
        }
        trayBackgroundMenu.Items[0].PerformClick();
        await WaitTray(()=>Visible&&!trayHidden&&!FrameUnavailable()&&ui.Visible);
        Check("Tray menu open restores native frame and shell",Visible&&!trayHidden&&!FrameUnavailable()&&ui.Visible);
        await AssertUI("Restored shell remains responsive","active()?.config===true&&section==='Вкладки'&&document.querySelector('[data-act=trayBackgroundHide]')!==null");
        File.WriteAllText(Path.Combine(DeviceRoot,"tray-page.html"),"<title>Tray page</title><p id='trayFixture'>Still loaded</p>");
        await Eval("createNewTab(true,'https://sample.invalid/tray-page.html')");
        await WaitBackground("active()?.uri==='https://sample.invalid/tray-page.html'&&!active().isLoading");
        int current=json.Deserialize<int>(await Eval("activeTabId"));
        Page p;
        Check("Native test site loaded",pages.TryGetValue(current,out p)&&p.loaded&&p.view.Visible);
        if(p==null)throw new InvalidOperationException("Missing page");
        CoreWebView2 contentCore=p.view.CoreWebView2;
        await contentCore.ExecuteScriptAsync("window.trayMarker=123");
        WindowState=FormWindowState.Maximized;
        trayBackgroundMenu.Items[1].PerformClick();
        await WaitTray(()=>trayHidden&&FrameUnavailable()&&!Visible);
        Check("Warm session retains original page controller",p.view.CoreWebView2==contentCore&&!p.view.IsDisposed);
        trayBackgroundMenu.Items[0].PerformClick();
        await WaitTray(()=>Visible&&!trayHidden&&!FrameUnavailable()&&p.view.Visible);
        Check("Maximized state restored",WindowState==FormWindowState.Maximized);
        Check("Site controller and content retained",p.view.CoreWebView2==contentCore&&contentCore.Source=="https://sample.invalid/tray-page.html"&&await contentCore.ExecuteScriptAsync("window.trayMarker===123")=="true");
        await AssertUI("No page displacement after tray restore","activeTabId==="+current+"&&active().uri==='https://sample.invalid/tray-page.html'");
        await Eval("act('minimize')");
        await WaitTray(()=>WindowState==FormWindowState.Minimized||FrameUnavailable());
        Check("Normal minimize remains normal, not hidden tray",!trayHidden&&trayBackgroundIcon.Visible);
        trayBackgroundMenu.Items[0].PerformClick();
        await WaitTray(()=>Visible&&!FrameUnavailable()&&p.view.Visible);
        Check("Normal minimize then tray open restores same session",!trayHidden&&p.view.CoreWebView2==contentCore);
        ShowMode(true);
        Check("Private alternate never advertises tray icon",alternateOn&&trayBackgroundIcon!=null&&!trayBackgroundIcon.Visible&&alternate!=null&&!alternate.CanUseTrayBackground());
        alternate.TrayBackgroundOption(new Args{{"enabled",true}});
        Check("Private child cannot create tray icon",alternate.trayBackgroundIcon==null);
        ShowMode(false);
        Check("Returning to ordinary restores opt-in tray icon",!alternateOn&&trayBackgroundIcon.Visible);
        await Eval("act('configPage','Вкладки');document.querySelector('[data-act=trayBackgroundToggle]').click()");
        await WaitTray(()=>trayBackgroundIcon==null);
        Check("Disable removes native tray resources",trayBackgroundIcon==null&&trayBackgroundMenu==null&&trayBackgroundImage==null&&!trayHidden);
        await AssertUI("Explicit hide disappears when disabled","pref.pc.trayBackground!==true&&!document.querySelector('[data-act=trayBackgroundHide]')");
        await Eval("document.querySelector('[data-act=trayBackgroundToggle]').click()");
        await WaitTray(()=>trayBackgroundIcon!=null&&trayBackgroundIcon.Visible);
        await AssertUI("No JavaScript errors during tray flow","trayQaErrors.length===0");
        FormClosed+=delegate{
            Check("Normal close still closes and disposes tray icon",trayBackgroundIcon==null&&trayBackgroundMenu==null&&trayBackgroundImage==null&&!trayHidden);
            Log("TRAY BACKGROUND PASS");
        };
        Close();
    }
}
#endif
