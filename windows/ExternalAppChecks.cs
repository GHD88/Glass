#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
sealed partial class Glass{
    bool testExternalApp;
    int testExternalAppPrompts,testExternalAppLaunches;
    async Task WaitExternalPrompt(int expected){
        await WaitBackground("modal==='externalAppConfirm'&&!!document.querySelector('.externalAppButtons [data-act=externalAppApprove]')");
        Check("Native request has reached trusted shell",testExternalAppPrompts==expected&&externalAppRequest!=null);
    }
    async Task WaitExternalDecision(){
        for(int i=0;i<60&&externalAppRequest!=null;i++)await Task.Delay(100);
        Check("Request consumed or cancelled",externalAppRequest==null);
    }
    async Task ExternalAppFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Uri v;
        Check("Registered app URI allowed",AppUri("claude://glass-test/open?code=fixture",out v)&&v.Scheme=="claude");
        Check("Unsafe schemes blocked",!AppUri("file:///C:/Windows/system.ini",out v)&&!AppUri("ms-settings:privacy",out v)&&!AppUri("javascript:alert(1)",out v)&&!AppUri("claude://open/%0d",out v));
        testExternalApp=true;
        File.WriteAllText(Path.Combine(DeviceRoot,"external-app.html"),"<title>External app fixture</title><a id='direct' href='claude://glass-test/open?code=not-in-shell'>Open app</a><br><a id='blank' href='claude://glass-test/open' target='_blank'>Open app popup</a><br><a id='danger' href='ms-settings:privacy'>Danger</a>");
        await Eval("dismiss();window.qaExternal=createNewTab(true,'https://sample.invalid/external-app.html')");
        int id=Int32.Parse(await Eval("qaExternal"));Page p=null;
        for(int i=0;i<100;i++){if(pages.TryGetValue(id,out p)&&p.loaded&&p.committed)break;await Task.Delay(150);}
        Check("Fixture loaded",p!=null&&p.committed);
        var core=p.view.CoreWebView2;
        for(int i=0;i<60&&!shellPresented;i++)await Task.Delay(100);
        Check("Shell is presented before click",shellPresented&&ModeActive&&!FrameIconic());
        await Task.Delay(350);
        await Eval("window.qaExternalCount=tabs.size");
        await MiddleClick(core,ClickPoint("#direct"),"left");
        await WaitExternalPrompt(1);
        await AssertUI("Branded in-browser dialog, source and app visible","$('dialog').classList.contains('glass')&&$('dialog').textContent.includes('Claude')&&$('dialog').textContent.includes('sample.invalid')&&$('dialog').textContent.includes('claude:')&&!$('dialog').textContent.includes('not-in-shell')&&document.activeElement.matches('.externalAppButtons [data-act=dismiss]')");
        Check("No launch before explicit permission",testExternalAppLaunches==0);
        string first=externalAppRequest.id;
        CompleteExternalApp(new Dictionary<string,object>{{"request",Guid.NewGuid().ToString("N")},{"allow",true}});
        Check("Unknown decision cannot launch",externalAppRequest!=null&&testExternalAppLaunches==0);
        await Snapshot("ExternalAppConfirm",ui.CoreWebView2);
        await Eval("document.querySelector('.externalAppButtons [data-act=externalAppApprove]').click()");
        await WaitExternalDecision();Check("User approval launches exactly once",testExternalAppLaunches==1);
        CompleteExternalApp(new Dictionary<string,object>{{"request",first},{"allow",true}});
        Check("Replayed approval is ignored",testExternalAppLaunches==1);
        await AssertUI("External app preserves current tab","activeTabId===qaExternal&&tabs.size===qaExternalCount&&active().uri.endsWith('external-app.html')");
        Size=new System.Drawing.Size(520,440);await Task.Delay(350);
        await MiddleClick(core,ClickPoint("#blank"),"left");
        await WaitExternalPrompt(2);
        await AssertUI("Dialog fits narrow window","(()=>{const r=$('dialog').getBoundingClientRect(),b=document.querySelector('.externalAppButtons').getBoundingClientRect();return r.left>=0&&r.top>=0&&r.right<=innerWidth+1&&r.bottom<=innerHeight+1&&b.right<=r.right+1})()");
        await Snapshot("ExternalAppConfirmNarrow",ui.CoreWebView2);
        await Eval("document.querySelector('.externalAppButtons [data-act=dismiss]').click()");
        await WaitExternalDecision();Check("Popup cancellation does not launch",testExternalAppLaunches==1);
        await AssertUI("External popup leaves no blank tab","activeTabId===qaExternal&&tabs.size===qaExternalCount&&modal===''");
        Size=new System.Drawing.Size(1440,920);await Task.Delay(350);
        await MiddleClick(core,ClickPoint("#direct"),"left");
        await WaitExternalPrompt(3);
        await Eval("act('escape')");
        await WaitExternalDecision();Check("Escape cancellation does not launch",testExternalAppLaunches==1);
        await MiddleClick(core,ClickPoint("#direct"),"left");await WaitExternalPrompt(4);
        string expired=externalAppRequest.id;CancelExternalApp(true);
        await WaitBackground("modal!=='externalAppConfirm'");
        CompleteExternalApp(new Dictionary<string,object>{{"request",expired},{"allow",true}});
        Check("Expired request cannot launch",testExternalAppLaunches==1&&externalAppRequest==null);
        await MiddleClick(core,ClickPoint("#danger"),"left");
        await Task.Delay(250);
        Check("Sensitive protocol denied",testExternalAppPrompts==4);
        QueueExternalApp("claude://glass-test/open","https://sample.invalid",false,true,core);
        await Task.Delay(200);
        Check("Background request denied",testExternalAppPrompts==4&&testExternalAppLaunches==1);
        await MiddleClick(core,ClickPoint("#direct"),"left");await WaitExternalPrompt(5);
        string replaced=externalAppRequest.id;
        File.WriteAllText(Path.Combine(DeviceRoot,"external-app-next.html"),"<title>Next</title>Next page");
        core.Navigate("https://sample.invalid/external-app-next.html");
        await WaitBackground("modal!=='externalAppConfirm'&&active().uri.endsWith('external-app-next.html')");
        CompleteExternalApp(new Dictionary<string,object>{{"request",replaced},{"allow",true}});
        Check("Navigation cancels obsolete request",externalAppRequest==null&&testExternalAppLaunches==1);
        // Browser-internal test only; use the known test app and never launch a real handler.
        QueueExternalApp("claude://glass-test/open","https://other.invalid",true,true,core);
        Check("Cross-origin initiating frame denied",externalAppRequest==null&&testExternalAppLaunches==1);
        QueueExternalApp("claude://glass-test/open","https://sample.invalid:444",true,true,core);
        Check("Wrong port denied",externalAppRequest==null&&testExternalAppLaunches==1);
        QueueExternalApp("claude://glass-test/open","https://sample.invalid",true,true,core);
        await WaitExternalPrompt(6);
        string stale=externalAppRequest.id;
        core.Reload();
        await WaitBackground("modal!=='externalAppConfirm'");
        CompleteExternalApp(new Dictionary<string,object>{{"request",stale},{"allow",true}});
        Check("Same URL reload cancels old decision",externalAppRequest==null&&testExternalAppLaunches==1);
        for(int i=0;i<80&&p.loading;i++)await Task.Delay(100);
        await Eval("window.qaExternalOther=createNewTab(true)");
        await Task.Delay(300);
        QueueExternalApp("claude://glass-test/open","https://sample.invalid",true,true,core);
        Check("Background tab cannot prompt even with gesture",externalAppRequest==null&&testExternalAppLaunches==1);
        Check("Strict web URI rejects controls/backslashes",!IsWeb("https://sample.invalid/\n")&&!IsWeb("https://sample.invalid\\evil"));
        Check("Content WebMessages and host objects remain disabled",!core.Settings.IsWebMessageEnabled&&!core.Settings.AreHostObjectsAllowed);
        var shell=ui.CoreWebView2;
        shell.Navigate("https://sample.invalid/external-app-next.html");
        await Task.Delay(350);
        Check("Privileged shell rejects external top-level navigation",shell.Source==Shell);
        Log("Embedded external app fixture done");Close();
    }
}
#endif
