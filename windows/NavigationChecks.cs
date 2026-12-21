#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Glass {
    async Task CheckNavigation(){
        Size=new Size(1440,910);
        string directory=Path.Combine(Root,"testing");
        File.Copy(Path.Combine(Root,"ui","Glass.png"),Path.Combine(directory,"mark.png"),true);
        File.WriteAllText(Path.Combine(directory,"mark.html"),"<!doctype html><meta charset=utf-8><title>Студия Glass</title><link rel=icon type=image/png href='/mark.png'><h1>Glass</h1>");
        await Eval("navigate('https://sample.invalid/mark.html')");
        for(int i=0;i<55;i++){
            await Task.Delay(180);
            if(await Eval("document.querySelector('#tab-1 img.siteMark')?.naturalWidth===32")=="true")break;
        }
        if(pages.ContainsKey(1))Log("Native icon URI "+pages[1].view.CoreWebView2.FaviconUri);
        await AssertUI("Native icon","active().favicon.length>40&&document.querySelector('#tab-1 img.siteMark')?.naturalWidth===32");
        await Eval("window.savedMark=active().favicon;navigationEvent(20,{tabId:1,uri:'https://stale.invalid',icon:savedMark.slice(0,-8)})");
        await AssertUI("Stale icon ignored","active().favicon===savedMark");
        await Eval(@"for(const [title,uri] of [['ВКонтакте','https://vk.com'],['YouTube','https://www.youtube.com'],['Google','https://www.google.com'],['GitHub','https://github.com'],['Почта','https://mail.example.org']]){
          const id=createNewTab(false);Object.assign(tabs.get(id),{home:false,uri,title,lazy:true})
        } createNewTab(true);saveSession()");
        await Task.Delay(650);
        await AssertUI("VK offline fallback","!!document.querySelector('#tab-2 .brand-vk')&&$('tab-2').offsetWidth>110");
        await WindowPreview("Start");
        await Eval("document.querySelector('#home [data-act=menu]').click()");
        await Task.Delay(300);await WindowPreview("Menu");
        await AssertUI("Short main menu","$$('#actions button').length<=10&&$$('[data-category]').length>=3");
        await Eval("document.querySelector('[data-category]').click()");
        await AssertUI("Menu branch","!!$('menuReturn')||!!$('sideMenu')");
        await Press(Keys.Escape);
        await AssertUI("Escape to categories","modal==='menu'&&!$('menuReturn')&&!$('sideMenu')");
        await Eval("dismiss();act('tablist');$('tabQuery').value='вконт';$('tabQuery').oninput()");
        await AssertUI("Find VK","$$('.tabResult').length===1&&!!document.querySelector('#tabResults .brand-vk')");
        await Eval("dismiss();tabOptions(2)");await Task.Delay(260);await WindowPreview("TabMenu");
        await Eval("dismiss();act('closeAfter',6);act('confirm')");
        await AssertUI("Close right","tabs.size===6");
        await Eval("act('undoSet')");
        await AssertUI("Undo close right","tabs.size===7");
        await Press(Keys.Control|Keys.D1);
        await AssertUI("First tab shortcut","activeTabId===1");
        await Press(Keys.Control|Keys.D9);
        await AssertUI("Last tab shortcut","active().home");
        await Press(Keys.Control|Keys.Oemcomma);
        await WindowPreview("Preferences");
        await AssertUI("Wallpaper shortcut","!!document.querySelector('.presets>.customPreset[data-act=wallfile]')");
        await Eval("$('findSetting').value='ширина';$('findSetting').oninput();$('findSetting').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}))");
        await AssertUI("Settings lookup","section==='Вкладки'&&!!$('tabDensity')");
        await Eval("$('tabDensity').value='compact';$('tabDensity').dispatchEvent(new Event('change'));");
        await AssertUI("Compact tabs","document.body.dataset.density==='compact'&&$('tab-2').offsetWidth<=154");
        await Eval("act('section','Внешний вид');themeEdit.mode='light';previewTheme()");
        await Task.Delay(500);await WindowPreview("LightPreferences");
        Size=new Size(525,740);await Task.Delay(550);
        await AssertUI("No settings overflow","$('config').scrollWidth<=$('config').clientWidth+1");
        await WindowPreview("NarrowPreferences");
        await Eval("act('section','Главная');act('back');saveSession()");
        await Task.Delay(450);
    }
}
#endif
