#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    void Check(string name,bool ok){
        Log(name+" "+ok);
        if(!ok)throw new InvalidOperationException(name);
    }
    async Task VerifyDesktop(){
        bool reloaded=Array.IndexOf(Environment.GetCommandLineArgs(),"--reopen")>=0;
        Log("Start "+Shell+" "+reloaded);
        Check("UI privacy",ui.CoreWebView2.Profile.IsInPrivateModeEnabled==incognito);
        Check("Rules",rules.Count>50000 && Block("https://pagead2.googlesyndication.com/sample.gif") && !Block("https://example.com/"));
        rules.Add("ad.invalid");
        if(reloaded){
            await AssertUI("Orange persisted","pref.theme.name==='Orange'&&pref.theme.bg==='Orange'&&document.body.dataset.theme==='Orange'&&pref.theme.color==='#ff852b'");
            Check("Orange window restored",iconTheme=="Orange");
            await AssertUI("Widgets restored","pref.timerFirst&&enabledWidget('timer')&&enabledWidget('todo')&&space().tasks[0].done");
            Check("Restart",await Eval("tabs.size===2 && tabs.get(1).pinned && tabs.get(1).lazy && activeTabId===2")== "true" && pages.Count==0);
            await Eval("act('switch',1)");
            await Task.Delay(2200);
            Check("Lazy restore",pages.Count==1 && pages[1].view.Visible && pages[1].loaded);
            await AssertUI("Saved width","pref.pc.width===460");
            await Eval("act(\"favorites\")");await Task.Delay(500);await AssertUI("Saved bookmark","records.some(r=>r.uri.endsWith(\"walk.html\"))");
            await VerifyExtras();Log("Restart done");Close();return;
        }
        await AssertUI("Violet default","pref.theme.name==='Violet'");
        await AssertUI("Broken preferences","recoverSettings(()=>'{').theme.name==='Violet'&&recoverSettings(()=>{throw Error()}).space===0&&recoverSettings(k=>k==='glass.good'?JSON.stringify({...pref,engine:'Bing'}):'[]').engine==='Bing'");
        await Eval("window.addEventListener('error',e=>host('testError',{message:e.message+' at '+e.filename+':'+e.lineno}))");
        Check("Fresh state",await Eval("tabs.size===1 && !active().uri")=="true");
        Check("No sites requested at startup",pages.Count==0 &&
            (!webEnv.IsValueCreated || (!incognito && firstPageStandby!=null &&
                !firstPageStandby.Visible &&
                (firstPageStandby.CoreWebView2==null || string.IsNullOrEmpty(firstPageStandby.CoreWebView2.Source) ||
                    firstPageStandby.CoreWebView2.Source=="about:blank"))));
        if(!incognito){
            await AssertUI("Private shortcut","$('privateNew').offsetWidth>0");
            await Eval("window.beforeDrawer=$('search').getBoundingClientRect().left;document.querySelector('[data-act=themeDrawer]').click()");
            await Task.Delay(400);
            await AssertUI("Drawer","modal==='themes'&&$('dialog').getBoundingClientRect().left>innerWidth/2&&Math.abs($('search').getBoundingClientRect().left-window.beforeDrawer)<1&&tabs.size===1");
            await WindowPreview("Themes091");
            await Eval("act('preset','Lagoon');Object.assign(themeEdit,{mode:'light',live:true});previewTheme()");
            await Task.Delay(600);
            await AssertUI("Light Lagoon","document.documentElement.classList.contains('daylight')&&document.body.classList.contains('living')&&pref.theme.name==='Lagoon'");
            await AssertUI("Day cycle","daytime({mode:'auto',day:'20:00',night:'07:00'},'01:30')&&!daytime({mode:'auto',day:'08:00',night:'20:00'},'20:00')");
            await WindowPreview("Light092");
            await Eval("act('escape');space().quick.push({title:'GitHub',uri:'https://github.com/'});$('query').focus();$('query').value='git';$('query').dispatchEvent(new Event('input'))");
            await Task.Delay(550);
            await AssertUI("Local suggestions","!$('addressMatches').hidden&&matchItems.some(x=>x.title==='GitHub')");
            await Eval("$('query').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true}))");
            await AssertUI("Match navigation","highlight===0");
            await WindowPreview("Hints092");
            await Eval("act('escape');space().quick.pop();$('query').value='';$('query').blur();act('themeDrawer');act('preset','Ruby');themeEdit.mode='dark';previewTheme();act('escape')");
            await Task.Delay(500);await WindowPreview("Ruby092");
            await Eval("act('themeDrawer')");
            await Eval("act('preset','Ocean');act('resetTheme');act('escape')");
            await AssertUI("Theme return","!modal&&pref.theme.name==='Violet'&&active().home");
        }
        await Snapshot(incognito?"private":"home",ui.CoreWebView2);
        File.WriteAllText(Path.Combine(Root,"testing","page.html"),"<!doctype html><meta charset=utf-8><title>Страница для проверки</title><article><h1>Проверка вкладки</h1><p>GLASS test</p></article><a download='sample.txt' href='sample.txt'>download</a><img src='https://ad.invalid/sample.gif'>");
        File.WriteAllText(Path.Combine(Root,"testing","sample.txt"),"GLASS test");
        await Eval("navigate('https://sample.invalid/page.html')");
        for(int i=0;i<60;i++){
            await Task.Delay(200);
            if(pages.ContainsKey(1)&&pages[1].loaded&&pages[1].view.CoreWebView2.DocumentTitle.Contains("проверки"))break;
        }
        for(int i=0;i<60;i++){await Task.Delay(250);if(i>=6&&blocked>0&&await Eval("(incognito||thumbnails.has(1))&&!active().isLoading")=="true")break;}
        var page=pages[1];
        var web=page.view.CoreWebView2;
        Log(await Eval("JSON.stringify([active().title,thumbnails.size,active().historyItemId])"));
        Check("Search rules",IsResults("https://www.google.com/search?q=glass")&&IsResults("https://ya.ru/search/?text=glass")&&!IsResults("https://example.com/search"));
        Check("Search tint",await web.ExecuteScriptAsync("!!document.getElementById('glass-search-style')")=="true");
        if(incognito)await AssertUI("Private sync off","!connectAction('connect')&&!deviceFolder");
        if(incognito)Check("No private autofill",!web.Settings.IsPasswordAutosaveEnabled&&!web.Settings.IsGeneralAutofillEnabled);
        Check("Page privacy",web.Profile.IsInPrivateModeEnabled==incognito);
        Check("Subresource blocked",blocked>=1);
        if(!incognito){
            await Eval("act('address')");await Task.Delay(350);
            await Eval("space().quick.push({title:'Discord',uri:'https://discord.com/'});$('url').value='discord';$('url').dispatchEvent(new Event('input'))");
            for(int n=0;n<12&&await Eval("matchItems.some(x=>x.title==='Discord')")!="true";n++)await Task.Delay(200);
            Log(await Eval("[$('url').value,matchGeneration,matchSource?.id,matchItems.map(x=>x.title),document.visibilityState]"));
            await AssertUI("Address suggestions","$('addressMatches').offsetHeight<110&&matchSource===$('url')&&matchItems.some(x=>x.title==='Discord')");
            await Task.Delay(180);Check("Suggestions above webview",exclusion.Width>100 && exclusion.Height>20 && page.view.Region!=null);
            await WindowPreview("Address092");
            await AssertUI("Local suggestions before network consent","pref.networkHints!==true&&!matchResults?.nativePending");
            await Eval("window.qaConsent=pref.networkHints;pref.networkHints=true;clearMatches();$('url').focus();$('url').value='windows';suggestLocal($('url'),matchGeneration,true)");
            const string received="matchItems.some(t=>t.label==='Из сети · Google'&&t.searchCommit)";
            for(int j=0;j<54&&await Eval(received)!="true";j++)await Task.Delay(150);
            Log("Google suggestions "+await Eval(received));
            await WindowPreview("Google098");
            await Eval("clearMatches();pref.networkHints=window.qaConsent;$('url').value='discord';$('url').dispatchEvent(new Event('input'))");await Task.Delay(550);
            await Eval("act('escape');space().quick.pop();$('url').blur()");
            await Task.Delay(250);
            await AssertUI("Suggestions dismissed","$('addressMatches').hidden&&active().uri.includes('sample.invalid')");
        }
        Check("Preview privacy",await Eval("thumbnails.has(1)")== (incognito?"false":"true"));
        await Eval("host('peek',{tabId:1,x:12,y:44,w:245,title:'Preview',url:'sample.invalid',image:thumbnails.get(1)||''})");
        for(int i=0;i<20&&(peek==null||!peek.Visible);i++)await Task.Delay(120);
        Check("Native hover",peek!=null && peek.Visible && (incognito?peek.Height<140:peek.Height>140));
        await Eval("host('hidePeek')");
        Check("History",await Eval("active().historyItemId>0")== (incognito?"false":"true"));
        await Eval("act('prompt');act('source','summary')");
        await Task.Delay(250);
        Check("Page access is opt-in in a new window",!aiPageAccess&&await Eval("!aiPageAccess&&!draft&&!document.querySelector('[data-ai-access]').checked")=="true");
        await Eval("document.querySelector('#side [data-ai-access]').click();act('source','summary')");
        await Task.Delay(700);
        Check("Draft",await Eval("draft.includes('GLASS test')")=="true");
        Check("Native permission follows the switch",aiPageAccess);
        await Eval("window.oldQuestion=draft;window.priorQA=activeTabId;window.askHome=createNewTab();$('query').value='Как устроен Glass?';act('ask')");
        await AssertUI("Search has separate composer","$('homeAsk')&&$('homeAsk').querySelector('textarea').value==='Как устроен Glass?'");
        await Eval("act('ask')");
        await AssertUI("Ask toggles","!$('homeAsk')&&draft===oldQuestion");
        await Eval("act('ask');$('homeAsk').requestSubmit()");
        await AssertUI("Search opens chat on submit","viewMode==='bumper'&&!$('side').hidden&&$('bumperLog').textContent.includes('Как устроен Glass?')&&draft===oldQuestion");
        await Eval("switchToTab(priorQA)");
        await Eval("act('prompt');act('clearDraft');$('question').value='Как устроен Glass?';$('question').dispatchEvent(new Event('input'))");
        await Eval("act('source','discuss')");
        await Task.Delay(700);
        await AssertUI("Discuss current page","draft.startsWith('Как устроен Glass?')&&draft.includes('GLASS test')&&sources.length===1");
        await Eval("act('clearDraft');act('undoDraft');$('query').value=''");
        await AssertUI("Recover draft","draft.includes('GLASS test')&&sources.length===1&&$('question').value===draft");
        await Eval("dismiss()");
        await Task.Delay(300);
        await web.ExecuteScriptAsync("window.getSelection().selectAllChildren(document.querySelector('p'))");
        await Eval("act('prompt');act('source','translate')");
        await Task.Delay(550);
        Check("Selection",await Eval("draft.startsWith(captions.translate) && draft.endsWith('GLASS test')")=="true");
        File.WriteAllText(Path.Combine(Root,"testing","second.html"),"<!doctype html><meta charset=utf-8><title>Вторая вкладка</title><article>Second example</article>");
        await Eval("dismiss();switchToTab(askHome);navigate('https://sample.invalid/second.html')");
        for(int i=0;i<60;i++){
            await Task.Delay(150);
            if(await Eval("active().title==='Вторая вкладка'&&!active().isLoading")=="true")break;
        }
        await Eval("act('prompt');act('compareTabs');document.querySelector('.pick input').click();act('collectTabs')");
        for(int i=0;i<30&&await Eval("viewMode==='writer'&&sources.length===2")!="true";i++)await Task.Delay(200);
        Log("Comparison "+await Eval("[viewMode,activeTabId,batch,chosen.length,candidateTabs.length,[...tabs.values()].map(t=>[t.title,t.failure,t.isLoading]),$('toast').innerText]"));
        Check("Multiple pages",await Eval("draft.includes('GLASS test')&&draft.includes('Second example')&&viewMode==='writer'")=="true");
        await Snapshot("writer",ui.CoreWebView2);
        
        if(Environment.GetEnvironmentVariable("GLASS_TEST_MOCK")=="1"){
            await Eval("act('localOpen')");
            for(int retry=0;retry<50&&await Eval("localAI.model==='fixture'&&localAI.models.length===1")!="true";retry++)await Task.Delay(100);
            Check("Local list",await Eval("localAI.model==='fixture'&&localAI.models.length===1")=="true");
            await Eval("act('localSend')");
            for(int retry=0;retry<50&&await Eval("localAI.turns[1]?.content==='OK'")!="true";retry++)await Task.Delay(100);
            Check("Local reply",await Eval("localAI.turns[1]?.content==='OK'")=="true");
        }
        if(!incognito)await WorkspaceChecks();
        await Eval("closeAI();dismiss();closeTab(2)");
        await Eval("dismiss();act('pin',1);act('new')");
        await Task.Delay(450);
        Suspend(page,false);await Task.Delay(350);
        Check("Pin prevents automatic sleep",page.keepAwake&&!web.IsSuspended);
        await Eval("act('pin',1)");await Task.Delay(250);
        for(int i=0;i<30&&(page.keepAwake||Protected(page)||Busy(page));i++)await Task.Delay(100);
        Log("Sleep state "+Protected(page)+" "+SleepReason(page)+" "+await Eval("[activeTabId,!!tabs.get(1)?.pinned]"));
        Suspend(page,true);
        for(int i=0;i<30&&!web.IsSuspended;i++)await Task.Delay(100);
        Check("Suspend",web.IsSuspended);
        Check("Sleeping memory target",web.MemoryUsageTargetLevel==CoreWebView2MemoryUsageTargetLevel.Low);
        await Eval("act('switch',1)");
        for(int i=0;i<35&&(web.IsSuspended||!page.view.Visible);i++)await Task.Delay(150);
        Check("Resume",!web.IsSuspended && page.view.Visible);
        Check("Active memory target",web.MemoryUsageTargetLevel==CoreWebView2MemoryUsageTargetLevel.Normal);
        await Eval("act('pin',1)");
        await Eval("act('mute',1)");await Task.Delay(250);
        Check("Mute",web.IsMuted);
        await Eval("act('switch',[...tabs.keys()][1]);act('orientation');if(!incognito)act('arcQuickMode','arc')");
        await Task.Delay(500);
        Check("Vertical tabs",await Eval("!$('rail').hidden")=="true");
        Check("Memory",await Eval("!!localStorage.getItem(sessionKey)")==(incognito?"false":"true"));
        if(!incognito){
            await Eval("act('switch',1)");await Task.Delay(400);
            await web.ExecuteScriptAsync("document.querySelector('a').click()");
            for(int i=0;i<20&&downloads.Count==0;i++)await Task.Delay(150);
            if(downloads.Count==0)await web.ExecuteScriptAsync("document.querySelector('a').click()");
            for(int i=0;i<35 && !downloads.Values.Any(d=>d.op.State==CoreWebView2DownloadState.Completed);i++)await Task.Delay(350);
            await Eval("act('downloads')");
            await Task.Delay(500);
            Log("Downloads "+await Eval("JSON.stringify(transfers)"));
            Check("Download",downloads.Values.Any(d=>d.op.State==CoreWebView2DownloadState.Completed));
            await Eval("document.querySelector('#files [data-act=downloadMenu]').click()");
            Check("Download UI",await Eval("transfers[0].complete&&!!document.querySelector(\"[data-act=openFile]\")&&!!document.querySelector(\"[data-act=showFile]\")")== "true");
            await WindowPreview("Files");
            await Eval("dismiss();act('switch',[...tabs.keys()][1])");
            await Task.Delay(450);
        }
        if(!incognito){
            await Eval("act('themes');document.querySelector('[data-arg=Orange]').click()");
            await Task.Delay(750);
            await AssertUI("Orange preview","themeEdit.name==='Orange'&&pref.theme.name==='Orange'&&!document.querySelector('[data-act=apply]')&&document.querySelector('.presets .chosen').dataset.arg==='Orange'");
            Check("Orange window",iconTheme=="Orange");
            foreach(string preset in new[]{"Ocean","Rose","Emerald","Violet","Lagoon","Ruby","Orange"}){
                await Eval("act('preset','"+preset+"')");
                await Task.Delay(170);
                Check("Window icon "+preset,iconTheme==preset && SendMessage(Handle,0x7f,(IntPtr)1,IntPtr.Zero)!=IntPtr.Zero);
            }
            string link=System.IO.Path.Combine(System.Windows.Forms.Application.StartupPath,"test-icon.lnk");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic sample=shell.CreateShortcut(link);
            sample.TargetPath=System.Windows.Forms.Application.ExecutablePath;
            sample.Description="GLASS Browser";
            sample.Save();
            UpdateGlassShortcut(link,System.IO.Path.Combine(System.Windows.Forms.Application.StartupPath,"ui","icons","Orange.ico"));
            Check("Test shortcut",((string)shell.CreateShortcut(link).IconLocation).Contains("Orange.ico"));
            await Eval("act('section','Главная');document.querySelector('[data-widget=todo]').click();document.querySelector('[data-widget=timer]').click()");
            await WindowPreview("Orange-Settings");
            await Eval("$('configBack').click()");
            await Task.Delay(450);
            await AssertUI("Back closes settings","active().home&&![...tabs.values()].some(t=>t.config)");
            await Eval("act('orientation');act('arcQuickMode',pref.pc.vertical?'classic':'arc')");
            await Task.Delay(1000);
            await AssertUI("Orange applied","pref.theme.name==='Orange'&&active().home&&performance.getEntriesByType('resource').some(r=>r.name.endsWith('Orange.webp'))");
            await Eval("$('taskText').value='Проверить новую тему';$('taskForm').requestSubmit();document.querySelector('#taskList input').click();$('tickToggle').click()");
            await Task.Delay(1300);
            await AssertUI("Timer and task","remaining<1500&&deadline>0&&space().tasks[0].done");
            await Eval("$('tickToggle').click();$('tickReset').click()");
            await AssertUI("Timer reset","remaining===1500&&!deadline");
            await Eval("(()=>{const a=$('homeAuxWidgets').querySelector('[data-arc-widget=todo] .grip'),b=$('homeAuxWidgets').querySelector('[data-arc-widget=timer]'),dt=new DataTransfer();a.dispatchEvent(new DragEvent('dragstart',{dataTransfer:dt}));b.dispatchEvent(new DragEvent('drop',{dataTransfer:dt}))})()");
            await AssertUI("Widget order","(()=>{const order=JSON.parse(localStorage.getItem('glass.personal-tools.1')).order;return order.includes('timer')&&order.indexOf('timer')<order.indexOf('todo')&&!!$('homeAuxWidgets').firstElementChild.querySelector('#countdown')})()");
            await WindowPreview("Orange");
            Size=new System.Drawing.Size(525,740);await Task.Delay(550);
            Log("Widget geometry "+await Eval("['home','widgets','homeAuxWidgets','search'].map(id=>[id,$(id).clientWidth,$(id).scrollWidth])"));
            await AssertUI("Widgets fit" ,"$('home').scrollWidth<=$('home').clientWidth+1&&($('widgets').scrollWidth<=$('widgets').clientWidth+1||getComputedStyle($('widgets')).overflowX==='auto'&&$('widgets').offsetWidth<=$('home').clientWidth)");
            await WindowPreview("Orange-Narrow");
            Log(await Eval("[$('search').scrollWidth,$('search').clientWidth,$('query').offsetWidth]"));
            await AssertUI("Orange narrow","$$('#search button,#query').every(el=>el.getBoundingClientRect().right<=$('search').getBoundingClientRect().right)&&$('query').offsetWidth>140&&document.body.dataset.theme==='Orange'");
            await Eval("act('orientation');act('arcQuickMode',pref.pc.vertical?'classic':'arc')");
        }
        Log("Desktop done");Close();
    }
}
#endif

