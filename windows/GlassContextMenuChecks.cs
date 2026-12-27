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
    async Task ClickOutsideNativeContext(Page page,string label){
        var old=contextMenu;
        var bounds=page.view.RectangleToScreen(page.view.ClientRectangle);
        var points=new[]{new Point(bounds.Right-35,bounds.Top+45),new Point(bounds.Right-35,bounds.Bottom-45),
            new Point(bounds.Left+35,bounds.Bottom-45),new Point(bounds.Left+bounds.Width/2,bounds.Top+45)};
        Point at=Point.Empty;bool found=false;
        foreach(var point in points){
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
            await Task.Delay(65);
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
    void CheckQuickRowSurface(string name, RoundedGlassMenu popup){
        var host=popup.quickHost;
        var buttons=host.Control.Controls.Cast<Button>().ToArray();
        var palette=(GlassMenuRenderer)popup.Renderer;
        Check(name+" custom controls",buttons.All(b=>b is QuickContextButton&&b.BackColor==palette.background&&b.FlatAppearance.BorderSize==0));
        using(var picture=new Bitmap(host.Control.Width,host.Control.Height)){
            host.Control.DrawToBitmap(picture,new Rectangle(0,0,picture.Width,picture.Height));
            // Outside the rounded hover shape, each of the button's corners
            // must match the common row surface even if it is disabled.
            bool flat=buttons.All(b=>picture.GetPixel(b.Left+1,b.Top+1).ToArgb()==palette.background.ToArgb()&&
                 picture.GetPixel(b.Right-2,b.Bottom-2).ToArgb()==palette.background.ToArgb());
            Check(name+" no rectangular tiles",flat);
        }
    }
    async Task GlassContextFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Size=new Size(1320,850);await Eval("dismiss();glassArc.chooseStyle('arctic');act('home')");
        await Task.Delay(350);
        await MiddleClick(ui.CoreWebView2,ClickPoint("#arcServicePins [data-arg=vk]"),"right");
        await AssertUI("Arctic pinned service opens rounded actions on right click","modal==='markMenu'&&$$('[data-service-choice]').length===5&&$('modalName').textContent==='ВКонтакте'&&parseFloat(getComputedStyle($('dialog')).borderTopLeftRadius)>=10&&$('dialog').getBoundingClientRect().right<=innerWidth");
        await Snapshot("ServiceContext",ui.CoreWebView2);
        await Eval("window.ctxOpens=[];window.ctxOriginal=createNewTab;createNewTab=(...args)=>{ctxOpens.push(args);return 123};document.querySelector('[data-service-choice=background]').click();createNewTab=ctxOriginal");
        await AssertUI("Background action uses correct URL without moving active tab","ctxOpens.length===1&&ctxOpens[0][0]===false&&ctxOpens[0][1]==='https://vk.com/'&&!modal");
        await Eval("document.querySelector('#arcServicePins [data-arg=vk]').dispatchEvent(new KeyboardEvent('keydown',{key:'F10',shiftKey:true,bubbles:true,cancelable:true}))");
        await AssertUI("Keyboard context action available","modal==='markMenu'&&document.activeElement?.dataset.serviceChoice==='open'");
        await Eval("document.querySelector('[data-service-choice=remove]').click()");
        await AssertUI("Unpin persists and only affects service list","!document.querySelector('#arcServicePins [data-arg=vk]')&&!pref.pc.arcServices.includes('vk')&&pref.pc.arcServices.includes('youtube')");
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
        var popup=contextMenu.menu;
        Check("Quick commands exist",popup.quickHost!=null);
        var buttons=popup.quickHost.Control.Controls.Cast<Button>().OrderBy(x=>x.Left).ToArray();
        Log("Quick commands "+String.Join(",",buttons.Select(b=>b.Name)));
        Check("Five commands in order",buttons.Select(b=>b.Name).SequenceEqual(new[]{"back","forward","reload","saveAs","print"}));
        Check("Icons fit row",buttons.All(b=>b.Image!=null&&b.Right<=popup.quickHost.Width));
        CheckQuickRowSurface("Light Clay quick row",popup);
        var disabled=buttons.FirstOrDefault(b=>!b.Enabled);
        if(disabled!=null){
            disabled.PerformClick();
            Check("Disabled controls cannot select or close",contextMenu!=null&&contextMenu.picked==-1&&popup.Visible);
        }
        ContextScreenshot("QuickRow");
        var first=buttons.First(b=>b.Enabled);
        first.Focus();
        Check("Right arrow",popup.NavigateRow(Keys.Right)&&!first.Focused);
        Check("Left arrow",popup.NavigateRow(Keys.Left)&&first.Focused);
        var cancelRow=contextMenu;
        Check("Escape handled",popup.NavigateRow(Keys.Escape));
        await Task.Delay(150);
        Check("Escape cancels row",cancelRow.finished&&cancelRow.picked==-1&&contextMenu==null);
        await Task.Delay(350);
        await Eval("Object.assign(pref.theme,{name:'Clay',bg:'Clay',color:themes.Clay[0],mode:'dark'});apply(pref.theme)");
        p.view.Focus();
        await core.ExecuteScriptAsync("document.getElementById('qaPlain').style.left='190px'");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var enterRow=contextMenu;
        Check("Dark Clay quick row palette",((GlassMenuRenderer)enterRow.menu.Renderer).background.GetBrightness()<.3f);
        CheckQuickRowSurface("Dark Clay quick row",enterRow.menu);
        ContextScreenshot("ClayDarkQuickRow");
        var print=enterRow.menu.quickHost.Control.Controls.Cast<Button>().Single(b=>b.Name=="print");
        print.Focus();
        Check("Up to menu end",enterRow.menu.NavigateRow(Keys.Up));
        Check("Down returns to row",enterRow.menu.NavigateRow(Keys.Down));
        enterRow.menu.quickHost.Control.Controls.Cast<Button>().Single(b=>b.Name=="reload").Focus();
        Check("Enter invokes command",enterRow.menu.NavigateRow(Keys.Enter));
        Check("Quick row closes immediately",!enterRow.menu.Visible);
        await Task.Delay(250);
        Check("Enter completed selection",enterRow.finished&&enterRow.picked>=0&&enterRow.menu.IsDisposed&&contextMenu==null);
        Log("Glass context fixture done");Close();
    }
}
#endif
