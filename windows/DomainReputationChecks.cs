#if TEST
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Linq;
using System.Globalization;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task WaitDomainUI(string name,string condition){
        for(int i=0;i<120;i++){if(await Eval(condition)=="true"){Check(name,true);return;}await Task.Delay(100);}
        Log("Domain fixture state "+await Eval("[activeTabId,active()?.failure,active()?.title,document.activeElement?.id,modal]"));Check(name,false);
    }
    async Task DomainReputationFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        var now=DateTime.UtcNow;
        // Real source assets: exact published revision validation, no live
        // phishing-site visit. Official CERT safe test separately below.
        var liveDestroy=GlassDomainList.ParseDestroy(File.ReadAllBytes(Path.Combine(Root,"filters","destroy-primary-active.txt")),now,null);
        Check("Actual independent Primary Live bundle parsed",liveDestroy.Hosts.Count>=1000&&liveDestroy.Current(now));
        var pub=new DateTime(now.Year,now.Month,now.Day,now.Hour,now.Minute,0,DateTimeKind.Utc);
        string header="# Destroylist - Primary Active | plain | 2 domains | "+pub.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)+" UTC\n";
        var exact=GlassDomainList.ParseDestroy(Encoding.UTF8.GetBytes(header+"sample-frame.invalid\nother-example.invalid\n"),now,"\"synthetic-destroy\"",1);
        Check("Independent exact domain matches",GlassDomainList.ExactListedHost(exact,"https://sample-frame.invalid/a",now)=="sample-frame.invalid");
        Check("Independent feed does not extend to parent/subdomain/URL path",GlassDomainList.ExactListedHost(exact,"https://sub.sample-frame.invalid",now)==null&&GlassDomainList.ExactListedHost(exact,"https://other.invalid/sample-frame.invalid",now)==null&&GlassDomainList.ExactListedHost(exact,"https://sample-frame.invalid.other.invalid",now)==null);
        bool invalidDestroy=false;
        try{GlassDomainList.ParseDestroy(Encoding.UTF8.GetBytes(header+"sample-frame.invalid\n"),now,null,1);}catch(FormatException){invalidDestroy=true;}
        Check("Truncated publisher count rejected",invalidDestroy);
        invalidDestroy=false;
        try{GlassDomainList.ParseDestroy(Encoding.UTF8.GetBytes(header+"sample-frame.invalid\nsample-frame.invalid\n"),now,null,1);}catch(FormatException){invalidDestroy=true;}
        Check("Duplicate publisher count rejected",invalidDestroy);
        invalidDestroy=false;
        try{GlassDomainList.ParseDestroy(Encoding.UTF8.GetBytes(header.Replace("Primary Active","Community")+"sample-frame.invalid\nother-example.invalid\n"),now,null,1);}catch(FormatException){invalidDestroy=true;}
        Check("Wrong aggregate source header rejected",invalidDestroy);
        invalidDestroy=false;
        try{GlassDomainList.ParseDestroy(Encoding.UTF8.GetBytes(header.Replace(pub.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture),pub.AddHours(-37).ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture))+"sample-frame.invalid\nother-example.invalid\n"),now,null,1);}catch(FormatException){invalidDestroy=true;}
        Check("Expired independent publisher timestamp rejected",invalidDestroy);
        invalidDestroy=false;
        try{GlassDomainList.ParseDestroy(new byte[8*1024*1024+1],now,null,1);}catch(FormatException){invalidDestroy=true;}
        Check("Oversize independent source rejected",invalidDestroy);
        // Durable local cache uses only synthetic public-format source data.
        var cacheRaw=Encoding.UTF8.GetBytes(header.Replace("2 domains","1,000 domains")+String.Join("\n",Enumerable.Range(1,1000).Select(i=>"synthetic"+i+".invalid"))+"\n");
        var cacheValue=GlassDomainList.ParseDestroy(cacheRaw,now,"\"qa-cache\"");
        GlassDomainList.TestWriteDestroyCache(DeviceRoot,cacheValue,cacheRaw);
        var cacheRead=GlassDomainList.TestReadDestroyCache(DeviceRoot);
        Check("Atomic cache round-trip validates content and publisher date",cacheRead!=null&&cacheRead.Hosts.Count==1000&&cacheRead.Published==cacheValue.Published);
        string cacheFile=Path.Combine(DeviceRoot,"ReputationCache","destroy.snapshot");
        File.AppendAllText(cacheFile,"corruption.invalid");
        bool corrupt=false;try{GlassDomainList.TestReadDestroyCache(DeviceRoot);}catch(FormatException){corrupt=true;}
        Check("Corrupted cache rejected",corrupt);
        GlassDomainList.TestWriteDestroyCache(DeviceRoot,cacheValue,cacheRaw);
        Check("Atomic replacement restores valid cache",GlassDomainList.TestReadDestroyCache(DeviceRoot).Hosts.Count==1000);
        var hosts=GlassDomainList.Parse(Encoding.UTF8.GetBytes("sample-frame.invalid\r\nbad.example.invalid\nsample-frame.invalid\nxn--e1afmkfd.invalid\n"),1);
        Check("Plain format canonical and deduplicated",hosts.Count==3);
        bool malformed=false;
        try{GlassDomainList.Parse(Encoding.UTF8.GetBytes("sample-frame.invalid\nhttps://legitimate.invalid/file\n"),1);}catch(FormatException){malformed=true;}
        Check("Malformed feed rejected atomically",malformed);
        malformed=false;try{GlassDomainList.Parse(Encoding.UTF8.GetBytes("sample-frame.invalid\n"));}catch(FormatException){malformed=true;}
        Check("Truncated dataset rejected",malformed);
        var good=new GlassDomainList.Snapshot(hosts,now,now,"\"synthetic\"");
        var stale=new GlassDomainList.Snapshot(hosts,now.AddHours(-25),now,"\"synthetic\"");
        Check("Exact domain and DNS descendant match",GlassDomainList.ListedHost(good,"https://sample-frame.invalid./",now)=="sample-frame.invalid"&&
            GlassDomainList.ListedHost(good,"https://sub.sample-frame.invalid/a",now)=="sample-frame.invalid");
        Check("No suffix confusion/path/userinfo/IP false match",GlassDomainList.ListedHost(good,"https://sample-frame.invalid.good.invalid/",now)==null&&
            GlassDomainList.ListedHost(good,"https://not-sample-frame.invalid/",now)==null&&
            GlassDomainList.ListedHost(good,"https://example.invalid/path/sample-frame.invalid",now)==null&&
            GlassDomainList.ListedHost(good,"https://sample-frame.invalid@good.invalid/",now)==null&&
            GlassDomainList.ListedHost(good,"https://127.0.0.1/",now)==null);
        Check("Legitimate parent not blocked",GlassDomainList.ListedHost(good,"https://example.invalid",now)==null);
        Check("IDN canonical matched without mixed-script requirement",GlassDomainList.ListedHost(good,"https://пример.invalid/",now)=="xn--e1afmkfd.invalid");
        Check("Stale source unavailable even after recently checked",GlassDomainList.ListedHost(stale,"https://sample-frame.invalid/",now)==null);
        Check("IP and rule syntax cannot be domain entries",GlassDomainList.Canonical("192.0.2.1")==null&&GlassDomainList.Canonical("||example.com^")==null&&GlassDomainList.Canonical("com")==null);
        GlassDomainList.TestSnapshot(good);
        string dir=Path.Combine(Root,"testing");
        foreach(var name in new[]{"domain-good.html","domain-block.html","domain-second.html"})File.WriteAllText(Path.Combine(dir,name),"<html><body>Offline synthetic fixture page</body></html>");
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}pref.pc.domainReputation=true;startDomainProtection();window.qaDomain=createNewTab(true,'https://sample.invalid/domain-good.html')");
        int id=Int32.Parse(await Eval("qaDomain"));Page page=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(id,out page)&&page.loaded&&!page.loading&&page.committedUri=="https://sample.invalid/domain-good.html")break;await Task.Delay(100);}
        Check("Legitimate synthetic page loaded",page!=null&&page.committedUri=="https://sample.invalid/domain-good.html");
        var core=page.view.CoreWebView2;
        Check("WebView2 SmartScreen checking requested (OS policy may override)",core.Settings.IsReputationCheckingRequired);
        await AssertUI("Ordinary HTTPS/IDN not blocked; HTTP and lookalike advisory only","glassDomainSafety('https://google.com')===null&&glassDomainSafety('https://mail.google.com')===null&&glassDomainSafety('https://пример.рф').level==='idn'&&glassDomainSafety('https://google.com.example.invalid').level==='lookalike'&&glassDomainSafety('http://ordinary.invalid').level==='http'&&glassDomainSafety('http://localhost:9000')===null");
        // Observe actual FrameNavigationStarting events after the production
        // handler. The known listed page is canceled; a legitimate frame loads.
        var badFrame=new TaskCompletionSource<bool>();var goodFrame=new TaskCompletionSource<bool>();
        core.FrameNavigationStarting+=(sender,e)=>{
            if(e.Uri=="https://sample-frame.invalid/domain-block.html")badFrame.TrySetResult(e.Cancel);
            if(e.Uri=="https://sample.invalid/domain-second.html")goodFrame.TrySetResult(!e.Cancel);
        };
        await core.ExecuteScriptAsync("for(const url of ['https://sample-frame.invalid/domain-block.html','https://sample.invalid/domain-second.html']){let f=document.createElement('iframe');f.src=url;document.body.append(f)};true");
        Check("Known malicious frame canceled before navigation",await Task.WhenAny(badFrame.Task,Task.Delay(3000))==badFrame.Task&&badFrame.Task.Result);
        Check("Legitimate frame still allowed",await Task.WhenAny(goodFrame.Task,Task.Delay(3000))==goodFrame.Task&&goodFrame.Task.Result);
        Check("Frame policy does not replace the ordinary parent page",core.Source=="https://sample.invalid/domain-good.html"&&page.domainWarning==null);
        await Eval("navigate('https://sample-frame.invalid/domain-block.html',qaDomain)");
        await WaitDomainUI("Listed top-level navigation stopped before showing content","activeTabId===qaDomain&&active()?.failure==='reputation'&&!!$('glassRiskAllow')");
        Check("Native real navigation cancelled without new document",page.domainWarning!=null&&page.domainCancelled&&core.Source=="https://sample.invalid/domain-good.html"&&!page.view.Visible);
        await AssertUI("Blocked target not retained as restorable/sync URL","active().uri===''&&active()?.reputation?.host==='sample-frame.invalid'&&$('retryPane').textContent.includes('CERT Polska')");
        var warning=page.domainWarning;
        CompleteDomainDecision(page,new Dictionary<string,object>{{"request","bad"},{"allow",true}});
        Check("Wrong ticket rejected",page.domainWarning==warning&&page.domainPermit==null);
        // Old document cannot redirect itself out of a pending warning.
        core.Navigate("https://sample.invalid/domain-second.html");
        await Task.Delay(450);
        Check("Unsolicited navigation while warning remains stopped",page.domainWarning==warning&&core.Source=="https://sample.invalid/domain-good.html");
        await Eval("$('glassRiskAllow').click()");
        for(int i=0;i<150;i++){if(!page.loading&&page.committedUri=="https://sample-frame.invalid/domain-block.html")break;await Task.Delay(100);}
        Check("Explicit single exact-URI exception works on synthetic file",page.domainWarning==null&&page.domainPermit==null&&page.committedUri=="https://sample-frame.invalid/domain-block.html");
        await Eval("navigate('https://sample-frame.invalid/domain-second.html',qaDomain)");
        await WaitDomainUI("Second URI still warned; bypass not saved for domain","active()?.failure==='reputation'&&active()?.reputation?.host==='sample-frame.invalid'");
        Check("No permit after one use",page.domainWarning!=null&&page.domainPermit==null);
        var currentWarning=page.domainWarning;
        CompleteDomainDecision(page,new Dictionary<string,object>{{"request",warning.id},{"allow",true}});
        Check("Replayed token rejected",page.domainWarning==currentWarning);
        await Eval("$('glassRiskBack').click()");
        await WaitDomainUI("Return to home dismisses warning","active().home&&!active().failure");
        await Eval("openConfig('Приватность')");
        await AssertUI("Settings expose list status and limits","!!$('glassDomainReputationToggle')&&$('glassDomainReputationStatus').textContent.includes('3 ')&&$('glassDomainReputationSettings').textContent.includes('не является гарантией')");
        await Eval("$('glassDomainReputationToggle').click()");
        await Task.Delay(200);
        Check("User can disable warning list",!domainProtection);
        await Eval("act('home');window.qaDisabled=createNewTab(true,'https://sample-frame.invalid/domain-second.html')");
        int disabledId=Int32.Parse(await Eval("qaDisabled"));Page disabled=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(disabledId,out disabled)&&disabled.loaded&&!disabled.loading&&disabled.committedUri=="https://sample-frame.invalid/domain-second.html")break;await Task.Delay(100);}
        Check("Disabled setting allows local fixture navigation",disabled!=null&&disabled.committedUri=="https://sample-frame.invalid/domain-second.html");
        GlassDomainList.TestSnapshot(stale);
        await Eval("pref.pc.domainReputation=true;startDomainProtection();window.qaStale=createNewTab(true,'https://sample-frame.invalid/domain-block.html')");
        int staleId=Int32.Parse(await Eval("qaStale"));Page stalePage=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(staleId,out stalePage)&&stalePage.loaded&&!stalePage.loading&&stalePage.committedUri=="https://sample-frame.invalid/domain-block.html")break;await Task.Delay(100);}
        Check("Expired list fails open without safety claim",stalePage!=null&&stalePage.committedUri=="https://sample-frame.invalid/domain-block.html");
        await Eval("openConfig('Приватность')");
        await AssertUI("Unavailable source explicitly disclosed","$('glassDomainReputationStatus').textContent.includes('Проверка по списку не выполняется')");
        // Toggle independently to a known synthetic entry in the second feed.
        // CERT is stale; a fresh unrelated source must still protect navigation.
        GlassDomainList.TestDestroySnapshot(exact);
        await Eval("act('home');window.qaDestroy=createNewTab(true,'https://sample-frame.invalid/domain-block.html')");
        await WaitDomainUI("Independent source stops real top-level navigation","active()?.failure==='reputation'&&active()?.reputation?.source==='PhishDestroy · Primary Live'");
        await AssertUI("Warning identifies independent feed and exact match","$('retryPane').textContent.includes('PhishDestroy')&&$('retryPane').textContent.includes('Точный домен')");
        await Eval("$('glassRiskBack').click();openConfig('Приватность')");
        await AssertUI("Fresh independent feed works even when CERT stale","$('glassDomainReputationStatus').textContent.includes('PhishDestroy')&&$('glassDomainReputationStatus').textContent.includes('CERT Polska: недоступен')");
        Log("DOMAIN REPUTATION FIXTURE PASS");Close();
    }
}
#endif
