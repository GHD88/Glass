#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task GroupsAccessFixture(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing"));
        File.WriteAllText(Path.Combine(DeviceRoot,"access.html"),"<title>Page for testing</title><article>Local page fixture</article>");
        await Eval("dismiss();window.qaAccessErrors=[];addEventListener('error',e=>qaAccessErrors.push(e.message));window.a1=createNewTab(true,'https://sample.invalid/access.html')");
        await WaitBackground("active().title==='Page for testing'&&!active().isLoading");
        await Eval("window.a2=createNewTab(false);Object.assign(tabs.get(a2),{uri:'https://sample.invalid/other',home:false,title:'Other',lazy:true});editTabGroup(a1)");
        await Eval("$('clusterTitle').value='Документы';$('clusterFilter').value='Other';$('clusterFilter').dispatchEvent(new Event('input'))");
        await AssertUI("Filtered checklist","$$('.clusterList label:not([hidden])').length===1");
        await Eval("$('clusterSite').click();$('clusterSaveHome').checked=true;$('clusterForm').requestSubmit()");
        await AssertUI("Two related tabs and saved copy","liveGroup(tabs.get(a1))===liveGroup(tabs.get(a2))&&liveGroup(tabs.get(a1)).title==='Документы'&&space().groups.at(-1).links.length===2");
        await Eval("document.querySelector('.groupChip').click()");
        await AssertUI("Collapse without closing or switching the active page","tabs.has(a1)&&tabs.has(a2)&&activeTabId===a1&&!$('tab-'+a1).hidden&&$('tab-'+a2).hidden&&JSON.parse(localStorage.getItem(sessionKey)).tabs.some(t=>t.cluster?.folded)");
        await Eval("switchToTab(a1);editTabGroup(a1);document.querySelector('[data-act=clusterNewTab]').click()");
        await AssertUI("New member and auto expand","!liveGroup(active()).folded&&active().group===tabs.get(a1).group&&active().home");
        await Eval("switchToTab(a1);act('prompt');act('source','summary')");
        await Task.Delay(350);
        Check("Off by default",!aiPageAccess);
        await AssertUI("Nothing attached","!draft&&!sources.length");
        await Eval("document.querySelector('#side [data-ai-access]').click();act('source','summary')");
        await WaitBackground("draft.includes('Local page fixture')");
        Check("Opt in reaches Windows",aiPageAccess);
        await Eval("document.querySelector('#side [data-ai-access]').click();act('clearDraft');act('source','summary')");
        await Task.Delay(300);
        Check("Turned off",!aiPageAccess);
        await AssertUI("Revoked access and no errors","!draft&&!sources.length&&!qaAccessErrors.length");
        await WindowPreview("GroupsAccess");
        Log("GROUPS ACCESS PASS");Close();
    }
}
#endif
