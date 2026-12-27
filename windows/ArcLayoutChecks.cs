#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task ArcLayoutFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Size=new Size(1440,920);
        await Eval("dismiss();window.arcErrors=[];addEventListener('error',e=>arcErrors.push(e.message));act('home');");
        await Task.Delay(500);
        await AssertUI("Classic default", "document.body.dataset.arcLayout==='classic'&&!document.body.classList.contains('vertical')&&$('arcRail').offsetWidth===0");
        await Snapshot("ClassicHome",ui.CoreWebView2);
        await AssertUI("Classic account button remains visible", "$('profileButton').getBoundingClientRect().width>0");
        await Eval("act('gMenu')");
        await AssertUI("G menu grouped with six categories and four equal personal shortcuts","modal==='gMenu'&&$$('.glassGCategory').length===6&&$$('.glassGTools .row').length===4&&(()=>{const a=$$('#actions .glassGTools .row').map(b=>b.getBoundingClientRect());return a.every(b=>Math.abs(b.width-a[0].width)<2&&Math.abs(b.height-a[0].height)<2)&&$$('#actions .ic').every(i=>i.getBoundingClientRect().width<24&&i.getBoundingClientRect().height<24)})()");
        await Snapshot("GGrouped",ui.CoreWebView2);
        await Eval("document.querySelector('[data-category=\"1\"]').click()");
        await AssertUI("Organization group navigates in place","modal==='gMenu'&&!!$('menuReturn')&&!!document.querySelector('.glassGCategoryItems [data-act=arcCalendar]')&&!!document.querySelector('.glassGCategoryItems [data-act=arcBoard]')");
        await Snapshot("GOrganization",ui.CoreWebView2);
        await Eval("$('menuReturn').click();$('findAction').value='календарь';$('findAction').dispatchEvent(new InputEvent('input',{bubbles:true}))");
        await AssertUI("G search still finds calendar","!!document.querySelector('#actions [data-act=arcCalendar]')");
        await Eval("document.querySelector('#actions [data-act=arcCalendar]').click()");
        await AssertUI("Calendar compact and usable","modal==='arcCalendar'&&$('dialog').getBoundingClientRect().width<=445&&!!$('arcEventForm')");
        await Snapshot("GCalendar",ui.CoreWebView2);
        await Eval("act('arcBoard')");
        await AssertUI("Board compact and usable","modal==='arcBoard'&&$('dialog').getBoundingClientRect().width<=445&&!!$('arcBoardForm')");
        await Snapshot("GBoard",ui.CoreWebView2);
        await Eval("dismiss()");

        await Eval("window.classicStart=activeTabId;window.classicExtra=[];for(let i=0;i<20;i++)classicExtra.push(createNewTab(i===19));window.classicVisible=$$('#tabs .tab:not(.overflowed)').length");
        await AssertUI("Classic fills available tab strip before style switch", "$$('#tabs .tab:not(.overflowed)').length>5");
        await Eval("$('orientation').click()");
        await AssertUI("Quick style button opens four scheme choices","modal==='arcStylePicker'&&$$('[data-act=arcQuickMode]').length===4&&document.querySelector('[data-act=arcQuickMode][data-arg=classic]').getAttribute('aria-pressed')==='true'");
        await Snapshot("QuickStylePicker",ui.CoreWebView2);
        await Eval("document.querySelector('[data-act=arcQuickMode][data-arg=compact]').click()");
        await Task.Delay(300);
        await AssertUI("Quick style choice closes popup and changes layout","!modal&&pref.pc.arcMode==='compact'&&document.body.classList.contains('vertical')");
        await AssertUI("Compact plus centered","(()=>{const a=$('rail').getBoundingClientRect(),b=document.querySelector('#rail .railHead [data-act=new]').getBoundingClientRect();return Math.abs(a.left+a.width/2-b.left-b.width/2)<2&&b.width>=32&&b.right<=a.right})()");
        await Eval("$('orientation').click();document.querySelector('[data-act=arcQuickMode][data-arg=classic]').click()");
        await Task.Delay(250);
        await AssertUI("Quick style restores classic","!modal&&pref.pc.arcMode==='classic'&&$('rail').hidden");
        await AssertUI("After compact to Classic, tabs reclaim the full freed strip", "$('bar').parentElement===$('left')&&$('bookShelf').parentElement===$('left')&&$$('#tabs .tab:not(.overflowed)').length>=classicVisible-1&&$$('#tabs .tab.current:not(.overflowed)').length===1");
        await Snapshot("ClassicTabsRestored",ui.CoreWebView2);
        await Eval("switchToTab(classicStart);for(const id of classicExtra)closeTab(id,false)");

        await Eval("glassTour.replay(true);$('glassTourNext').click()");
        await AssertUI("Style follows themes, four previews", "modal==='glassTour'&&$$('[data-tour-layout]').length===4&&document.querySelector('[data-tour-layout=classic]').getAttribute('aria-pressed')==='true'");
        await Snapshot("StyleWelcome",ui.CoreWebView2);
        await Eval("document.querySelector('[data-tour-layout=arc]').click()");
        await AssertUI("Style selection preserves tour","modal==='glassTour'&&pref.pc.arcMode==='arc'");
        await Eval("dismiss()");
        await Task.Delay(500);
        await AssertUI("Arc with sidebar", "document.body.dataset.arcLayout==='arc'&&document.body.classList.contains('vertical')&&$('arcRail').offsetWidth===48&&$('rail').offsetWidth>210");
        await AssertUI("Theme wallpaper visible layer", "getComputedStyle($('arcWallpaper')).display==='block'&&getComputedStyle($('arcWallpaper')).backgroundImage.includes('Violet.webp')&&$('arcWallpaper').getBoundingClientRect().width>600");
        await AssertUI("Unified chrome material", "getComputedStyle($('strip')).backgroundImage===getComputedStyle($('main')).backgroundImage&&getComputedStyle($('arcRail')).backgroundColor==='rgba(0, 0, 0, 0)'");

        await AssertUI("Main content inside window", "(()=>{const l=$('left').getBoundingClientRect(),r=$('rail').getBoundingClientRect();return l.left>=r.right-1&&l.right<=innerWidth&&l.height>200&&l.width>650})()");
        await Task.Delay(350);
        Log("Space title geometry: "+await Eval("JSON.stringify((()=>{const a=$('address').getBoundingClientRect(),l=$('arcDragLeft').getBoundingClientRect(),r=$('drag').getBoundingClientRect();return {width:innerWidth,address:[a.left,a.right],leftGrip:l.width,rightGrip:r.width}})())"));
        await AssertUI("Space wide address and both drag grips","(()=>{const a=$('address').getBoundingClientRect(),l=$('arcDragLeft').getBoundingClientRect(),r=$('drag').getBoundingClientRect();return a.width>=innerWidth*.4&&Math.abs(a.left-$('left').getBoundingClientRect().left)<2&&l.width>=32&&Math.abs(l.width-r.width)<1&&l.height>=32&&r.height>=32})()");
        await Eval("window.qaDragCalls=[];window.savedHost=host;host=(m,a)=>{if(m==='drag'||m==='maximize')qaDragCalls.push(m)};for(const e of [$('arcDragLeft'),$('drag'),$('strip')])e.dispatchEvent(new MouseEvent('mousedown',{button:0,detail:1,bubbles:true}));$('arcDragLeft').dispatchEvent(new MouseEvent('mousedown',{button:0,detail:2,bubbles:true}));$('url').dispatchEvent(new MouseEvent('mousedown',{button:0,detail:1,bubbles:true}));host=savedHost;");
        await AssertUI("Both title grips and strip drag; double click maximizes; address remains editable","qaDragCalls.join(',')==='drag,drag,drag,maximize'");
        await Snapshot("ArcHome",ui.CoreWebView2);
        await AssertUI("Space profile and extensions on the right","$('profileButton').offsetWidth>0&&$('addonButton').getBoundingClientRect().left>=$('address').getBoundingClientRect().right");
        await Eval("act('gMenu');document.querySelector('[data-category=\"5\"]').click();document.querySelector('#actions [data-act=gProfile]').click()");
        await AssertUI("G menu opens profile settings","!!$('profileSettingsBack')");
        await Eval("$('profileSettingsBack').click()");
        await AssertUI("Profile remains accessible and anchored to profile","modal==='profileMenu'&&!!$('glassProfileSettings')&&modalPanelSide()===elementPanelSide($('profileButton'))&&$('dialog').getBoundingClientRect().left>=0&&$('dialog').getBoundingClientRect().right<=innerWidth+1");
        await Eval("dismiss()");
        await Eval("act('arcCustomize')");
        await AssertUI("Layout choices and real service pins", "modal==='arcLayoutEditor'&&$$('.arcLayoutChoice').length===4&&$$('[data-arc-pin]').length===8");
        await Snapshot("ArcEditor",ui.CoreWebView2);
        await Eval("act('arcMode','arctic');dismiss()");await Task.Delay(250);
        await AssertUI("ArcticFox-style toolbar in sidebar","document.body.classList.contains('arcSideChrome')&&$('bar').parentElement===$('rail')");
        await Snapshot("ArcticHome",ui.CoreWebView2);
        await AssertUI("Arctic account button remains visible", "$('profileButton').getBoundingClientRect().width>0");
        await Eval("act('arcMode','arc');dismiss();act('arcCustomize')");await Task.Delay(200);
        await AssertUI("ArcWTF-style single top chrome","document.body.classList.contains('arcTopChrome')&&$('bar').parentElement===$('strip')");

        await Eval("document.querySelector('[data-arc-pin=github]').click()");
        await AssertUI("Service pin persists", "!!$('arcRail').querySelector('[data-arg=github]')&&JSON.parse(localStorage.getItem('glass.v1')).pc.arcServices.includes('github')");
        await Eval("$('arcServicesToggle').click();");
        await Task.Delay(100);
        await AssertUI("Can hide service sidebar", "$('arcRail').offsetWidth===0&&!pref.pc.arcServiceRail");
        await Eval("$('arcServicesToggle').click();act('arcMode','compact');dismiss();");
        await Task.Delay(450);
        for(int i=0;i<20&&await Eval("$('rail').offsetWidth===62&&$('arcRail').offsetWidth===48")!="true";i++)await Task.Delay(60);
        await AssertUI("Compact mode", "document.body.dataset.arcLayout==='compact'&&$('rail').offsetWidth===62&&$('arcRail').offsetWidth===48");
        await Snapshot("ArcCompact",ui.CoreWebView2);
        await Eval("act('arcMode','classic');dismiss();");
        await Task.Delay(200);
        await AssertUI("Classic tabs remain available", "document.body.dataset.arcLayout==='classic'&&$('rail').hidden&&$('tabs').childElementCount>0&&$('arcRail').offsetWidth===48");
        await Eval("act('arcMode','arc');dismiss();");
        await Task.Delay(200);
        await Eval("$('arcRailResize').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}))");
        await AssertUI("Rail keyboard sizing persists", "$('rail').offsetWidth===256&&JSON.parse(localStorage.getItem('glass.v1')).pc.arcWidth===256");
        await Eval("act('arcEditTools');window.qaOrderBefore=toolOrder().join(',');");
        await AssertUI("Explicit toolbar customization", "document.body.classList.contains('arcToolEditing')&&$('addonButton').draggable&&!$('arcEditFinish').hidden");
        await Eval("window.qaDrag=new DataTransfer();$('addonButton').dispatchEvent(new DragEvent('dragstart',{dataTransfer:qaDrag,bubbles:true}));$('aiTool').dispatchEvent(new DragEvent('drop',{dataTransfer:qaDrag,bubbles:true,clientX:$('aiTool').getBoundingClientRect().right-1}));$('addonButton').dispatchEvent(new DragEvent('dragend',{dataTransfer:qaDrag,bubbles:true}));");
        await AssertUI("Toolbar drag updates real DOM and preference", "toolOrder().join(',')!==qaOrderBefore&&toolOrder().at(-1)==='addonButton'&&JSON.parse(localStorage.getItem('glass.v1')).pc.tools.at(-1)==='addonButton'");
        await Eval("act('arcFinishTools')");
        await AssertUI("Drag mode disabled on completion", "!$('addonButton').draggable&&$('arcEditFinish').hidden");
        await Eval("act('arcResetTools');dismiss();");
        await AssertUI("Reset toolbar", "toolOrder().join(',')===Object.keys(toolsOnBar).join(',')");
        await Eval("window.qaOpen=[];window.savedCreate=createNewTab;createNewTab=(...args)=>{qaOpen.push(args);return 123};document.querySelector('#arcRail [data-arg=youtube]').click();document.querySelector('#arcRail [data-arg=telegram]').dispatchEvent(new MouseEvent('auxclick',{button:1,bubbles:true,cancelable:true}));createNewTab=savedCreate;");
        await AssertUI("Service normal and wheel clicks correctly routed", "qaOpen.length===2&&qaOpen[0][0]===true&&qaOpen[0][1]==='https://www.youtube.com/'&&qaOpen[1][0]===false&&qaOpen[1][1]==='https://web.telegram.org/'");
        File.WriteAllText(Path.Combine(DeviceRoot,"arc-layout-fixture.html"),"<!doctype html><title>Local sample</title><body style='background:#efebfe;color:#282044;padding:32px'><h1>GLASS · local page</h1><p>Arc layout native page geometry.</p></body>");
        await Eval("window.arcLocal=createNewTab(true,'https://sample.invalid/arc-layout-fixture.html')");
        int id=Int32.Parse(await Eval("arcLocal"));
        for(int i=0;i<200;i++){Page p;if(pages.TryGetValue(id,out p)&&p.loaded&&p.view!=null&&p.view.Visible&&p.view.Bounds.Left>280&&p.view.CoreWebView2.DocumentTitle=="Local sample")break;await Task.Delay(150);}
        var tab=pages[id];
        Log("Native site state: "+tab.loaded+" "+tab.view.Visible+" "+tab.view.Bounds+" "+tab.view.CoreWebView2.DocumentTitle);
        Check("Native site fits to right of service and tab rails",tab.view.Visible&&tab.view.Bounds.Left>280&&tab.view.CoreWebView2.DocumentTitle=="Local sample");
        await WindowPreview("ArcSite");
        await Eval("glassArc.chooseStyle('arctic')");await Task.Delay(350);
        await AssertUI("Arctic title strip displays current workspace, tab count and page", "(()=>{const t=$('arcArcticTitle'),d=$('drag').getBoundingClientRect(),r=t.getBoundingClientRect();return t.offsetWidth>50&&r.left>=d.left&&r.right<=d.right&&t.children[0].textContent===space().title&&Number(t.children[1].textContent)===roomTabs().length&&t.children[2].textContent==='Local sample'&&document.elementFromPoint(r.x+r.width/2,r.y+r.height/2).id==='drag'})()");
        await WindowPreview("ArcticTitleSite");
        var railView=tab.view;
        await Eval("window.qaRailSamples=[];window.qaRailSampleUntil=performance.now()+500;window.qaSampleRail=()=>{qaRailSamples.push({w:$('rail').getBoundingClientRect().width,page:$('page').getBoundingClientRect().x,native:JSON.parse(lastRects||'[[]]')[0].find(r=>r.id===arcLocal)?.x||0});if(performance.now()<qaRailSampleUntil)requestAnimationFrame(qaSampleRail)};qaSampleRail();document.querySelector('#rail [data-act=arcCompact]').click()");
        bool railVisible=true;
        for(int i=0;i<18;i++){await Task.Delay(25);railVisible=railVisible&&tab.view==railView&&tab.view.Visible;}
        Log("Compact width samples: "+await Eval("JSON.stringify(qaRailSamples)"));
        await AssertUI("Compact width animation follows real native page geometry", "qaRailSamples.some(s=>s.w>70&&s.w<235)&&qaRailSamples.at(-1).w===62&&qaRailSamples.every((s,i)=>!i||s.w<=qaRailSamples[i-1].w+1)&&Math.abs(qaRailSamples.at(-1).page*devicePixelRatio-qaRailSamples.at(-1).native)<=1&&!$('rail').classList.contains('arcRailMotion')");
        Check("Native page remains visible on same controller while compacting",railVisible&&tab.view.CoreWebView2.DocumentTitle=="Local sample");
        await Eval("qaRailSamples=[];qaRailSampleUntil=performance.now()+500;qaSampleRail();document.querySelector('#rail [data-act=arcCompact]').click()");
        railVisible=true;for(int i=0;i<18;i++){await Task.Delay(25);railVisible=railVisible&&tab.view==railView&&tab.view.Visible;}
        Log("Expand width samples: "+await Eval("JSON.stringify(qaRailSamples)"));
        await AssertUI("Expand returns to the previous Arctic layout smoothly", "glassArc.currentStyle()==='arctic'&&$('bar').parentElement===$('rail')&&qaRailSamples.some(s=>s.w>70&&s.w<235)&&$('rail').offsetWidth===pref.pc.arcWidth&&!$('rail').classList.contains('arcRailMotion')");
        Check("Native page remains visible on same controller while expanding",railVisible&&tab.view.CoreWebView2.DocumentTitle=="Local sample");
        await Eval("document.querySelector('#rail [data-act=arcCompact]').click();setTimeout(()=>document.querySelector('#rail [data-act=arcCompact]').click(),45)");await Task.Delay(500);
        await AssertUI("Rapidly reversing compact transition settles without stale width", "glassArc.currentStyle()==='arctic'&&$('rail').offsetWidth===pref.pc.arcWidth&&!$('rail').classList.contains('arcRailMotion')&&$('rail').style.width===''&&$('bar').parentElement===$('rail')");
        await Eval("document.body.classList.add('still');document.querySelector('#rail [data-act=arcCompact]').click()");
        await AssertUI("Disabled animation preference skips rail motion", "$('rail').offsetWidth===62&&!$('rail').classList.contains('arcRailMotion')");
        await Eval("document.body.classList.remove('still');glassArc.chooseStyle('arc')");await Task.Delay(500);
        await Eval("window.qaTipAnchor=document.querySelector('#rail .railHead [data-act=new]');glassTour.tip('vertical',qaTipAnchor)");
        await Task.Delay(500);
        await AssertUI("Teaching bubble positioned and layout cutout sent","!!$('glassTourTip')&&$('glassTourTip').getBoundingClientRect().right<=innerWidth&&$('glassTourTip').getBoundingClientRect().bottom<=innerHeight&&JSON.parse(lastRects)[0].some(r=>r.id===0&&r.w>200&&r.x< $('glassTourTip').getBoundingClientRect().left*devicePixelRatio+1)");
        string tipPoint=await Eval("JSON.stringify((()=>{const r=$('glassTourTip').getBoundingClientRect();return {x:Math.round((r.right-12)*devicePixelRatio),y:Math.round((r.bottom-12)*devicePixelRatio)}})())");
        var tipGeo=json.Deserialize<System.Collections.Generic.Dictionary<string,int>>(json.Deserialize<string>(tipPoint));
        var localPoint=new Point(tipGeo["x"]-tab.view.Left,tipGeo["y"]-tab.view.Top);
        Check("Native site cutout leaves teaching bubble above page",tab.view.Bounds.Contains(new Point(tipGeo["x"],tipGeo["y"]))&&tab.view.Region!=null&&!tab.view.Region.IsVisible(localPoint));
        await WindowPreview("TeachingAbovePage");
        await Eval("$('glassTourTip').querySelector('button').click()");
        await Task.Delay(300);
        for(int i=0;i<30&&tab.view.Region!=null&&!tab.view.Region.IsVisible(localPoint);i++)await Task.Delay(100);
        Check("Closing bubble restores native page",tab.view.Region==null||tab.view.Region.IsVisible(localPoint));

        await Eval("document.querySelector('#arcRail [data-act=history]').click()");
        await Task.Delay(350);
        await AssertUI("Service rail opens history on left", "libraryType==='history'&&librarySide()==='left'&&!$('library').hidden");
        Check("Native region clips left panel only",tab.view.Visible&&tab.view.Region!=null);
        await Eval("closeLibrary(false);act('home')");
        foreach(var size in new[]{new[]{1366,768},new[]{1024,680},new[]{800,620},new[]{520,360},new[]{360,280}}){
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=size[0],height=size[1],deviceScaleFactor=1,mobile=false}));
            await Task.Delay(350);
            await AssertUI("Content frame fits "+size[0],"(()=>{const l=$('left').getBoundingClientRect(),b=$('bar').getBoundingClientRect();return l.left>=0&&l.right<=innerWidth+1&&l.width>200&&b.right<=innerWidth+1&& (innerWidth<=820?$('arcRail').offsetWidth===0:true)})()");
        }
        Log("Arc JS "+await Eval("[...new Set(arcErrors)].slice(0,6)"));
        await AssertUI("No JavaScript errors", "arcErrors.length===0");
        Log("ARC LAYOUT FIXTURE PASS");Close();
    }
}
#endif
