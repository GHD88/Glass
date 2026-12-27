#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task SessionPersistenceFixture(){
        string stage=Array.Find(Environment.GetCommandLineArgs(),a=>a.StartsWith("--session-persistence-"));
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        if(stage.EndsWith("-seed")){
            await AssertUI("Fresh ordinary window","!incognito&&tabs.size===1&&modal!=='sessionRecovery'");
            File.WriteAllText(Path.Combine(DeviceRoot,"session-selected.html"),"<title>Session selected</title><p>Session selected</p>");
            await Eval("dismiss();window.qaSessionSelected=createNewTab(true,'https://sample.invalid/session-selected.html');");
            for(int i=0;i<80&&await Eval("!active().isLoading&&active().title==='Session selected'")!="true";i++)await Task.Delay(150);
            await AssertUI("Real selected page","active().title==='Session selected'&&!active().isLoading");
            await Eval("window.qaSessionBack=createNewTab(false);Object.assign(tabs.get(qaSessionBack),{home:false,uri:'https://sample.invalid/session-back.html',title:'Background saved',lazy:true,pinned:true});drawTabs(true);");
            await Eval("window.qaSessionPopup=createNewTab(false);Object.assign(tabs.get(qaSessionPopup),{home:false,uri:'https://sample.invalid/download.zip',popupIntent:{opener:qaSessionSelected}});drawTabs(true);");
            await AssertUI("Three committed tabs and active index saved","(()=>{let s=JSON.parse(localStorage.getItem(sessionKey));return s.tabs.length===3&&s.active===1&&s.tabs[2].pinned&&s.tabs.every(t=>!t.uri.endsWith('download.zip'))})()");
        }else if(stage.EndsWith("-restore")){
            await AssertUI("Automatic clean restore without prompt","modal!=='sessionRecovery'&&tabs.size===3&&active().uri==='https://sample.invalid/session-selected.html'");
            await AssertUI("Background tab remains lazy and pinned","[...tabs.values()].some(t=>t.uri.endsWith('/session-back.html')&&t.pinned&&t.lazy)");
            for(int i=0;i<80&&await Eval("!active().isLoading&&active().title==='Session selected'")!="true";i++)await Task.Delay(150);
            await AssertUI("Selected page loads automatically","active().title==='Session selected'&&!active().lazy&&!active().isLoading");
            Check("Only selected renderer created",pages.Count==1);
            await Eval("for(const id of [...tabs.keys()])closeTab(id);");
            await AssertUI("Explicit closing leaves one fresh tab","tabs.size===1&&active().home");
            await AssertUI("No stale background in current or fallback snapshot","[sessionKey,sessionKey+'.fallback'].every(k=>{let s=JSON.parse(localStorage.getItem(k));return s.tabs.length===1&&s.tabs[0].home})");
        }else if(stage.EndsWith("-empty")){
            await AssertUI("Closed tabs stay closed after another restart","modal!=='sessionRecovery'&&tabs.size===1&&active().home");
            await Eval("dismiss();act('recentFiles')");
            await AssertUI("Download popup contains explicit history button","modal==='recentFiles'&&document.querySelector('#dialog [data-act=downloads]')?.textContent.includes('История загрузок')");
            await Eval("document.querySelector('#dialog [data-act=downloads]').click()");
            await AssertUI("History button opens searchable list","libraryType==='downloads'&&!!$('downloadFilter')");
            await Eval("closeLibrary();act('gMenu');$('findAction').value='история загрузок';$('findAction').dispatchEvent(new Event('input'))");
            await AssertUI("History is discoverable in G search","!!document.querySelector('#actions [data-act=downloads]')");
            await Eval("document.querySelector('#actions [data-act=downloads]').click()");
            await AssertUI("G result opens download history","libraryType==='downloads'&&!!$('downloadFilter')");
        }else if(stage.EndsWith("-private")){
            await AssertUI("Private window has no ordinary history","incognito&&tabs.size===1&&active().home&&modal!=='sessionRecovery'");
            await Eval("dismiss();createNewTab(false);drawTabs(true);");
            await AssertUI("Private state not saved","localStorage.getItem(sessionKey)===null");
        }
        Log("Session persistence fixture done "+stage);Close();
    }
}
#endif
