#if TEST
using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed partial class Glass {
    async Task CheckTools(){
        await Eval(@"window.tapTool=selector=>{const b=document.querySelector(selector);b.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}));b.click()}");
        foreach(var name in new[]{"recentFiles","addons","menu","guard","spaces","tablist","overview","favorites","history","ai"}){
            string sel=name=="history"?"footer [data-act=history]":name=="favorites"?"#bookShelf [data-act=favorites]":name=="ai"||name=="menu"||name=="spaces"?"#bar [data-act="+name+"]":"[data-act="+name+"]";
            await Eval("tapTool('"+sel+"')");await Task.Delay(320);
            await AssertUI("Open "+name,"modal==='"+name+"'||libraryType==='"+name+"'||('"+name+"'==='ai'&&!$('side').hidden)");
            if(name=="recentFiles"){
                await Eval("transfers=[{id:1,name:'Glass.zip',complete:true,received:2388448,total:2388448},{id:2,name:'Фото.png',active:true,received:280012,total:540010}];transferList()");
                await WindowPreview("Recent");
            }
            if(name=="addons")await WindowPreview("Extensions");
            await Eval("tapTool('"+sel+"')");await Task.Delay(125);
            await AssertUI("Close "+name,"!modal&&!libraryType&&$('side').hidden");
        }
        await Eval("act('recentFiles');document.querySelector('#dialog [data-act=downloads]').click()");await Task.Delay(460);
        await AssertUI("Full right downloads","!modal&&libraryType==='downloads'&&$('library').getBoundingClientRect().right>=innerWidth-8");
        await Eval("act('closeLibrary');act('settings')");
        foreach(var term in new[]{"отступ над доком","цвет поиска","плотность вкладок","сон вкладок","пароли","приватность"}){
            await Eval("$('findSetting').value='"+term+"';$('findSetting').oninput();$('findSetting').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}))");
            Log(await Eval("[section,$('findSetting')?.value,document.activeElement.tagName,document.activeElement.id,$('dockSize')?.offsetWidth,$('config').hidden,$('noSection')?.hidden]"));
            await AssertUI("Find "+term,"$('findSetting').value==='"+term+"'&&$('sectionBody').contains(document.activeElement)");
        }
        await Eval("act('back');apply({...pref.theme,name:'Rose',bg:'Rose',color:themes.Rose[0]})");
        await Task.Delay(400);await WindowPreview("Toolbar");
        foreach(int width in new[]{800,525}){
            Size=new Size(width,width==800?550:480);await Task.Delay(400);
            await WindowPreview("Home"+width);
            Log("Bottom "+await Eval("[innerHeight,document.querySelector('footer').getBoundingClientRect().bottom,$('cards').getBoundingClientRect().bottom]"));
            await AssertUI("Home "+width,"document.querySelector('footer').getBoundingClientRect().top>=$('cards').getBoundingClientRect().bottom&&document.querySelector('footer').getBoundingClientRect().bottom<=innerHeight+1");
        }
        await Eval("const settingsId=[...tabs].find(([id,t])=>t.config)?.[0];if(settingsId)closeTab(settingsId)");
        for(int i=1;i<=50;i++){
            if(i>1)await Eval("createNewTab(true)");
            if(i!=1&&i!=12&&i!=26&&i!=50)continue;
            foreach(int width in new[]{525,800,1366}){
                Size=new Size(width,740);await Task.Delay(200);
                Log("Strip "+await Eval("[innerWidth,tabs.size,$('tabs').clientWidth,$('tabs').scrollWidth,$('tab-'+activeTabId).offsetWidth,$('tabMore').textContent]"));
                await AssertUI("Active "+width,"$('tab-'+activeTabId).offsetWidth>=100&&$('tabs').scrollWidth<=$('tabs').clientWidth+1&&$('strip').scrollWidth<=innerWidth+1");
            }
        }
        await WindowPreview("Busy");
        Log("Toolbar done");
    }
}
#endif
