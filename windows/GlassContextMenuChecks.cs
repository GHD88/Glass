#if TEST
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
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
        var selected=contextMenu;selected.menu.Items.Cast<ToolStripItem>().First(x=>x.Name=="selectAll").PerformClick();selected.menu.Close();
        for(int i=0;i<80&&contextMenu!=null;i++)await Task.Delay(100);
        Check("Native default command ID executed",selected.finished&&selected.picked>=0);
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
        var cancelled=contextMenu;CancelNativeContext(p.view);
        Check("Cancel no selection, deferral completed",cancelled.finished&&cancelled.picked==-1&&contextMenu==null);
        await core.ExecuteScriptAsync("(()=>{let r=document.createRange();r.selectNodeContents(document.querySelector('#qaText'));let s=getSelection();s.removeAllRanges();s.addRange(r)})()");
        await MiddleClick(core,ClickPoint("#qaText"),"right");await WaitContext();
        Check("Selected text keeps copy and a Glass AI command",contextMenu.names.Contains("copy")&&contextMenu.menu.Items.Cast<ToolStripItem>().Any(item=>item.Text.StartsWith("Glass AI")));
        var root=contextMenu.menu;
        var ai=root.Items.OfType<ToolStripMenuItem>().Single(i=>i.Name=="glassAIGroup");
        Check("One Glass AI submenu with commands",ai.Text=="Glass AI"&&ai.DropDownItems.Count>0&&root.Items.OfType<ToolStripMenuItem>().Count(i=>i.Text.StartsWith("Glass AI"))==1);
        ai.ShowDropDown();
        Check("AI submenu opens",ai.DropDown.Visible);
        ai.HideDropDown();
        var nav=contextMenu;CancelNativeContext();
        Check("Repeated menu cleanup works",nav.finished&&contextMenu==null);
        await core.ExecuteScriptAsync("getSelection().removeAllRanges();document.body.insertAdjacentHTML('beforeend','<div id=qaPlain style=position:fixed;bottom:15px;left:25px;width:120px;height:40px>Glass</div>')");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var popup=contextMenu.menu;
        Check("Quick commands exist",popup.quickHost!=null);
        var buttons=popup.quickHost.Control.Controls.Cast<Button>().OrderBy(x=>x.Left).ToArray();
        Log("Quick commands "+String.Join(",",buttons.Select(b=>b.Name)));
        Check("Five commands in order",buttons.Select(b=>b.Name).SequenceEqual(new[]{"back","forward","reload","saveAs","print"}));
        Check("Icons fit row",buttons.All(b=>b.Image!=null&&b.Right<=popup.quickHost.Width));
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
        p.view.Focus();
        await core.ExecuteScriptAsync("document.getElementById('qaPlain').style.left='190px'");
        await MiddleClick(core,ClickPoint("#qaPlain"),"right");await WaitContext();
        var enterRow=contextMenu;
        var print=enterRow.menu.quickHost.Control.Controls.Cast<Button>().Single(b=>b.Name=="print");
        print.Focus();
        Check("Up to menu end",enterRow.menu.NavigateRow(Keys.Up));
        Check("Down returns to row",enterRow.menu.NavigateRow(Keys.Down));
        enterRow.menu.quickHost.Control.Controls.Cast<Button>().Single(b=>b.Name=="reload").Focus();
        Check("Enter invokes command",enterRow.menu.NavigateRow(Keys.Enter));
        await Task.Delay(250);
        Check("Enter completed selection",enterRow.finished&&enterRow.picked>=0);
        Log("Glass context fixture done");Close();
    }
}
#endif
