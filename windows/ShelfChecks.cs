#if TEST
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task CheckDaily(){
        File.WriteAllText(Path.Combine(Root,"testing","page.html"),"<!doctype html><html lang=en><title>Daily</title><body>Glass on Windows</body></html>");
        await Eval("navigate('https://sample.invalid/page.html')");
        for(int i=0;i<60;i++){await Task.Delay(150);if(await Eval("active().language==='en'")=="true")break;}
        await AssertUI("Translate offer","$('translateButton').classList.contains('languageOffer')");
        await Press(Keys.Control|Keys.Oemplus);
        Check("Site scale",pages[1].view.ZoomFactor>1);
        await Press(Keys.Control|Keys.D0);
        Check("Reset scale",pages[1].view.ZoomFactor==1);
        Check("Download warning",Risky("x.pdf.exe")&&!Risky("x.pdf"));
        await Press(Keys.Control|Keys.F);
        await Eval("$('findTerm').value='Glass';$('findTerm').dispatchEvent(new Event('input'))");
        await Task.Delay(650);await WindowPreview("Find");
        Check("Find result",pages[1].view.CoreWebView2.Find.MatchCount==1);
        await Eval("act('closeFind')");
        await Eval("openConfig('Поиск')");
        await AssertUI("Search settings","!$('sectionBody').querySelector('[data-act=remoteHints]')&&$('sectionBody').querySelectorAll('[data-act=chooseEngine]').length===4");
        await Eval("openConfig('Резервные копии');act('saveBackup');pref.engine='Bing';act('restoreBackup')");
        await AssertUI("Settings restored","pref.engine==='Google'");
        await Eval("$('configBack').click()");
        foreach(string name in new[]{"Google","Яндекс","DuckDuckGo","Bing"}){
            await Eval("pref.engine='"+name+"';act('address')");
            await Task.Delay(300);
            await Eval("$('url').focus();$('url').value='windows';$('url').dispatchEvent(new Event('input'))");
            for(int j=0;j<52;j++){await Task.Delay(170);if(await Eval("matchItems.some(m=>m.label===pref.engine)")=="true")break;}
            Log(name+" hints "+await Eval("[matchItems.some(m=>m.label===pref.engine&&m.uri.startsWith(engines[pref.engine])),!!$('addressMatches').querySelector('small')]"));
            await WindowPreview(name+"Hints");
            await Eval("clearMatches();$('url').blur()");await Task.Delay(350);
        }
    }
    async Task CheckShelf(){
        File.WriteAllText(Path.Combine(Root,"testing","page.html"),@"<!doctype html><meta charset=utf-8><title>Поиск</title>
<style>body{margin:0;padding:40px 10%;font:16px Segoe UI;background:#202124;color:#ddd;min-height:1200px}
.light{background:white;color:#343434}.RNNXgb{padding:14px 24px;border-radius:32px;max-width:620px}
h3{margin:7px 0;font-weight:500;font-size:23px}a{color:#a7bdff;text-decoration:none}.light a{color:#164dad}
section{margin:36px 0}</style><div class=RNNXgb>музеи москвы</div><div id=search>
<section>museum.example<a href=#><h3>Музеи Москвы</h3></a>Выставки, события и экскурсии на выходных.</section>
<section>art.example<a href=#><h3>Картинные галереи</h3></a>Собрания живописи и графики.</section>
<section>city.example<a href=#><h3>Прогулки по городу</h3></a>Маршруты по историческому центру.</section></div>");
        await Eval("navigate('https://sample.invalid/page.html')");
        for(int i=0;i<60;i++){await Task.Delay(180);if(await Eval("active().title==='Поиск'")=="true")break;}
        var core=pages[1].view.CoreWebView2;
        await Task.Delay(550);
        Check("Local tint",await core.ExecuteScriptAsync("getComputedStyle(document.body).backgroundImage.includes('radial-gradient')")=="true");
        await Eval("act('shelve',1);dismiss()");
        await AssertUI("Shelf separate","!$('bookLinks').children.length");
        await Eval("window.dragBookmark=()=>{const b=$('tab-1').querySelector('[data-act=switch]'),r=b.getBoundingClientRect(),dest=$('bookLinks').getBoundingClientRect();beginDrag({target:b,clientX:r.x+6,clientY:r.y+10});finishDrag({clientX:dest.x+10,clientY:dest.y+10})};dragBookmark()");
        await Task.Delay(600);
        await AssertUI("Dropped tab","$('bookLinks').children.length===1&&active().isFavorite");
        await Eval("dragBookmark()");await Task.Delay(420);
        await AssertUI("Unique","bookmarkLinks.length===1");
        await Press(Keys.Control|Keys.Shift|Keys.B);
        await AssertUI("Hidden","!$('bookShelf').offsetHeight");
        await Press(Keys.Control|Keys.Shift|Keys.B);
        await AssertUI("Visible","$('bookShelf').offsetHeight>0");
        await Eval("$('bookLinks').firstElementChild.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,clientX:70,clientY:96}))");
        await AssertUI("Bookmark context","modal==='markMenu'");
        await Eval("[...document.querySelectorAll('.markCmd')].find(b=>b.textContent.includes('новую папку')).click();$('folderForm').elements[0].value='Поездки';$('folderForm').requestSubmit();refreshBookmarks()");
        await Task.Delay(470);
        await AssertUI("Folder persists","$('bookLinks').textContent.trim()==='Поездки'");
        await Eval("$('bookLinks').firstElementChild.click()");await Task.Delay(450);
        await AssertUI("Folder link","modal==='markFolder'&&!!document.querySelector('#dialog [data-act=bookLink]')");
        await WindowPreview("Folder");
        await Eval("dismiss();$('bookLinks').firstElementChild.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}));[...document.querySelectorAll('.markCmd')].find(b=>b.textContent.includes('Убрать папку')).click()");
        await AssertUI("Links survive removal","!folders.length&&$('bookLinks').firstElementChild.dataset.act==='bookLink'");
        await Eval("addFavorite({uri:'https://sample.invalid/b',title:'Яндекс'},refreshBookmarks)");
        await Task.Delay(400);
        await Eval("$('bookLinks').dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}));[...document.querySelectorAll('.markCmd')].find(b=>b.textContent.includes('Сортировать')).click()");
        await AssertUI("Sort","$('bookLinks').children.length===2&&$('bookLinks').firstElementChild.textContent.includes('Поиск')");
        await Eval("openConfig('Главная');document.querySelector('#toolOrder [data-step=\"1\"]').click()");
        await Task.Delay(330);
        await AssertUI("Reordered tools","$('translateButton').nextElementSibling===$('addonButton')");
        await Eval("$('configBack').click()");await Task.Delay(500);await WindowPreview("Search");
        await core.ExecuteScriptAsync("document.body.className='light';window.marker=77");
        await Eval("apply({...pref.theme,name:'Orange',bg:'Orange',color:themes.Orange[0]})");
        await Task.Delay(500);await WindowPreview("SearchLight");
        await Eval("act('settings');act('section','Главная');window.tapQuick=()=>{const b=document.querySelector('#sectionBody [data-act=quickList]');b.scrollIntoView({block:'center',behavior:'instant'});const r=b.getBoundingClientRect();const el=document.elementFromPoint(r.x+r.width/2,r.y+r.height/2);el.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}));el.click()};");
        await Task.Delay(400);
        for(int i=0;i<2;i++){
            await Eval("tapQuick()");await Task.Delay(350);
            await AssertUI("Quick open","modal==='quickList'");
            await Eval("tapQuick()");await Task.Delay(350);
            await AssertUI("Quick close","!modal");
            await Eval(i==0?"$('configBack').click()":"document.querySelector('#bar [data-act=back]').click()");
            await Task.Delay(500);
            await AssertUI("Back removes settings","tabs.size===1&&activeTabId===1");
            Check("Page intact",await core.ExecuteScriptAsync("window.marker===77")=="true");
            if(i==0){await Eval("openConfig('Главная')");await Task.Delay(420);}
        }
    }
}
#endif
