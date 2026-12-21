#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass {
    async Task<string> Eval(string js){return await ui.CoreWebView2.ExecuteScriptAsync(js);}
    async Task Snapshot(string name,CoreWebView2 core){
        using(var s=File.Create(Path.Combine(Root,name+".png")))
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,s);
    }
    void Log(string s){File.AppendAllText(Path.Combine(Root,"run.log"),s+"\r\n");}
    async Task WindowPreview(string name){
        if(ClientSize.Width<1||ClientSize.Height<1){Log("Skipped minimized "+name);return;}
        using(var render=new Bitmap(ClientSize.Width,ClientSize.Height))
        using(var g=Graphics.FromImage(render)){
            var windows=new List<Microsoft.Web.WebView2.WinForms.WebView2>{ui};
            foreach(var p in pages.Values)if(p.view.Visible)windows.Add(p.view);
            foreach(var v in windows){
                using(var data=new MemoryStream()){
                    await v.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,data);
                    data.Position=0;
                    var state=g.Save();
                    g.TranslateTransform(v.Left,v.Top);
                    if(v.Region!=null)g.SetClip(v.Region,System.Drawing.Drawing2D.CombineMode.Intersect);
                    using(var image=Image.FromStream(data))g.DrawImage(image,v.ClientRectangle);
                    g.Restore(state);
                }
            }
            render.Save(Path.Combine(Root,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    async Task Exercise(){
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--manual")>=0){Text="GLASS 0.4 QA";return;}
        for(int i=0;i<100;i++){
            await Task.Delay(200);
            if(await Eval("document.readyState==='complete' && document.querySelectorAll('.card').length===3")=="true")break;
        }
        await Task.Delay(400);
        bool fresh=!incognito&&Array.IndexOf(Environment.GetCommandLineArgs(),"--reopen")<0;
        bool welcome=await Eval("modal==='welcome'")=="true";
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--online")<0)Check("Welcome eligibility",welcome==fresh);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--crash-reopen")>=0){
            await AssertUI("Recovered 50 tabs","tabs.size===50&&[...tabs.values()].filter(t=>t.lazy).length===49&&active().home");
            Check("No background renderers",pages.Count==0);
            await Eval("switchToTab(2)");
            for(int i=0;i<60&&await Eval("active().title==='Recovered'")!="true";i++)await Task.Delay(150);
            await AssertUI("Recovered page","active().title==='Recovered'&&!active().lazy");
            Check("Single renderer",pages.Count==1);
            Log("Recovery done");Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--reset-reopen")>=0){
            await CheckCleanProfile(welcome);Close();return;
        }
        if(welcome){
            await WindowPreview("Welcome100");
            await Eval("document.querySelector('[data-theme-choice=Orange]').click()");
            Check("Welcome theme",await Eval("pref.theme.name==='Orange'&&JSON.parse(localStorage.getItem('glass.v1')).theme.name==='Orange'")=="true");
            await Eval("document.querySelector('[data-theme-choice=Violet]').click();$('welcomeImport').click()");
            await Task.Delay(400);
            Check("Welcome import",await Eval("!!$('transferFile')")=="true");
            await WindowPreview("Import100");
            await Eval("$('welcomeBack').click();document.querySelector('.welcomeActions .primary').click()");
            Check("Welcome complete",await Eval("!modal&&pref.theme.name==='Violet'")=="true");
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--polish-check")>=0){
            await CheckNavigation();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--polish-reopen")>=0){
            await AssertUI("Restored sleeping icon","tabs.get(1).lazy&&!!document.querySelector('#tab-1 img.siteMark')&&$('tab-1').querySelector('img').naturalWidth===32");
            Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--package-check")>=0){
            string storeId="aapbdbdomjkkjkaonfhkkikfgjllcleb";
            var bytes=await DownloadPackage(storeId);
            string dir=Path.Combine(Root,"testing","Store",storeId);
            StorePackage.Extract(bytes,storeId,dir);
            Check("Google package and signatures",File.Exists(Path.Combine(dir,"manifest.json")));
            bytes[bytes.Length-1]^=1;
            bool rejected=false;
            try{StorePackage.Extract(bytes,storeId,dir+"-bad");}catch(InvalidDataException){rejected=true;}
            Check("Corrupted package refused",rejected);
            using(var browser=MakeView(false)){
                await InitializeView(browser,await content);
                var extension=await InstallAddon(browser.CoreWebView2.Profile,dir);
                Check("WebView2 accepted store extension",extension.IsEnabled);
                await extension.RemoveAsync();
            }
            await Eval("navigate('https://chromewebstore.google.com/detail/google-translate/'+ 'aapbdbdomjkkjkaonfhkkikfgjllcleb')");
            for(int j=0;j<90;j++){await Task.Delay(250);if(await Eval("!$('installFromStore').hidden&&!active().isLoading")=="true")break;}
            if(await Eval("domain(active().uri)==='consent.google.com'")=="true")Log("Web Store asks for user consent");
            else {await AssertUI("Install button","!$('installFromStore').hidden");await WindowPreview("StorePage");}
            Log("Store done");Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--inline-check")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"--google-check")>=0){
            await CheckInline();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--crash-seed")>=0){
            Check("Isolated crash fixture",DeviceRoot==Path.Combine(Root,"testing"));
            File.WriteAllText(Path.Combine(DeviceRoot,"page.html"),"<title>Recovered</title>Glass");
            await Eval("for(let i=1;i<50;i++){let id=createNewTab(false);Object.assign(tabs.get(id),{home:false,uri:'https://sample.invalid/page.html?tab='+i,title:'Cached '+i,lazy:true})}drawTabs();saveSession()");
            await Task.Delay(2400);
            await AssertUI("Snapshot written","JSON.parse(localStorage.getItem(sessionKey)).tabs.length===50");
            Log("Crash fixture ready");
            System.Diagnostics.Process.GetCurrentProcess().Kill();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--release-check")>=0){
            await CheckUpgradeAndReset();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--daily-check")>=0){
            await CheckDaily();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--shelf-check")>=0){
            await CheckShelf();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tools-check")>=0){
            await CheckTools();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--mode-check")>=0){
            await CheckModes();Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--vk-check")>=0){
            await Eval("navigate('https://vk.com/')");
            for(int i=0;i<30;i++){
                await Task.Delay(500);
                if(await Eval("!!document.querySelector('#tab-1 img.siteMark')")=="true")break;
            }
            Log("VK "+await Eval("[domain(active().uri),active().failure,!!document.querySelector('#tab-1 img.siteMark'),!!document.querySelector('#tab-1 .brand-vk')]"));
            await Eval("createNewTab(true)");await Task.Delay(500);await WindowPreview("VkTab");
            Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--layout-reopen")>=0){
            await AssertUI("Restored folded group","tabs.size===12&&$$('.groupChip').length===1&&$$('.groupMember[hidden]').length===3&&liveGroup(tabs.get(2)).title==='Работа'");
            await Eval("act('orientation')");
            await Task.Delay(350);
            await AssertUI("Vertical group","!!document.querySelector('#railTabs .groupChip')");
            await Eval("switchToTab(3)");
            await AssertUI("Reveal selected tab","!$('tab-3').hidden&&!liveGroup(tabs.get(3)).folded");
            Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--layout-check")>=0){
            Size=new Size(1920,985);
            await Eval("apply({...pref.theme,name:'Rose',bg:'Rose',color:themes.Rose[0]});for(let i=0;i<11;i++)createNewTab(false);act('editCluster',2);$('clusterTitle').value='Работа';for(const el of $$('.clusterList input'))el.checked=[2,3,4].includes(+el.value);$('clusterForm').requestSubmit()");
            await Task.Delay(750);
            Log("Bottom "+await Eval("[innerHeight,document.querySelector('footer').getBoundingClientRect().bottom,document.querySelector('footer').getBoundingClientRect().top,$('cards').getBoundingClientRect().bottom,document.body.style.getPropertyValue('--dockInset'),getComputedStyle($('home')).paddingBottom]"));
            await WindowPreview("Clearance");
            await AssertUI("Footer clearance with dock","(()=>{const r=document.querySelector('footer').getBoundingClientRect(),dock=parseFloat(document.body.style.getPropertyValue('--dockInset'))||0;return Math.abs(innerHeight-r.bottom-Math.max(31,dock+10))<2&&r.top>$('cards').getBoundingClientRect().bottom})()");
            await AssertUI("Desktop strip","$('tabs').scrollWidth<=$('tabs').clientWidth+1&&$$('#tabs .groupMember').length===3");
            await WindowPreview("RoseTabs");
            await Eval("act('editCluster',2)");await Task.Delay(400);await WindowPreview("EditTabs");
            await Eval("dismiss();document.querySelector('.groupChip').click()");
            Size=new Size(525,740);await Task.Delay(700);await WindowPreview("FoldedTabs");
            await AssertUI("Narrow group","$('tabs').scrollWidth<=$('tabs').clientWidth+1&&$$('#tabs .groupMember[hidden]').length===3");
            Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video-check")>=0){
            await Eval("navigate('https://www.youtube.com/watch?v=aqz-KE-bpKQ')");
            for(int i=0;i<35;i++){
                await Task.Delay(1000);
                if(!pages.ContainsKey(1)||!pages[1].loaded)continue;
                var c=pages[1].view.CoreWebView2;
                if(i==10)Log("YouTube status "+pages[1].status+" "+c.DocumentTitle);
                if(await c.ExecuteScriptAsync("!!document.querySelector('video')")!="true")continue;
                if(i==8||i==15)await c.ExecuteScriptAsync("(()=>{const v=document.querySelector('video');v.muted=true;v.play().catch(()=>{})})()");
                if(await c.ExecuteScriptAsync("[...document.querySelectorAll('video')].some(v=>!v.paused&&v.videoWidth>0)")!="true")continue;
                Log("Video running "+c.DocumentTitle);
                await Task.Delay(1800);
                await Eval("createNewTab(true)");await Task.Delay(2800);
                Log("YouTube PiP "+await c.ExecuteScriptAsync("!!document.pictureInPictureElement")+" offer "+await Eval("!$('videoOffer').hidden"));
                break;
            }
            Log("Video check completed");Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--strip-bench")>=0){
            Log(await Eval(@"(()=>{
                tabs.clear();
                for(let id=1;id<=50;id++)tabs.set(id,{room:0,title:'Вкладка '+id,home:false,uri:'https://example.invalid/'+id});
                const paint=i=>{activeTabId=i%50+1;renderStrip();return $('tabs').offsetWidth};
                for(let i=0;i<10;i++)paint(i);
                const durations=[];
                const observer=new MutationObserver(()=>{});
                observer.observe($('tabs'),{childList:true,subtree:true});
                for(let r=0;r<5;r++){
                    const before=performance.now();
                    for(let i=0;i<60;i++)paint(i+r);
                    durations.push(Math.round((performance.now()-before)*10)/10);
                }
                const added=observer.takeRecords().reduce((s,r)=>s+r.addedNodes.length,0);
                observer.disconnect();
                return {tabs:$('tabs').children.length,msPer60:durations,added,median:durations.slice().sort((a,b)=>a-b)[2]};
            })()"));
            Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--online")<0){
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--glass-cloud-restore")>=0){
                for(int i=0;i<80&&await Eval("!!glassLogin")!="true";i++)await Task.Delay(150);
                await AssertUI("Remembered login","!!glassLogin");
                await Eval("accountPanel()");
                for(int i=0;i<80&&await Eval("!!$('newCredential')")!="true";i++)await Task.Delay(150);
                await AssertUI("Remembered cloud","!!$('newCredential')&&$('cloudState').textContent.startsWith('Синхронизировано')");
                Log("Cloud restore done");Close();return;
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--glass-launch")>=0){await LaunchChecks();Close();return;}
            if(!incognito && Array.IndexOf(Environment.GetCommandLineArgs(),"--reopen")<0){
                var original=Size;
                foreach(var width in new[]{original.Width,525}){
                    Size=new Size(width,width==525?740:original.Height);
                    foreach(var name in new[]{"Violet","Orange","Ocean","Emerald","Rose"}){
                        await Eval("apply({...pref.theme,name:'"+name+"',bg:'"+name+"',color:themes['"+name+"'][0]})");
                        await Task.Delay(350);
                        await AssertUI("Wordmark "+width+" "+name,"(()=>{const a=document.querySelector('.word svg').getBoundingClientRect(),b=$('search').getBoundingClientRect();return a.height>0&&Math.abs(a.width/b.width-.53)<.005&&Math.abs(a.left+a.right-b.left-b.right)<2&&a.bottom<b.top&&!document.querySelector('.word div')})()");
                        await AssertUI("Theme logo "+name,"getComputedStyle(document.querySelector('.brand'),'::before').backgroundImage.includes(getComputedStyle(document.querySelector('.sparkles')).color)");
                        await Snapshot(name+width,ui.CoreWebView2);
                    }
                }
                Size=original;await Eval("apply(pref.theme)");await Task.Delay(500);
            }
            await VerifyDesktop();
            return;
        }
        Log(await Eval("JSON.stringify([innerWidth,innerHeight,tabs.size,document.querySelectorAll('.card').length,devicePixelRatio])"));
        await Snapshot("home",ui.CoreWebView2);
        await Eval("act('themes')");
        await Task.Delay(500);await Snapshot("themes",ui.CoreWebView2);
        await Eval("act('preset','Ocean');act('preset','Violet');act('close');navigate('https://example.com/');openAI(-1)");
        for(int i=0;i<30;i++){
            await Task.Delay(1000);
            if(pages.ContainsKey(-1)&&pages.ContainsKey(1)&&pages[-1].status>0&&pages[1].status>0)break;
        }
        await Task.Delay(1600);
        foreach(var p in new List<Page>(pages.Values)){
            Log(p.id+" "+p.view.Bounds+" "+p.status+" "+p.view.Visible+" "+p.view.CoreWebView2.DocumentTitle);
            if(p.view.Visible)await Snapshot("site"+p.id,p.view.CoreWebView2);
        }
        Log(await Eval("JSON.stringify(active())"));
        await Eval("both();");
        for(int i=0;i<6;i++) {
            await Task.Delay(5000);
            Log("Gemini status "+pages[-2].status+" "+pages[-2].view.CoreWebView2.DocumentTitle);
            if(pages[-2].status!=0){ await Task.Delay(3000); break; }
        }
        foreach(var p in new List<Page>(pages.Values)){
            Log(p.id+" "+p.view.Bounds+" "+p.status+" "+p.view.Visible+" "+p.view.CoreWebView2.DocumentTitle);
            if(p.id==-2 && p.view.Visible)await Snapshot("site-2",p.view.CoreWebView2);
        }
        Log("Both "+pages[-1].view.Visible+" "+pages[-2].view.Visible);
        await WindowPreview("both");
        await Snapshot("shell",ui.CoreWebView2);
        await Eval("openAI(-1);");
        await Task.Delay(400);
        Log("Switch back "+pages[-1].view.Visible+" "+pages[-2].view.Visible);
        await WindowPreview("withAI");
        await Eval("closeAI();act('bookmark');createNewTab(true);");
        await Task.Delay(500);
        Log(await Eval("JSON.stringify([tabs.size,tabs.get(1).isFavorite])"));
        await Eval("act('close');act('favorites')");
        await Task.Delay(450);
        Log(await Eval("document.querySelector('#dialog').innerText"));
        await Eval("act('history')");
        await Task.Delay(450);
        Log(await Eval("document.querySelector('#dialog').innerText"));
        await Eval("dismiss();act('orientation');act('new')");
        await Task.Delay(650);
        await Snapshot("sidebar",ui.CoreWebView2);
        Log("done");
        Close();
    }
}
#endif

