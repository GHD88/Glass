#if TEST
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    [DllImport("user32.dll",EntryPoint="mouse_event")]
    static extern void ContextFixtureMouse(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
    [DllImport("user32.dll",EntryPoint="keybd_event")]
    static extern void ContextFixtureKey(byte vk,byte scan,uint flags,UIntPtr extra);

    async Task ClickOutsideNativeContext(Page page,string label){
        var old=contextMenu;
        var bounds=page.view.RectangleToScreen(page.view.ClientRectangle);
        var points=new[]{new Point(bounds.Right-35,bounds.Top+45),new Point(bounds.Right-35,bounds.Bottom-45),
            new Point(bounds.Left+35,bounds.Bottom-45),new Point(bounds.Left+bounds.Width/2,bounds.Top+45)};
        Point at=Point.Empty;bool found=false;
        var candidates=points.ToList();
        for(int y=bounds.Top+25;y<bounds.Bottom-25;y+=Math.Max(25,bounds.Height/9))
            for(int x=bounds.Left+25;x<bounds.Right-25;x+=Math.Max(25,bounds.Width/9))
                candidates.Add(new Point(x,y));
        foreach(var point in candidates){
            var hwnd=GestureWindowAt(point);
            if(!bounds.Contains(point)||ContextContainsPoint(old.menu,point)||hwnd==IntPtr.Zero||
                (hwnd!=page.view.Handle&&!GestureIsChild(page.view.Handle,hwnd)))continue;
            at=point;found=true;break;
        }
        Check(label+" safe visible fixture target",found);
        Check(label+" watcher active",old.outsideHook!=IntPtr.Zero||old.outsideFallback!=null);
        Point saved=Cursor.Position;
        try{
            Cursor.Position=at;
            ContextFixtureMouse(0x0002,0,0,0,UIntPtr.Zero);
            await Task.Delay(120);
            ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);
            for(int i=0;i<40&&contextMenu!=null;i++)await Task.Delay(50);
        }finally{ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);Cursor.Position=saved;}
        Check(label+" cancels without action",old.finished&&old.picked==-1&&old.menu.IsDisposed&&contextMenu==null);
        Check(label+" watcher released",old.outsideHook==IntPtr.Zero&&old.outsideFallback==null);
    }
    async Task WaitContext(){
        for(int i=0;i<80&&contextMenu==null;i++)await Task.Delay(100);
        Check("Real native context menu opened",contextMenu!=null&&contextMenu.menu.Visible);
    }
    void ContextScreenshot(string name){
        var m=contextMenu.menu;
        using(var b=new Bitmap(m.Width,m.Height)){
            m.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
            b.Save(Path.Combine(Root,name+".png"));
        }
    }
    void CheckNavigationRows(string label,RoundedGlassMenu popup){
        Check(label+" no independently hosted controls",popup.Items.Cast<ToolStripItem>().All(i=>!(i is ToolStripControlHost)));
        var commands=popup.Items.OfType<ToolStripMenuItem>().Take(5).ToArray();
        Check(label+" navigation commands remain available",commands.Select(i=>i.Name).SequenceEqual(new[]{"back","forward","reload","saveAs","print"}));
        Check(label+" labels and themed glyphs",commands.All(i=>!String.IsNullOrWhiteSpace(i.Text)&&i.Image!=null&&i.Bounds.Width>0));
    }
    async Task ClickNativeMenuItem(ToolStripItem item){
        var box=item.Bounds;var owner=item.Owner;
        Point pos=owner.PointToScreen(new Point(box.Left+box.Width/2,box.Top+box.Height/2));
        Check("Visible native item hit target",owner.Visible&&owner.ClientRectangle.Contains(owner.PointToClient(pos))&&ContextContainsPoint(contextMenu.menu,pos));
        Point saved=Cursor.Position;
        try{
            Cursor.Position=pos;await Task.Delay(80);
            ContextFixtureMouse(0x0002,0,0,0,UIntPtr.Zero);
            await Task.Delay(100);
            ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);
            for(int i=0;i<40&&contextMenu!=null;i++)await Task.Delay(50);
        }finally{ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);Cursor.Position=saved;}
    }
    async Task GlassContextFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Custom commands have distinct semantic glyphs",new[]{"Поиск на странице","Перевести страницу","Данные и разрешения сайта","Открыть рядом","Добавить в закладки","Glass · Черновик для поля","Glass · Инструменты картинки"}.Select(label=>ContextGlyph("",label)).Distinct().Count()==7);
        Check("Unknown command has no misleading bookmark glyph",ContextGlyph("unknownNativeCommand","Unknown")==null);
        TopMost=true;Activate();Size=new Size(1320,850);await Eval("dismiss();glassArc.chooseStyle('arctic');act('home')");
        await Task.Delay(350);
        // Right click the actual tab in each shell layout. No real user data.
        await Eval("act('arcMode','classic');dismiss();pref.pc.vertical=false;railLayout()");
        await Task.Delay(250);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#tabs .tab.current button:first-child"),"right");
        await AssertUI("Tab right click opens compact anchored flyout","modal==='tabOptions'&&isFlyout()&&contextPoint!==null&&$('dialog').offsetWidth<=306&&$('dialog').getBoundingClientRect().right<=innerWidth-5");
        await Task.Delay(250);
        Log("Tab menu bounds "+await Eval("JSON.stringify($$('#dialog .content>.row').map(b=>({label:b.textContent,w:b.clientWidth,scroll:b.scrollWidth,h:b.getBoundingClientRect().height})))"));
        await Snapshot("TabContextClassic",ui.CoreWebView2);
        await AssertUI("Tab commands fit one column and do not overlap","(()=>{const rows=$$('#dialog .content>.row'),d=$('dialog').getBoundingClientRect();return rows.length>=3&&rows.every(b=>{const r=b.getBoundingClientRect();return r.height>=30&&r.left>=d.left&&r.right<=d.right+1&&b.scrollWidth<=b.clientWidth+1})})()");
        await Eval("document.querySelector('#dialog [data-act=duplicate]').click()");
        await AssertUI("Duplicate closes popup and opens new foreground tab","!modal&&tabs.size===2");
        await Eval("closeTab(activeTabId);act('arcMode','arctic');dismiss()");
        await Task.Delay(350);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#railTabs .tab.current button:first-child"),"right");
        await AssertUI("Vertical tab context is anchored and fits screen","modal==='tabOptions'&&contextPoint!==null&&$('dialog').getBoundingClientRect().right<=innerWidth-5");
        await Snapshot("TabContextVertical",ui.CoreWebView2);
        await Eval("dismiss();act('home');space().quick=[{title:'Synthetic quick link',uri:'https://sample.invalid/context-fixture.html'}];drawHome()");
        await Task.Delay(250);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#quick [data-act=quick]"),"right");
        await AssertUI("Quick link context is a compact floating menu","modal==='quickContext'&&isFlyout()&&contextPoint!==null&&$$('[data-quick-choice]').length===5&&$('dialog').offsetWidth<=306");
        await Task.Delay(250);
        await Snapshot("QuickLinkPopup",ui.CoreWebView2);
        await Eval("dismiss();library('history')");
        await Task.Delay(300);
        await Eval("records=[{title:'Synthetic history',uri:'https://sample.invalid/history',timestamp:Date.now(),id:9876}];renderLibrary()");
        await MiddleClick(ui.CoreWebView2,ClickPoint("#entries .entry [data-act=visit]"),"right");
        await AssertUI("History right click exposes usable file-style actions","!!document.querySelector('#entries .entryActions:not([hidden]) [data-act=visitBackground]')&&!!document.querySelector('#entries .entryActions:not([hidden]) [data-act=copyEntry]')&&document.querySelector('#entries .entryActions:not([hidden])').scrollWidth<=document.querySelector('#entries .entryActions:not([hidden])').clientWidth+1");
        await Snapshot("HistoryContext",ui.CoreWebView2);
        await Eval("closeLibrary(false);library('downloads')");
        await Task.Delay(300);
        await Eval("transfers=[{id:9876,name:'Synthetic download.txt',complete:true,missing:false,active:false,total:100,received:100,started:Date.now(),sourceOrigin:'https://sample.invalid'}];transferList()");
        await MiddleClick(ui.CoreWebView2,ClickPoint("#files .transferCard .downloadInfo"),"right");
        await AssertUI("Download right click opens correct three-dot actions","!!document.querySelector('#files .downloadActions [data-act=visitDownloadSource]')&&!!document.querySelector('#files .downloadActions [data-act=openFile]')&&document.querySelector('#files .downloadActions').scrollWidth<=document.querySelector('#files .downloadActions').clientWidth+1");
        await Snapshot("DownloadContext",ui.CoreWebView2);
        await Eval("closeLibrary(false);transfers=[];transferList();dismiss();window.qaBookmarkReady=false;addFavorite({title:'Synthetic bookmark',uri:'https://sample.invalid/bookmark'},()=>{refreshBookmarks();qaBookmarkReady=true})");
        await WaitBackground("qaBookmarkReady&&!!document.querySelector('#bookLinks [data-act=bookLink]')");
        // Classic offers a visible bookmarks bar, unlike certain side layouts.
        await Eval("act('arcMode','classic');dismiss();pref.pc.vertical=false;railLayout()");
        await Task.Delay(350);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#bookLinks [data-act=bookLink]"),"right");
        await AssertUI("Bookmark right click matches compact menu and offers link actions","modal==='markMenu'&&contextPoint!==null&&$('dialog').offsetWidth<=306&&$('dialog').textContent.includes('Копировать адрес')&&$('dialog').textContent.includes('Открыть в фоновой вкладке')");
        await Snapshot("BookmarkContext",ui.CoreWebView2);
        await Eval("dismiss();act('arcMode','arctic');dismiss();space().quick=[{title:'ВКонтакте',uri:'https://vk.com/'},{title:'YouTube',uri:'https://www.youtube.com/'}];drawHome()");
        await Task.Delay(350);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#arcServicePins [data-act=quick][data-arg='0']"),"right");
        await AssertUI("Rail pinned shortcut has same rounded actions as home","modal==='quickContext'&&$$('[data-quick-choice]').length===5&&$('modalName').textContent==='ВКонтакте'&&parseFloat(getComputedStyle($('dialog')).borderTopLeftRadius)>=10&&$('dialog').getBoundingClientRect().right<=innerWidth");
        await Snapshot("RailPinContext",ui.CoreWebView2);
        await Eval("window.ctxOpens=[];window.ctxOriginal=createNewTab;createNewTab=(...args)=>{ctxOpens.push(args);return 123};document.querySelector('[data-quick-choice=background]').click();createNewTab=ctxOriginal");
        await AssertUI("Background action uses correct URL without moving active tab","ctxOpens.length===1&&ctxOpens[0][0]===false&&ctxOpens[0][1]==='https://vk.com/'&&!modal");
        await Eval("document.querySelector('#arcServicePins [data-act=quick]').dispatchEvent(new KeyboardEvent('keydown',{key:'F10',shiftKey:true,bubbles:true,cancelable:true}))");
        await AssertUI("Keyboard context action available","modal==='quickContext'&&document.activeElement?.dataset.quickChoice==='open'");
        await Eval("document.querySelector('[data-quick-choice=remove]').click()");
        await AssertUI("Unpin updates the shared homepage and rail list","space().quick.length===1&&space().quick[0].uri==='https://www.youtube.com/'&&$$('#arcServicePins [data-act=quick]').length===1&&$$('#quick [data-act=quick]').length===1");
        await Eval("dismiss();Object.assign(pref.theme,{name:'Emerald',bg:'Emerald',color:themes.Emerald[0],mode:'dark'});apply(pref.theme);$('url').focus();$('url').value='fixture test';$('url').setSelectionRange(0,2)");
        await Task.Delay(250);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#url"),"right");
        await WaitContext();
        Check("Only trusted shell text editing commands preserved",contextMenu.names.Contains("selectAll")&&contextMenu.names.Contains("paste")&&contextMenu.names.All(n=>new[]{"cut","copy","paste","pasteAndMatchStyle","selectAll","undo","redo"}.Contains(n)));
        Check("Rounded native shape is actually clipped",contextMenu.menu.Region!=null&&!contextMenu.menu.Region.IsVisible(0,0)&&contextMenu.menu.Region.IsVisible(contextMenu.menu.Width/2,contextMenu.menu.Height/2));
        Check("Native shell editing menu matches Emerald theme",((GlassMenuRenderer)contextMenu.menu.Renderer).accent.ToArgb()==contextAccent.ToArgb()&&contextAccent.G>contextAccent.R);
        ContextScreenshot("EmeraldEditContext");
        var selected=contextMenu;selected.menu.Items.Cast<ToolStripItem>().First(x=>x.Name=="selectAll").PerformClick();
        Check("Leaf closes native menu immediately",!selected.menu.Visible);
        for(int i=0;i<80&&contextMenu!=null;i++)await Task.Delay(100);
        Check("Native default command ID executed",selected.finished&&selected.picked>=0&&selected.menu.IsDisposed&&contextMenu==null);
        await AssertUI("Select all command reaches original shell input","$('url').selectionStart===0&&$('url').selectionEnd===$('url').value.length");
        await Eval("Object.assign(pref.theme,{name:'Clay',bg:'Clay',color:themes.Clay[0],mode:'light'});apply(pref.theme);$('url').blur()");
        File.WriteAllText(Path.Combine(DeviceRoot,"context-fixture.html"),"<!doctype html><title>Context page</title><body style='padding:60px'><a id='qaLink' href='https://sample.invalid/context-fixture.html'>Synthetic link</a><p id='qaText'>Synthetic selected words, not private</p><input id='qaInput' value='Text field'></body>");
        await Eval("window.ctxPage=createNewTab(true,'https://sample.invalid/context-fixture.html')");
        int id=Int32.Parse(await Eval("ctxPage"));
        for(int i=0;i<180;i++){Page q;if(pages.TryGetValue(id,out q)&&q.loaded&&q.view!=null&&q.view.Visible&&q.view.CoreWebView2.DocumentTitle=="Context page")break;await Task.Delay(150);}
        var p=pages[id];var core=p.view.CoreWebView2;
        Check("Synthetic page loaded",p.loaded&&p.view.Visible&&core.DocumentTitle=="Context page");
        await MiddleClick(core,ClickPoint("#qaLink"),"right");await WaitContext();
        Check("Native webpage link menu keeps engine and Glass commands",contextMenu.names.Any(n=>n.Contains("Link"))&&contextMenu.menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="Поиск на странице"));
        Check("Light Clay native popup and actual rounded region",((GlassMenuRenderer)contextMenu.menu.Renderer).background.GetBrightness()>.80f&&contextMenu.menu.Region!=null&&!contextMenu.menu.Region.IsVisible(0,0));
        ContextScreenshot("ClaySiteContext");
        await ClickOutsideNativeContext(p,"Click outside link menu");
        await Task.Delay(150);
        p.view.Focus();
        await MiddleClick(core,ClickPoint("#qaLink"),"right");await WaitContext();
        var menuWithSub=contextMenu;
        var outsideAi=menuWithSub.menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i=>i.Name=="glassAIGroup");
        if(outsideAi!=null){outsideAi.ShowDropDown();Check("Nested popup is visible before outside click",outsideAi.DropDown.Visible);}
        await ClickOutsideNativeContext(p,"Click outside entire popup stack");
        await Task.Delay(150);
        p.view.Focus();
        await MiddleClick(core,ClickPoint("#qaLink"),"right");await WaitContext();
        var cancelled=contextMenu;CancelNativeContext(p.view);
        Check("Cancel no selection, deferral completed",cancelled.finished&&cancelled.picked==-1&&contextMenu==null);
        await Task.Delay(150);
        p.view.Focus();
        await MiddleClick(core,ClickPoint("#qaLink"),"right");await WaitContext();
        var customSearch=contextMenu;
        var searchItem=customSearch.menu.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text=="Поиск на странице");
        searchItem.PerformClick();
        Check("Custom leaf closes native menu immediately",!customSearch.menu.Visible);
        for(int i=0;i<80&&contextMenu!=null;i++)await Task.Delay(100);
        Check("Custom leaf completes and disposes native context",customSearch.finished&&customSearch.picked>=0&&customSearch.menu.IsDisposed&&contextMenu==null);
        await Task.Delay(300);
        await AssertUI("Find action reaches Glass shell","$('pageSearch')!==null&&$('findTerm')!==null&&findPageId===ctxPage");
        await Eval("closePageSearch()");
        p.view.Focus();
        await core.ExecuteScriptAsync("(()=>{let r=document.createRange();r.selectNodeContents(document.querySelector('#qaText'));let s=getSelection();s.removeAllRanges();s.addRange(r)})()");
        await MiddleClick(core,ClickPoint("#qaText"),"right");await WaitContext();
        Check("Selected text keeps copy and a Glass AI command",contextMenu.names.Contains("copy")&&contextMenu.menu.Items.Cast<ToolStripItem>().Any(item=>item.Text.StartsWith("Glass AI")));
        var root=contextMenu.menu;
        var ai=root.Items.OfType<ToolStripMenuItem>().Single(i=>i.Name=="glassAIGroup");
        Check("One Glass AI submenu with commands",ai.Text=="Glass AI"&&ai.DropDownItems.Count>0&&root.Items.OfType<ToolStripMenuItem>().Count(i=>i.Text.StartsWith("Glass AI"))==1);
        ai.ShowDropDown();
        Check("AI submenu opens without committing",ai.DropDown.Visible&&root.Visible&&contextMenu.picked==-1);
        var nav=contextMenu;
        var nested=ai.DropDownItems.OfType<ToolStripMenuItem>().First(i=>i.Enabled);
        var sub=ai.DropDown;
        nested.PerformClick();
        Check("Nested leaf dismisses both popups",!root.Visible&&!sub.Visible);
        for(int i=0;i<80&&contextMenu!=null;i++)await Task.Delay(100);
        Check("Nested selection completes once",nav.finished&&nav.picked>=0&&root.IsDisposed&&contextMenu==null);
        await Task.Delay(250);
        await Eval("dismiss()");
        p.view.Focus();
        await core.ExecuteScriptAsync("getSelection().removeAllRanges();document.body.insertAdjacentHTML('beforeend','<div id=qaPlain style=position:fixed;bottom:15px;left:25px;width:120px;height:40px>Glass</div>')");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var popup=contextMenu.menu;var plain=contextMenu;
        CheckNavigationRows("Light Clay",popup);
        Check("Both outside detectors available",plain.outsideFallback!=null);
        ContextScreenshot("PlainLightContext");
        // Verify fallback after a hook that installed but cannot deliver.
        if(plain.outsideHook!=IntPtr.Zero){ContextUninstallMouse(plain.outsideHook);plain.outsideHook=IntPtr.Zero;}
        Check("Independent timer active after removing hook",plain.outsideFallback!=null);
        await ClickOutsideNativeContext(p,"Click outside with independently polled detector");
        await Task.Delay(200);
        await Eval("Object.assign(pref.theme,{name:'Clay',bg:'Clay',color:themes.Clay[0],mode:'dark'});apply(pref.theme)");
        p.view.Focus();
        await core.ExecuteScriptAsync("document.getElementById('qaPlain').style.left='190px'");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var dark=contextMenu;
        Check("Dark Clay native menu palette",((GlassMenuRenderer)dark.menu.Renderer).background.GetBrightness()<.3f);
        CheckNavigationRows("Dark Clay",dark.menu);
        ContextScreenshot("PlainDarkContext");
        var reload=dark.menu.Items.OfType<ToolStripMenuItem>().Single(i=>i.Name=="reload");
        Check("Reload enabled",reload.Enabled);
        await ClickNativeMenuItem(reload);
        Check("Physical action click closes and dispatches once",dark.finished&&dark.picked>=0&&dark.menu.IsDisposed&&contextMenu==null);
        for(int i=0;i<80&&(!p.loaded||p.loading);i++)await Task.Delay(100);
        p.view.Focus();
        await core.ExecuteScriptAsync("if(!document.getElementById('qaPlain'))document.body.insertAdjacentHTML('beforeend','<div id=qaPlain style=position:fixed;bottom:15px;left:190px;width:120px;height:40px>Glass</div>')");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var esc=contextMenu;
        try{ContextFixtureKey(0x1B,0,0,UIntPtr.Zero);await Task.Delay(120);}
        finally{ContextFixtureKey(0x1B,0,2,UIntPtr.Zero);}
        for(int i=0;i<30&&contextMenu!=null;i++)await Task.Delay(50);
        Check("Physical Escape dismisses popup",esc.finished&&esc.picked==-1&&esc.menu.IsDisposed&&contextMenu==null);
        Log("Glass context fixture done");Close();
    }
}
#endif
