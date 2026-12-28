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
            if(shellPresented && await Eval("document.readyState==='complete' && !!active()")=="true")break;
        }
        await Task.Delay(400);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--groups-access-fixture")>=0){await GroupsAccessFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--account-transport-fixture")>=0){await AccountTransportFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--account-live-fixture")>=0){await AccountLiveFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--polish-fixture")>=0){await PolishFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--domain-reputation-fixture")>=0){await DomainReputationFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--privacy-surface-fixture")>=0){await PrivacySurfaceFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--search-gesture-fixture")>=0){await SearchFixture();return;}
        if(Array.Exists(Environment.GetCommandLineArgs(),v=>v.StartsWith("--session-persistence-"))){await SessionPersistenceFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--motion-perf-fixture")>=0){await MotionPerfFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--motion-fixture")>=0){await MotionFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--download-history-reopen-fixture")>=0){await DownloadHistoryReopenFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--external-link-fixture")>=0){await ExternalLinkFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--external-app-fixture")>=0){await ExternalAppFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--download-flow-fixture")>=0){await DownloadFlowFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--background-retry-fixture")>=0){await BackgroundRetryFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--foreground-popup-fixture")>=0){await ForegroundPopupFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--background-links-fixture")>=0){await BackgroundLinksFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tab-tree-fixture")>=0){await TabTreeFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--security-audit-fixture")>=0){await SecurityAuditFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video-translate-fixture")>=0){await VideoTranslateFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-media-fixture")>=0){await ArcMediaFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-live-widgets-fixture")>=0){await ArcLiveWidgetsFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--site-notifications-fixture")>=0){await SiteNotificationsFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-custom-fixture")>=0){await ArcCustomFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-ai-fixture")>=0){await ArcAIFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-image-translation-fixture")>=0){await ArcImageTranslationFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--chat-dismiss-fixture")>=0){await ChatDismissFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bumper-fixture")>=0){await BumperFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bumper-choices-fixture")>=0){await BumperChoicesFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--home-ask-focus-fixture")>=0){await HomeAskFocusFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bumper-gateway-fixture")>=0){await BumperGatewayFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bumper-gemini-fixture")>=0){await BumperGeminiFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video-gemini-native-fixture")>=0){await VideoGeminiNativeFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bumper-speech-fixture")>=0){await BumperSpeechFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--voice-input-fixture")>=0){await VoiceInputFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tray-background-fixture")>=0){await TrayBackgroundFixture(false);return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tray-exit-fixture")>=0){await TrayBackgroundFixture(true);return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--profile-security-fixture")>=0){await ProfileSecurityFixture(false);return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--profile-security-reopen")>=0){await ProfileSecurityFixture(true);return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--shell-audit-fixture")>=0){await ShellAuditFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--glass-context-fixture")>=0){await GlassContextFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-layout-fixture")>=0){await ArcLayoutFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--pip-lifecycle-fixture")>=0){await PipLifecycleFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--clay-fixture")>=0){await ClayFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--home-pins-fixture")>=0){await HomePinsFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--store-bridge-fixture")>=0){await StoreBridgeFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--avatar-editor-fixture")>=0){await AvatarEditorFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dialog-fit-fixture")>=0){await DialogFitFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tab-hover-fixture")>=0){await TabHoverFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dock-fixture")>=0){await MinimizeRestoreFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--panel-side-fixture")>=0){await PanelSideFixture();return;}
        string welcomeFixture=Environment.GetEnvironmentVariable("GLASS_WELCOME_FIXTURE");
        if(welcomeFixture!=null){
            await WelcomeReinstallFixture(welcomeFixture);Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--black-screen-fixture")>=0){await BlackScreenFixture();return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--focus-style-fixture")>=0){
            Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
            await Eval("dismiss();pref.widgets={...pref.widgets,todo:true};renderWidgets()");
            foreach(var theme in new[]{"Violet","Ocean","Emerald","Rose","Orange","Lagoon","Ruby"}){
                await Eval("Object.assign(pref.theme,{name:'"+theme+"',bg:'"+theme+"',color:themes['"+theme+"'][0]});apply(pref.theme);$('taskText').focus()");
                await AssertUI("Task focus "+theme,"document.activeElement===$('taskText')&&getComputedStyle($('taskText')).outlineStyle==='none'&&getComputedStyle($('taskForm')).boxShadow!=='none'");
                await Eval("$('query').focus()");
                await AssertUI("Search focus "+theme,"getComputedStyle($('query')).outlineStyle==='none'&&getComputedStyle($('search')).boxShadow!=='none'");
            }
            await Eval("Object.assign(pref.theme,{name:'Orange',bg:'Orange',color:themes.Orange[0]});apply(pref.theme);$('taskText').focus()");
            await WindowPreview("OrangeTaskFocus");
            await Eval("$('taskText').focus()");
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyDown\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9,\"nativeVirtualKeyCode\":9}");
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyUp\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9,\"nativeVirtualKeyCode\":9}");
            await AssertUI("Keyboard button remains visibly focused","document.activeElement===document.querySelector('#taskForm button')&&document.activeElement.matches(':focus-visible')&&getComputedStyle(document.activeElement).outlineStyle==='solid'");
            await Eval("document.documentElement.classList.add('daylight');$('taskText').focus()");
            await AssertUI("Light theme grouped field","getComputedStyle($('taskText')).outlineStyle==='none'&&getComputedStyle($('taskForm')).boxShadow!=='none'");
            await Eval("document.documentElement.classList.remove('daylight')");
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia","{\"features\":[{\"name\":\"forced-colors\",\"value\":\"active\"}]}");
            await Task.Delay(180);
            await AssertUI("Forced-colors focus preserved","matchMedia('(forced-colors: active)').matches&&getComputedStyle($('taskForm')).outlineStyle==='solid'&&getComputedStyle($('taskText')).outlineStyle==='none'");
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia","{\"features\":[]}");
            await Task.Delay(180);
            await Eval("feedbackDialog();document.querySelector('#feedbackForm textarea').focus()");
            await AssertUI("Standalone textarea focus","getComputedStyle(document.querySelector('#feedbackForm textarea')).outlineStyle==='solid'&&getComputedStyle(document.querySelector('#feedbackForm textarea')).outlineColor!=='rgb(244, 237, 255)'");
            await Eval("dismiss();openConfig('Поиск');$('findSetting').focus()");
            await AssertUI("Settings grouped field focus","getComputedStyle($('findSetting')).outlineStyle==='none'&&getComputedStyle(document.querySelector('.configSearch')).boxShadow!=='none'");
            Log("FOCUS STYLE FIXTURE PASS");Close();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--profile-name-fixture")>=0){
            Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
            await Eval("dismiss();glassLogin='g_0123456789abcdef0123456789ab';profileMenu()");
            await AssertUI("External account default","document.querySelector('[data-glass-profile-name]').textContent==='Профиль Glass'&&!$('profileButton').title.includes('g_0123')");
            await Eval("$('glassOpenAppearance').click();$('glassProfileNameInput').value='  Тест Glass  ';$('glassProfileNameForm').requestSubmit()");
            await AssertUI("Profile saves name","localProfileName()==='Тест Glass'&&$('profileButton').title.includes('Тест Glass')&&glassLogin==='g_0123456789abcdef0123456789ab'");
            await Eval("$('glassProfileBack').click()");
            await AssertUI("Profile shows renamed identity","document.querySelector('[data-glass-profile-name]').textContent==='Тест Glass'");
            await Eval("$('glassProfileSettings').click();$('profileSettingsPhoto').click();$('glassProfileNameInput').value='<img src=x onerror=alert(1)>'; $('glassProfileNameForm').requestSubmit();$('glassProfileBack').click()");
            await AssertUI("Name is escaped","document.querySelector('[data-glass-profile-name]').textContent.startsWith('<img')&&!document.querySelector('[data-glass-profile-name] img')");
            await Eval("glassLogin='another-user';profileMenu()");
            await AssertUI("Account isolation","localProfileName()===''&&document.querySelector('[data-glass-profile-name]').textContent==='another-user'");
            await Eval("glassLogin='g_0123456789abcdef0123456789ab';profileSettings();$('profileSettingsPhoto').click()");
            await AssertUI("Retained per account","$('glassProfileNameInput').value.startsWith('<img')");
            await Eval("$('glassProfileNameInput').value='';$('glassProfileNameForm').requestSubmit();$('glassProfileBack').click()");
            await AssertUI("Reset restores default","localProfileName()===''&&document.querySelector('[data-glass-profile-name]').textContent==='Профиль Glass'");
            await Eval("glassLogin='';profileMenu();$('glassOpenAppearance').click();$('glassProfileNameInput').value='Гость';$('glassProfileNameForm').requestSubmit();$('glassProfileBack').click()");
            await AssertUI("Guest name independent","localProfileName()==='Гость'&&document.querySelector('[data-glass-profile-name]').textContent==='Гость'");
            await WindowPreview("ProfileName");
            Log("PROFILE NAME FIXTURE PASS");Close();return;
        }
        var fixture=Array.Find(Environment.GetCommandLineArgs(),v=>v.StartsWith("--recovery-fixture-"));
        if(fixture!=null){
            Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
            if(fixture.EndsWith("-seed")) {
                await AssertUI("No prompt on fresh start","modal!=='sessionRecovery'");
                await Eval("dismiss();let id=createNewTab(false);Object.assign(tabs.get(id),{home:false,uri:'https://sample.invalid/recover.html',title:'Saved fixture',lazy:true,pinned:true});drawTabs();saveSession()");
                await AssertUI("Two tabs saved","JSON.parse(localStorage.getItem(sessionKey)).tabs.length===2");
            } else if(fixture.EndsWith("-accept")||fixture.EndsWith("-decline")) {
                await AssertUI("Prompt before restoration","modal==='sessionRecovery'&&tabs.size===1&&JSON.parse(localStorage.getItem(sessionKey)).tabs.length===2");
                await WindowPreview("CrashRecovery");
                if(fixture.EndsWith("-accept")){
                    await Eval("document.querySelector('[data-act=acceptRecovery]').click()");
                    await AssertUI("Tabs recovered after acceptance","modal===''&&tabs.size===2&&[...tabs.values()].some(t=>t.pinned&&t.lazy&&t.title==='Saved fixture')");
                } else {
                    await Eval("document.querySelector('[data-act=declineRecovery]').click()");
                    await AssertUI("Decline leaves a new tab","modal===''&&tabs.size===1&&JSON.parse(localStorage.getItem(sessionKey)).tabs.length===1");
                }
            } else {
                await AssertUI("Automatic restore after clean shutdown","modal!=='sessionRecovery'&&tabs.size===2&&[...tabs.values()].some(t=>t.pinned&&t.lazy&&t.title==='Saved fixture')");
            }
            Log("Recovery fixture done");Close();return;
        }
        bool fresh=!incognito&&Array.IndexOf(Environment.GetCommandLineArgs(),"--reopen")<0;
        if(fresh)for(int i=0;i<50&&await Eval("modal==='glassTour'")!="true";i++)await Task.Delay(100);
        bool welcome=await Eval("modal==='glassTour'&&!!$('glassTourTitle')")=="true";
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--online")<0)Check("Welcome eligibility",welcome==fresh);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--crash-reopen")>=0){
            await AssertUI("Prompt before restoration","modal==='sessionRecovery'&&tabs.size===1");
            await Eval("document.querySelector('[data-act=acceptRecovery]').click()");
            await AssertUI("Recovered 50 tabs","tabs.size===50&&[...tabs.values()].filter(t=>t.lazy).length===49&&active().home");
            Check("No background renderers",pages.Count==0);
            await Eval("switchToTab([...tabs.keys()][1])");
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
            await AssertUI("Tour acknowledged", "localStorage.getItem('glass.welcome')==='1'");
            await Eval("dismiss();welcome()");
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
                        await AssertUI("Wordmark "+width+" "+name,"(()=>{const a=document.querySelector('.word svg').getBoundingClientRect(),b=$('search').getBoundingClientRect();return a.height>0&&a.width/b.width>=.30&&a.width/b.width<=.65&&Math.abs(a.left+a.right-b.left-b.right)<2&&a.bottom<b.top&&!document.querySelector('.word div')})()");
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

