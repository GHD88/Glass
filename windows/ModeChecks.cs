#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Glass {
    async Task<Glass> WaitPrivate(){
        for(int i=0;i<80;i++){
            await Task.Delay(150);
            if(alternate!=null&&alternate.ready&&await alternate.Eval("document.readyState==='complete' && document.querySelectorAll('.card').length===3 && !!document.body.style.getPropertyValue('--dockInset')")=="true")break;
        }
        Check("Embedded private mode",alternate!=null&&alternateOn&&alternate.ready&&alternate.incognito&&!alternate.TopLevel&&alternate.Visible&&!surface.Visible&&alternate.Parent==this&&alternate.ClientSize==ClientSize);
        return alternate;
    }
    async Task HoverMenu(string selector){
        string coords=await Eval("(()=>{const b=document.querySelector('"+selector+"').getBoundingClientRect();return {type:'mouseMoved',x:b.x+b.width/2,y:b.y+b.height/2}})()");
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",coords);
    }
    async Task CheckModes(){
        var original=Handle;
        await Eval("document.querySelector('[data-act=maximize]').click()");
        await Task.Delay(660);
        var area=Screen.FromControl(this).WorkingArea;
        Log("Area "+area+" frame "+Bounds+" inset "+await Eval("[document.body.style.getPropertyValue('--dockInset'),innerHeight-document.querySelector('footer').getBoundingClientRect().bottom]"));
        Check("Taskbar edge preserved",WindowState==FormWindowState.Maximized&&Bounds.Left==area.Left&&Bounds.Top==area.Top&&Width==area.Width&&Bottom==area.Bottom-(area==Screen.FromControl(this).Bounds?1:0));
        await AssertUI("Restore glyph, footer clear","$('edges').hidden&&document.querySelector('#win [data-act=maximize]').title==='Восстановить'&&innerHeight-document.querySelector('footer').getBoundingClientRect().bottom>=parseFloat(document.body.style.getPropertyValue('--dockInset'))");
        await WindowPreview("FullHeight");
        await Eval("tabOptions(1)");await Task.Delay(150);
        await HoverMenu(".tabSub summary");
        await Task.Delay(330);
        await AssertUI("Hover opens right","$('sideMenu').getBoundingClientRect().left>=$('dialog').getBoundingClientRect().right && !!document.querySelector('#sideMenu [data-act=overview]')");
        await HoverMenu("#sideMenu [data-act=overview]");
        await Task.Delay(350);
        await AssertUI("Mouse bridge","!!$('sideMenu')");
        await HoverMenu(".tabSub+.tabSub summary");
        await Task.Delay(350);
        await AssertUI("Hover switches submenu","!!document.querySelector('#sideMenu [data-act=closeAfter]')");
        await Press(Keys.Escape);
        await AssertUI("Escape stays in parent","!$('sideMenu')&&modal==='tabOptions'&&document.activeElement===$$('.tabSub summary')[1]");
        await Eval("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}))");
        await AssertUI("Right arrow enters","$('sideMenu').contains(document.activeElement)");
        await WindowPreview("Submenu");
        await Eval("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowLeft',bubbles:true}))");
        await AssertUI("Left arrow returns","!$('sideMenu')&&document.activeElement===$$('.tabSub summary')[1]");
        await Eval("dismiss();draft='normal';localStorage.setItem('test-mode','regular');$('privateNew').click()");
        var priv=await WaitPrivate();
        Check("Same host",Handle==original&&priv.ui.CoreWebView2.Profile.IsInPrivateModeEnabled);
        await priv.AssertUI("Separate profile","incognito&&!localStorage.getItem('test-mode')&&tabs.size===1&&!draft");
        await priv.AssertUI("Maximized on first private frame","$('edges').hidden");
        await priv.Eval("draft='private';localStorage.setItem('test-mode','secret');createNewTab(true)");
        await Task.Delay(500);await priv.WindowPreview("Obsidian");
        await priv.Eval("$('privateFlag').click()");await Task.Delay(550);
        Check("Return to regular",!alternateOn&&surface.Visible&&!priv.Visible&&Handle==original);
        await AssertUI("Normal tabs and draft","tabs.size===1&&draft==='normal'&&localStorage.getItem('test-mode')==='regular'");
        await Press(Keys.Control|Keys.Shift|Keys.N);
        await priv.AssertUI("Private tabs and draft","tabs.size===2&&draft==='private'&&localStorage.getItem('test-mode')==='secret'");
        await priv.Eval("document.querySelector('[data-act=maximize]').click()");await Task.Delay(500);
        Check("Restore from private",WindowState==FormWindowState.Normal);
        await priv.AssertUI("Square glyph","!$('edges').hidden&&document.querySelector('#win [data-act=maximize]').title==='Развернуть'");
        await priv.Press(Keys.Control|Keys.Shift|Keys.N);
        Check("Keyboard return",!alternateOn);
        Size=new Size(1240,805);
        File.WriteAllText(Path.Combine(Root,"testing","mode.html"),"<!DOCTYPE html><meta charset=utf-8><title>Страница</title><body style='background:#e8e4fa;font:21px Segoe UI;padding:60px'>Проверка меню и режимов</body>");
        await Eval("navigate('https://sample.invalid/mode.html')");
        for(int i=0;i<50;i++){await Task.Delay(180);if(await Eval("active().title==='Страница'")=="true")break;}
        var normal=pages[1].view;
        await normal.CoreWebView2.ExecuteScriptAsync("window.modeMarker=123;localStorage.setItem('regular','1')");
        await Eval("$('splitBtn').click()");await Task.Delay(450);
        await AssertUI("Split new page on right","modal==='splitPicker'&&!!$('pairForm')&&$('dialog').getBoundingClientRect().left>=$('page').getBoundingClientRect().right");
        await WindowPreview("Split");
        await Eval("$('splitBtn').click()");await Task.Delay(250);
        await AssertUI("Close split picker","!modal&&$('page').clientWidth>innerWidth*.9");
        await Eval("act('menu')");await Task.Delay(200);
        await HoverMenu("[data-category]");
        await Task.Delay(450);
        await AssertUI("Main hover opens left","$('sideMenu').getBoundingClientRect().right<=$('dialog').getBoundingClientRect().left && $('sideMenu').getBoundingClientRect().bottom<=innerHeight");
        Check("Two holes in web page",normal.Visible&&normal.Region!=null&&cutouts.Count==2);
        await WindowPreview("MainMenu");
        await HoverMenu("#sideMenu button");
        await Task.Delay(400);
        await AssertUI("Left menu remains accessible","!!$('sideMenu')&&$('sideMenu').matches(':hover')");
        await HoverMenu("#findAction");await Task.Delay(460);
        await AssertUI("Pointer leaves submenu","!$('sideMenu')&&modal==='menu'");
        await Eval("dismiss()");await Task.Delay(230);
        Check("Clip cleared",normal.Visible&&normal.Region==null);
        await Press(Keys.Control|Keys.Shift|Keys.N,pages[1]);
        await priv.Eval("navigate('https://sample.invalid/mode.html')");
        for(int i=0;i<50;i++){await Task.Delay(180);if(await priv.Eval("active().title==='Страница'")=="true")break;}
        var secret=priv.pages[2].view;
        Check("Web page isolation",!normal.Visible&&secret.Visible&&secret.CoreWebView2.Profile.IsInPrivateModeEnabled&&await secret.CoreWebView2.ExecuteScriptAsync("localStorage.getItem('regular')")=="null");
        await priv.Eval("act('menu');document.querySelector('#actions [data-act=endPrivate]').click()");
        await priv.AssertUI("Explicit end confirmation","modal==='confirmation'");
        await priv.Eval("act('confirm')");await Task.Delay(700);
        Check("Private pages closed",alternate==null&&secret.IsDisposed&&normal.Visible&&await normal.CoreWebView2.ExecuteScriptAsync("window.modeMarker")=="123");
        await Press(Keys.Control|Keys.Shift|Keys.N);
        priv=await WaitPrivate();
        await priv.AssertUI("Fresh private session","!draft&&tabs.size===1&&!localStorage.getItem('test-mode')");
        await priv.Press(Keys.Control|Keys.Shift|Keys.N);
        Size=new Size(510,600);await Task.Delay(330);
        await Eval("tabOptions(1);document.querySelector('.tabSub summary').click()");await Task.Delay(280);
        await AssertUI("Narrow inline fallback","!!document.querySelector('.tabSub[open]')&&!$('sideMenu')&&$('dialog').getBoundingClientRect().right<=innerWidth");
        await Eval("dismiss();act('menu');document.querySelector('[data-category]').click()");
        await AssertUI("Narrow menu","!!$('menuReturn')&&!$('sideMenu')");
        Log("Modes done");
    }
}
#endif
