#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task ShellAuditFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();window.auditErrors=[];addEventListener('error',e=>auditErrors.push(e.message));act('configPage','Внешний вид');");
        var sections=json.Deserialize<string[]>(await Eval("configPages.map(v=>v[0])"));
        foreach(var section in sections){
            await Eval("Array.from(document.querySelectorAll('#sections button')).find(b=>b.dataset.arg==="+jsQuote(section)+").click()");
            await Task.Delay(150);
            await AssertUI("Settings section "+section,"document.querySelector('#sectionBody').getAttribute('aria-label')==="+jsQuote(section)+"&&document.querySelector('#sectionBody').childElementCount>0");
        }
        await Eval("act('configPage','Внешний вид');$('findSetting').value='шрифт';$('findSetting').dispatchEvent(new Event('input',{bubbles:true}))");
        await AssertUI("Search finds typography","wordsMatch(configPages[0][2],'шрифт')&&settingTargets.some(t=>t[1]==='Шрифт интерфейса')");
        await AssertUI("G search finds appearance","glassCommand.search('шрифт').some(t=>t[3]==='Внешний вид')");
        await Eval("act('home');window.auditHistory=false;addHistoryItem({uri:'https://sample.invalid/audit-history.html',title:'Audit history',timestamp:new Date()},()=>auditHistory=true)");
        await WaitBackground("auditHistory");
        File.WriteAllText(Path.Combine(DeviceRoot,"audit-history.html"),"<title>Audit history</title><p>Audit</p>");
        await Eval("act('history')");
        await WaitBackground("records.some(v=>v.uri==='https://sample.invalid/audit-history.html')&&!!document.querySelector('#entries [data-act=visit]')");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#entries .entry:has([title='https://sample.invalid/audit-history.html']) > small"),"https://sample.invalid/audit-history.html","History time-row middle click in background");
        await AssertUI("History stays open after middle click","libraryType==='history'&&!$('library').hidden");
        await Eval("closeLibrary(false);act('gNotes')");
        await AssertUI("G notes opens side panel","!!$('glassNotesHead')&&!$('library').hidden");
        await Eval("closeLibrary(false);act('gNoise')");
        await AssertUI("G audible tabs tool opens","!$('overlay').hidden&&!!$('dialog').querySelector('.content')");
        await Eval("dismiss();act('gDuplicates')");
        await AssertUI("G duplicates opens","!$('overlay').hidden&&!!$('dialog').querySelector('.content')");
        await Eval("dismiss();act('gProfile')");
        await AssertUI("G profile opens","!$('overlay').hidden&&modal.includes('glassProfile')");
        await Eval("dismiss();act('gServices')");
        await AssertUI("G services opens","!$('overlay').hidden&&!!$('dialog').querySelector('.content')");
        await Eval("dismiss();act('gTour')");
        await AssertUI("G welcome tour opens","modal==='glassTour'&&!$('overlay').hidden");
        await Eval("dismiss();act('feedback')");
        await AssertUI("Feedback form opens without sending","!!$('feedbackForm')&&!$('overlay').hidden");
        await Eval("dismiss();act('favorites')");
        await AssertUI("Bookmarks panel opens","libraryType==='favorites'&&!$('library').hidden");
        await Eval("closeLibrary(false);act('menu')");
        await AssertUI("Main menu opens","!$('overlay').hidden&&!!$('dialog').querySelector('.content')");
        await AssertUI("No JavaScript errors during shell audit","auditErrors.length===0");
        Log("SHELL AUDIT PASS");Close();
    }
}
#endif
