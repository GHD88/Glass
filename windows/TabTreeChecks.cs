#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed partial class Glass {
    async Task TabTreeFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        string dir=DeviceRoot,origin=BackgroundSite;
        File.WriteAllText(Path.Combine(dir,"tree-parent.html"),"<title>Tree Parent</title><a id='child' target='_blank' href='tree-child.html'>Child</a><p style='height:4000px'>Read</p>");
        File.WriteAllText(Path.Combine(dir,"tree-child.html"),"<title>Tree Child</title><a id='other' target='_blank' href='tree-other.html'>Other</a>");
        File.WriteAllText(Path.Combine(dir,"tree-other.html"),"<title>Tree Other</title><p>Other</p>");
        await Eval("dismiss();window.qaTreeErrors=[];addEventListener('error',e=>qaTreeErrors.push(e.message));delete pref.pc.autoChildGroups;pref.pc.treeTabs=true;pref.pc.pageResume=true;pref.pc.vertical=true;railLayout();window.qaParent=createNewTab(true,'"+origin+"tree-parent.html')");
        int id=Int32.Parse(await Eval("qaParent"));
        Page parent=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(id,out parent)&&parent.loaded&&!parent.loading&&parent.view.CoreWebView2.Source==origin+"tree-parent.html")break;await Task.Delay(100);}
        Check("Parent page ready",parent!=null&&parent.loaded&&!parent.loading);
        await MiddleClick(parent.view.CoreWebView2,ClickPoint("#child"),"middle");
        await WaitBackground("[...tabs.values()].some(t=>t.uri==='"+origin+"tree-child.html'&&!t.popupIntent&&!t.isLoading)");
        await Eval("window.qaChild=[...tabs].find(([,t])=>t.uri==='"+origin+"tree-child.html')[0]");
        await AssertUI("Middle opens background and links to parent","activeTabId===qaParent&&treeParent(qaChild)===qaParent");
        await AssertUI("Auto group contains parent and child","liveGroup(tabs.get(qaParent))===liveGroup(tabs.get(qaChild))&&!!liveGroup(tabs.get(qaParent))");
        await AssertUI("Grouped tabs have a parent but align in the rail","treeDepth(qaChild)===1&&!$('tab-'+qaChild).classList.contains('treeChild')&&!$('tab-'+qaChild).querySelector('.groupToggle')");
        await Eval("window.qaGroup=liveGroup(tabs.get(qaParent));groupChips.get(qaGroup).click()");
        await AssertUI("Collapsed active group preserves active page and its tab","activeTabId===qaParent&&!$('tab-'+qaParent).hidden&&$('tab-'+qaParent).classList.contains('groupFoldedCurrent')&&$('tab-'+qaChild).hidden&&groupChips.get(qaGroup).getAttribute('aria-expanded')==='false'&&groupChips.get(qaGroup).classList.contains('hasCurrent')");
        await AssertUI("Accessible island name and count without visible title header","(()=>{const c=groupChips.get(qaGroup);return c.getAttribute('aria-label').includes(qaGroup.title)&&c.querySelector('.groupCount').textContent==='2'&&getComputedStyle(c.querySelector('.groupTitleText')).display==='none'&&!c.querySelector('.ic')})()");
        await Eval("act('arcMode','compact');dismiss()");
        await Task.Delay(320);
        await AssertUI("Compact collapsed island count fits","(()=>{const c=groupChips.get(qaGroup),a=c.getBoundingClientRect(),b=c.querySelector('.groupCount').getBoundingClientRect();return a.height<=26&&b.width>0&&b.left>=a.left&&b.right<=a.right+1&&activeTabId===qaParent})()");
        await Eval("act('arcMode','arc');dismiss()");
        await Task.Delay(320);
        await AssertUI("Full rail uses compact collapsed island without heading","(()=>{const c=groupChips.get(qaGroup),a=c.getBoundingClientRect();return a.height<=26&&a.height>=20&&getComputedStyle(c.querySelector('.groupTitleText')).display==='none'})()");
        await Eval("act('arcMode','classic');dismiss()");
        await Task.Delay(300);
        await AssertUI("Classic group remains reachable and selected tab remains visible","groupChips.get(qaGroup).parentElement===$('tabs')&&!groupChips.get(qaGroup).classList.contains('overflowed')&&!$('tab-'+qaParent).hidden&&activeTabId===qaParent&&groupChips.get(qaGroup).getBoundingClientRect().width<=35");
        await Eval("pref.pc.vertical=true;railLayout()");
        await Eval("switchToTab(qaChild)");
        await AssertUI("Selecting child unfolds parent group","activeTabId===qaChild&&!qaGroup.folded");
        await Eval("window.qaGroupTwo=createNewTab(false);window.qaGroupPeer=createNewTab(false);window.qaG2={live:true,key:crypto.randomUUID(),title:'QA two',color:1,folded:false};tabs.get(qaGroupTwo).group=qaG2;tabs.get(qaGroupPeer).group=qaG2;arrangeGroups();drawTabs(true);switchToTab(qaGroupTwo)");
        await AssertUI("Switch expands only selected group","qaGroup.folded&&!qaG2.folded&&$('tab-'+qaParent).hidden");
        await Eval("act('arcMode','classic');dismiss();pref.pc.vertical=false;railLayout();featureFold(qaGroup,false);drawTabs(true)");
        await Task.Delay(350);
        Log("Island geometry "+await Eval("JSON.stringify([...document.querySelectorAll('#tabs .groupChip')].map(e=>({w:e.getBoundingClientRect().width,expanded:e.getAttribute('aria-expanded'),cls:e.className,count:getComputedStyle(e.querySelector('.groupCount')).display,title:getComputedStyle(e.querySelector('.groupTitleText')).display})))"));
        await AssertUI("Expanded horizontal island occupies only a thin color handle","(()=>{const c=groupChips.get(qaG2),a=c.getBoundingClientRect();return a.width>=12&&a.width<=17&&getComputedStyle(c.querySelector('.groupCount')).display==='none'&&getComputedStyle(c.querySelector('.groupTitleText')).display==='none'})()");
        await Snapshot("IslandsHorizontal",ui.CoreWebView2);
        await Eval("featureFold(qaGroup,true);drawTabs(true)");
        await Task.Delay(250);
        await Snapshot("IslandsCollapsed",ui.CoreWebView2);
        await Eval("act('arcMode','arc');dismiss();pref.pc.vertical=true;railLayout()");
        await Task.Delay(300);
        await Snapshot("IslandsVertical",ui.CoreWebView2);
        await Press(Keys.Control|Keys.Alt|Keys.G,parent);
        await AssertUI("Native page shortcut opens other groups without hiding active","!qaGroup.folded&&!qaG2.folded");
        await Eval("switchToTab(qaGroupPeer)");
        await AssertUI("Switching within an expanded group preserves other manually expanded groups","!qaGroup.folded&&!qaG2.folded&&activeTabId===qaGroupPeer");
        await Press(Keys.Control|Keys.Alt|Keys.G,parent);
        await AssertUI("Collapse all keeps selected tab visible and does not change workspace","qaGroup.folded&&qaG2.folded&&activeTabId===qaGroupPeer&&!$('tab-'+qaGroupPeer).hidden&&$('tab-'+qaGroupTwo).hidden");
        await Press(Keys.Control|Keys.Alt|Keys.G,parent);
        await AssertUI("Expand all restores both groups","!qaGroup.folded&&!qaG2.folded&&activeTabId===qaGroupPeer");
        await Eval("groupChips.get(qaGroup).click()");
        await AssertUI("Colored island handle collapses its group","qaGroup.folded&&$('tab-'+qaChild).hidden");
        await Eval("switchToTab(qaChild);act('tablist');$('dialog').querySelector('[data-act=toggleAllGroups]').click()");
        await AssertUI("Other groups can be reopened immediately","!qaGroup.folded&&!qaG2.folded&&activeTabId===qaChild");
        await Eval("window.qaDrag=createNewTab(false);featureFold(qaG2,true);drawTabs(true);window.qaDragTo=groupChips.get(qaG2).getBoundingClientRect();window.qaDragFrom=$('tab-'+qaDrag).getBoundingClientRect();beginDrag({button:0,target:$('tab-'+qaDrag).firstElementChild,clientX:qaDragFrom.left+qaDragFrom.width/2,clientY:qaDragFrom.top+qaDragFrom.height/2});moveDrag({buttons:1,clientX:qaDragTo.left+qaDragTo.width/2,clientY:qaDragTo.top+qaDragTo.height/2})");
        await AssertUI("Dragging over a collapsed capsule provides target feedback","groupChips.get(qaG2).classList.contains('dropOver')&&dragTab.join===qaG2");
        await Eval("finishDrag({clientX:qaDragTo.left+qaDragTo.width/2,clientY:qaDragTo.top+qaDragTo.height/2});");
        await AssertUI("Drop on collapsed group adds background tab without expanding it or selecting it","liveGroup(tabs.get(qaDrag))===qaG2&&qaG2.folded&&$('tab-'+qaDrag).hidden&&activeTabId===qaChild&&!document.querySelector('.dropOver')&&!$('dragGhost')");
        await Eval("closeTab(qaDrag);featureFold(qaG2,true);drawTabs(true);featureFold(qaG2,false);drawTabs(true)");
        await Task.Delay(350);
        await AssertUI("Rapid toggle cannot hide reopened nodes","!qaG2.folded&&!$('tab-'+qaGroupTwo).hidden");
        await Eval("closeTab(qaGroupTwo);closeTab(qaGroupPeer);switchToTab(qaChild)");
        await AssertUI("Address exact lookup preserves case and query","featureExactTab(tabs.get(qaParent).uri)?.[0]===qaParent&&!featureExactTab(tabs.get(qaParent).uri.toUpperCase())&&!featureExactTab(tabs.get(qaParent).uri+'?new=1')");
        await Eval("$('url').value=tabs.get(qaParent).uri;$('address').requestSubmit()");
        await AssertUI("Submitting existing address selects it","activeTabId===qaParent");
        await Eval("switchToTab(qaChild);$('url').focus();$('url').value=tabs.get(qaParent).uri;$('url').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',ctrlKey:true,bubbles:true,cancelable:true}))");
        await AssertUI("Ctrl Enter opens intentional duplicate","activeTabId!==qaParent&&active().uri===tabs.get(qaParent).uri");
        await Eval("closeTab(activeTabId);switchToTab(qaChild)");
        int cid=Int32.Parse(await Eval("qaChild"));Page child=pages[cid];
        await MiddleClick(child.view.CoreWebView2,ClickPoint("#other"),"left");
        await WaitBackground("active().uri==='"+origin+"tree-other.html'&&!active().popupIntent&&!active().isLoading");
        await AssertUI("Left selects and nesting remains","treeParent(activeTabId)===qaChild&&treeDepth(activeTabId)===2&&liveGroup(active())===qaGroup");
        await Eval("window.qaGrand=activeTabId;saveSession()");
        await AssertUI("Serialized parent indices refer to committed records","(()=>{const s=JSON.parse(localStorage.getItem(sessionKey));let a=s.tabs.find(x=>x.uri.endsWith('/tree-other.html'));return s.tabs[a.parent].uri.endsWith('/tree-child.html')})()");
        await Eval("closeTab(qaChild)");
        await AssertUI("Closing intermediary reparents descendants","treeParent(qaGrand)===qaParent&&treeDepth(qaGrand)===1");
        await Eval("switchToTab(qaParent);pref.pc.autoChildGroups=false");
        await MiddleClick(parent.view.CoreWebView2,ClickPoint("#child"),"middle");
        await WaitBackground("[...tabs.values()].some(t=>t.uri==='"+origin+"tree-child.html'&&!t.popupIntent&&!t.isLoading)");
        await AssertUI("Disabled grouping still records relation","(()=>{const [key,t]=[...tabs].find(([,t])=>t.uri.endsWith('/tree-child.html'));return treeParent(key)===qaParent&&!liveGroup(t)&&activeTabId===qaParent})()");
        await parent.view.CoreWebView2.ExecuteScriptAsync("window.scrollTo(0,1200)");
        await Eval("capturePagePosition(qaParent)");
        await WaitBackground("readPagePositions().some(x=>x.uri.endsWith('/tree-parent.html')&&x.y>1100)");
        await AssertUI("Ordinary reading position saved","readPagePositions().some(x=>x.uri.endsWith('/tree-parent.html')&&x.y>=1150)");
        await Eval("closeTab(qaParent);window.qaReopen=createNewTab(true,'"+origin+"tree-parent.html')");
        int rid=Int32.Parse(await Eval("qaReopen"));
        Page reopened=null;bool positioned=false;
        for(int i=0;i<150;i++){
            if(pages.TryGetValue(rid,out reopened)&&reopened.loaded&&!reopened.loading&&reopened.view.CoreWebView2.Source==origin+"tree-parent.html"){
                string value=await reopened.view.CoreWebView2.ExecuteScriptAsync("window.scrollY>=1100");
                if(value=="true"){positioned=true;break;}
            }
            await Task.Delay(100);
        }
        Check("Previously read ordinary page returns to saved position",positioned);
        await Eval("if(modal)dismiss();act('overview')");
        await AssertUI("Overview grid is rendered","modal==='overview'&&$('gridTabs').querySelectorAll('.mini').length===tabs.size");
        await Eval("dismiss();window.qaSmartA=createNewTab(false);window.qaSmartB=createNewTab(false);Object.assign(tabs.get(qaSmartA),{home:false,uri:'https://github.test/alpha',title:'Python programming'});Object.assign(tabs.get(qaSmartB),{home:false,uri:'https://code.test/beta',title:'JavaScript coding'});act('smartGroups')");
        await AssertUI("Smart grouping preview includes category","!!$('smartGroupList')&&[...$('smartGroupList').querySelectorAll('span')].some(s=>s.textContent==='Разработка')");
        await Eval("$('smartGroupApply').click()");
        await AssertUI("Approved group created without changing existing group","liveGroup(tabs.get(qaSmartA))===liveGroup(tabs.get(qaSmartB))&&liveGroup(tabs.get(qaSmartA)).title==='Разработка'&&liveGroup(tabs.get(qaGrand))===qaGroup");
        // Test a synthetic ordinary additional window snapshot in isolated native storage.
        var extra=new Glass(new string[0],false);
        var state=await Eval("JSON.stringify({active:0,tabs:[{room:0,title:'Saved window',uri:'"+origin+"tree-child.html',parent:-1}]})");
        state=json.Deserialize<string>(state);
        extra.shellPresented=true;
        extra.SetClosedWindowSnapshot(new System.Collections.Generic.Dictionary<string,object>{{"state",state}});
        extra.SaveClosedWindowHistory();
        Check("Closed additional window persisted in isolated directory",WindowHistoryFiles().Length==1);
        await Eval("act('closedWindows')");
        await WaitBackground("!!$('closedWindowList')?.querySelector('[data-act=restoreClosedWindow]')");
        await AssertUI("Closed window visible in history","$('closedWindowList').textContent.includes('Saved window')");
        await Eval("window.qaBeforeRestore=tabs.size;$('closedWindowList').querySelector('[data-act=restoreClosedWindow]').click()");
        await WaitBackground("tabs.size===qaBeforeRestore+1");
        await AssertUI("Closed window restores only recorded tabs","active().uri.endsWith('/tree-child.html')");
        await Eval("clearPagePositions()");
        await AssertUI("Clear reading positions","readPagePositions().length===0");
        ClearClosedWindows();Check("Cleared isolated closed window history",WindowHistoryFiles().Length==0);
        await AssertUI("No JavaScript errors","qaTreeErrors.length===0");
        Log("TAB TREE FIXTURE PASS");Close();
    }
}
#endif
