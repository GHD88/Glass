
#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass{
    const string fixtureIdentity="glassIdentityFlow={ticket:'fixture',provider:'google',mode:'login',first:false,login:''};glassIdentityReply({ticket:'fixture',state:'ready',login:'g_0123456789abcdef0123456789ab',server:'http://127.0.0.1:8461'})";
    const string accountVisible="modal==='welcome glassProfileSigned'&&!$('overlay').hidden&&!$('overlay').classList.contains('floating')&&!!$('vault')&&(()=>{const b=$('dialog').getBoundingClientRect();return b.width>250&&b.height>150&&b.left>=0&&b.top>=0&&b.right<=innerWidth+2&&b.bottom<=innerHeight+2})()";
    async Task BlackScreenFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Shell handshake and load complete",shellPresented&&shellDocumentReady&&shellHandshakeReady&&!shellFailed&&shellStatusPanel==null);
        await Eval("dismiss();glassLogin='';profileMenu()");
        await AssertUI("Profile mode is a flyout","$('overlay').classList.contains('floating')");
        await Eval("accountPanel(false)");
        await Task.Delay(250);
        await AssertUI("Profile to sign-in removes floating geometry","!$('overlay').classList.contains('floating')&&!!$('accountForm')");
        await Eval(fixtureIdentity);
        await Task.Delay(300);
        await AssertUI("Google response from profile displays modal",accountVisible);
        await Snapshot("SignedFromProfile",ui.CoreWebView2);
        await Eval("dismiss();glassLogin='';welcome();accountPanel(false,true);"+fixtureIdentity);
        await Task.Delay(300);
        await AssertUI("Google response from welcome displays modal",accountVisible);
        await Eval("dismiss();glassLogin='';");
        File.WriteAllText(Path.Combine(DeviceRoot,"black-fixture.html"),"<!doctype html><title>Black screen fixture</title><body style='background:#ece0ff;color:#312145'><h1>Local page stays open</h1><script>window.marker=42</script>");
        await Eval("window.qaTab=createNewTab(true,'https://sample.invalid/black-fixture.html')");
        int id=Int32.Parse(await Eval("window.qaTab"));
        for(int i=0;i<100;i++){
            Page candidate;
            if(pages.TryGetValue(id,out candidate)&&candidate.loaded&&candidate.view.CoreWebView2.DocumentTitle=="Black screen fixture")break;
            await Task.Delay(150);
        }
        var tab=pages[id];var original=tab.view.CoreWebView2;var shellCore=ui.CoreWebView2;
        Check("Native tab presented",tab.view.Visible&&original.DocumentTitle=="Black screen fixture");
        await original.ExecuteScriptAsync("window.marker=77");
        await Eval("profileMenu();accountPanel(false);"+fixtureIdentity);
        await Task.Delay(300);
        await AssertUI("Google response over site displays modal",accountVisible);
        Check("Native page correctly hidden behind account dialog",!tab.view.Visible&&ui.Visible);
        await Eval("dismiss()");
        await Task.Delay(300);
        Check("Modal close returns same native page",tab.view.Visible&&object.ReferenceEquals(original,tab.view.CoreWebView2)&&await original.ExecuteScriptAsync("window.marker")=="77");
        WindowState=FormWindowState.Minimized;
        await Task.Delay(250);
        Check("Native view visibility follows minimization",viewsMinimized&&!ui.Visible&&!tab.view.Visible);
        WindowState=FormWindowState.Normal;
        await Task.Delay(400);
        Check("Restore retains shell and active site",!viewsMinimized&&ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shellCore,ui.CoreWebView2)&&object.ReferenceEquals(original,tab.view.CoreWebView2)&&await original.ExecuteScriptAsync("window.marker")=="77");
        await Eval("profileMenu()");
        await AssertUI("Restored shell remains usable","modal==='profileMenu'&&!!$('glassOpenAppearance')");
        ShellProcessFailed(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive);
        await Task.Delay(350);
        Check("A transient event on responsive renderer does not block UI",!shellFailed&&shellStatusPanel==null&&ready);

        await Eval("dismiss()");
        // Simulate delayed shell boot without touching the actual profile or reloading a healthy WebView.
        shellPresented=shellHandshakeReady=shellDocumentReady=false;
        ShowStartupCover();
        BeginShellReadiness();
        // Exercise the old 2s status panel and 2.2s logo-hiding deadlines.
        await Task.Delay(2400);
        Check("Slow startup keeps one readable loading surface",!shellFailed&&
            (SystemInformation.HighContrast?shellStatusPanel!=null&&shellStatusPanel.Visible&&shellStatusClose!=null&&!shellStatusClose.Visible:
                startupCover!=null&&startupCover.Visible&&shellStatusPanel==null));
        ShellUiHandshake();
        Check("Handshake alone keeps the same startup surface",!shellPresented&&
            (SystemInformation.HighContrast?shellStatusPanel!=null&&!shellStatusClose.Visible:startupCover!=null&&startupCover.Visible&&shellStatusPanel==null));
        shellDocumentReady=true;PresentReadyShell();
        Check("Both signals remove the loading surface",shellPresented&&startupCover==null&&shellStatusPanel==null&&ready);
        Check("Regular session marker exists",recoveryMarker!=null&&File.Exists(recoveryMarker));
        // Real isolated shell-renderer failure, not the user's installed browser.
        try{ObserveLateFault(shellCore.CallDevToolsProtocolMethodAsync("Page.crash","{}"));}catch(Exception e){Log("Crash fixture call: "+e.GetType().Name);}
        for(int i=0;i<80&&!shellFailed;i++)await Task.Delay(150);
        Check("Actual renderer failure produces actionable native error panel",shellFailed&&!ready&&startupCover==null&&shellStatusPanel!=null&&shellStatusPanel.Visible&&shellStatusClose!=null&&shellStatusClose.Visible&&!ui.Visible&&!tab.view.Visible);
        Log("BLACK SCREEN FIXTURE PASS");Close();
    }
}
#endif

