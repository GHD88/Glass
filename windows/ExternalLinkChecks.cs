#if TEST
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed partial class Glass {
    const string ExternalFixtureEarly="https://sample.invalid/external-early.html";
    const string ExternalFixtureSecond="https://sample.invalid/external-second.html?from=Windows#test";
    const string ExternalFixtureDuplicate="https://sample.invalid/external-duplicate.html";
    const string ExternalFixturePrivate="https://sample.invalid/external-private.html";
    const string ExternalFixtureAfterPrivate="https://sample.invalid/external-after-private.html";
    static bool LaunchExternalFixtureProcess(string argument){
        using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,argument){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Root})){
            if(!p.WaitForExit(12000)){try{p.Kill();p.WaitForExit(1500);}catch(Exception){}return false;}
            return p.ExitCode==0;
        }
    }
    void ExternalLinkProtocolFixture(){
        Guid ticket;
        Check("Protocol fixture isolated from installed browser",Guid.TryParseExact(Environment.GetEnvironmentVariable("GLASS_TEST_LINK_PIPE"),"N",out ticket)&&DeviceRoot==Path.Combine(Root,"testing"));
        Check("Same executable identity accepted",ExternalSameUserSession((uint)Process.GetCurrentProcess().Id));
        using(var different=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /q /k"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){
            try{Check("Unrelated same-user executable rejected",!ExternalSameUserSession((uint)different.Id));}
            finally{try{if(!different.HasExited){different.Kill();different.WaitForExit(2000);}}catch(Exception){}}
        }
        Check("External process forwards before form is shown",LaunchExternalFixtureProcess("--link \""+ExternalFixtureEarly+"\""));
        lock(externalGate)Check("Protocol queued early URL",!ready&&externalLinks.Count==1&&externalLinks.Peek().uri==ExternalFixtureEarly);
        var id=Guid.NewGuid();
        Check("Protocol accepts a legitimate request and same-ID retry",ExternalSendLink(externalName,id,ExternalFixtureDuplicate,1000)==1&&ExternalSendLink(externalName,id,ExternalFixtureDuplicate,1000)==1);
        Check("Protocol independently rejects invalid URL",ExternalSendLink(externalName,Guid.NewGuid(),"file:///C:/Test",1000)==2);
        lock(externalGate)Check("Protocol enqueued only two unique URLs",externalLinks.Count==2);
        Log("External link protocol fixture done");
    }
    void ExternalLinkFixtureBeforeRun(){
        Guid ticket;
        Check("Isolated IPC fixture key",Guid.TryParseExact(Environment.GetEnvironmentVariable("GLASS_TEST_LINK_PIPE"),"N",out ticket));
        Directory.CreateDirectory(DeviceRoot);
        foreach(var name in new[]{"early","second","duplicate","private","after-private"})
            File.WriteAllText(Path.Combine(DeviceRoot,"external-"+name+".html"),"<html><head><title>External "+name+"</title></head><body>Fixture "+name+"</body></html>");
        Check("External URL process exits before ordinary UI is ready",LaunchExternalFixtureProcess("--link \""+ExternalFixtureEarly+"\""));
        lock(externalGate)Check("Early URL accepted exactly once and queued",!ready&&externalLinks.Count==1&&externalLinks.Peek().uri==ExternalFixtureEarly);
    }
    async Task ExternalLinkFixture(){
        Check("Isolated browser profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("External launch grammar",ExternalLinkArgument(new[]{"--link","https://sample.invalid/a?q=1#x"})=="https://sample.invalid/a?q=1#x"&&
            ExternalLinkArgument(new[]{"http://sample.invalid/a"})=="http://sample.invalid/a"&&ExternalLinkArgument(new[]{"--move","ticket"})==null&&
            ExternalLinkArgument(new[]{"--private"})==null&&ExternalLinkArgument(new string[0])==null);
        Check("Unsafe external URL schemes rejected",new[]{"file:///C:/Test","javascript:alert(1)","data:text/html,test","https://user:pass@sample.invalid","https://sample.invalid/\n","https:sample.invalid","https://sample.invalid/\\test"}.All(x=>!ExternalUrlValid(x)));
        await WaitBackground("[...tabs.values()].filter(x=>x.uri==='"+ExternalFixtureEarly+"').length===1&&active().uri==='"+ExternalFixtureEarly+"'&&!active().isLoading");
        await AssertUI("Early external link becomes tab in primary after readiness","tabs.size===2&&active().uri==='"+ExternalFixtureEarly+"'");
        Check("Normal primary only listener",!incognito&&modeHost==null&&!Shell.Contains("?")&&externalThread!=null);
        int start=Int32.Parse(await Eval("tabs.size"));
        WindowState=FormWindowState.Minimized;
        await Task.Delay(350);
        Check("Fixture minimized existing window",FrameIconic());
        Check("Windows URL activation exits child process",await Task.Run(()=>LaunchExternalFixtureProcess("--link \""+ExternalFixtureSecond+"\"")));
        await WaitBackground("[...tabs.values()].filter(x=>x.uri==='"+ExternalFixtureSecond+"').length===1&&active().uri==='"+ExternalFixtureSecond+"'&&!active().isLoading");
        Check("Existing minimized window restored",!FrameIconic());
        await AssertUI("Subsequent external URL opens one active tab, previous remains","tabs.size==="+(start+1)+"&&[...tabs.values()].some(x=>x.uri==='"+ExternalFixtureEarly+"')&&active().uri==='"+ExternalFixtureSecond+"'");
        int before=Int32.Parse(await Eval("tabs.size"));
        var id=Guid.NewGuid();
        Check("Same request accepted on retry with same GUID",await Task.Run(()=>ExternalSendLink(externalName,id,ExternalFixtureDuplicate,1000)==1&&ExternalSendLink(externalName,id,ExternalFixtureDuplicate,1000)==1));
        await WaitBackground("[...tabs.values()].filter(x=>x.uri==='"+ExternalFixtureDuplicate+"').length===1&&active().uri==='"+ExternalFixtureDuplicate+"'&&!active().isLoading");
        await AssertUI("Repeated request does not create duplicate tab","tabs.size==="+(before+1));
        before=Int32.Parse(await Eval("tabs.size"));
        Check("Server independently rejects invalid scheme",await Task.Run(()=>ExternalSendLink(externalName,Guid.NewGuid(),"file:///C:/Test",1000)==2));
        Check("Invalid explicit link invocation terminates without a new browser",await Task.Run(()=>LaunchExternalFixtureProcess("--link \"javascript:alert(1)\"")));
        await Task.Delay(350);
        await AssertUI("Invalid IPC never opens a tab","tabs.size==="+before);
        ShowMode(true);
        var child=alternate;
        for(int i=0;i<100;i++){if(child!=null&&child.ready&&child.shellPresented)break;await Task.Delay(100);}
        Check("Private alternate ready and no IPC listener",child!=null&&child.incognito&&child.shellPresented&&child.externalThread==null);
        await child.Eval("createNewTab(true,'"+ExternalFixturePrivate+"')");
        int privateCount=Int32.Parse(await child.Eval("tabs.size"));
        Check("External activation while InPrivate shown exits child",await Task.Run(()=>LaunchExternalFixtureProcess("\""+ExternalFixtureAfterPrivate+"\"")));
        await WaitBackground("active().uri==='"+ExternalFixtureAfterPrivate+"'&&!active().isLoading");
        Check("Existing regular shell made visible",!alternateOn&&ModeActive&&!incognito&&surface.Visible);
        await AssertUI("External URL retained regular session","tabs.size==="+(before+1)+"&&[...tabs.values()].some(x=>x.uri==='"+ExternalFixtureEarly+"')");
        Check("Private tabs untouched",await child.Eval("tabs.size==="+privateCount+"&&![...tabs.values()].some(x=>x.uri==='"+ExternalFixtureAfterPrivate+"')")=="true");
        Log("External link IPC fixture done");Close();
    }
}
#endif
