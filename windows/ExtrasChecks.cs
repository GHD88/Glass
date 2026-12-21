#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
sealed partial class Glass {
    async Task VerifyExtras(){
        var dir=Path.Combine(Root,"testing","extension");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir,"manifest.json"),"{\"manifest_version\":3,\"name\":\"Glass Test\",\"version\":\"1.0\"}");
        var profile=pages[1].view.CoreWebView2.Profile;
        var sample=Path.Combine(MigrationRoot,@"Google\Chrome\User Data\Default");
        Directory.CreateDirectory(sample);
        File.WriteAllText(Path.Combine(sample,"Bookmarks"),"{\"roots\":{\"bar\":{\"children\":[{\"url\":\"https://test.invalid/\",\"name\":\"Glass Browser\"}]}}}");
        var copied=Path.Combine(sample,"Extensions",new string('a',32),"1.0");
        CopyPackage(dir,copied);
        Directory.CreateDirectory(Path.Combine(copied,"_metadata"));
        File.WriteAllText(Path.Combine(copied,"_metadata","verified_contents.json"),"{}");
        string package=Path.Combine(Root,"testing","copied");
        CopyPackage(copied,package);
        var addon=await InstallAddon(profile,package);
        string addedId=addon.Id;
        Check("Extension installed",addon.IsEnabled);
        await Eval("act('extras')");
        await Task.Delay(900);
        await AssertUI("Chrome found","$('profilePick').options.length===1");
        await Eval("act('section','Расширения')");
        await Task.Delay(700);
        await Eval("act('chromeList')");
        await Task.Delay(500);
        await AssertUI("Chrome copy list","$('chromeApps').innerText.includes('Glass Test')");
        await Eval("act('extras')");await Task.Delay(700);
        await Eval("act('getBookmarks')");await Task.Delay(500);
        await AssertUI("Profile preview","$('transferPreview').innerText.includes('Glass Browser')");
        await WindowPreview("Import091");
        if(File.Exists(Path.Combine(sample,"History"))){
            await Eval("act('getHistory')");await Task.Delay(500);
            await AssertUI("SQLite history","$('transferPreview').innerText.includes('Visit test')");
        }
        await AssertUI("Extension visible","extensions.length===1&&extensions.some(x=>x.name==='Glass Test')");
        await Eval("act('extToggle',0)");
        await Task.Delay(850);
        Check("Extension off",!(await profile.GetBrowserExtensionsAsync()).First(x=>x.Id==addedId).IsEnabled);
        await Eval("act('extToggle',0)");
        await Task.Delay(850);
        Check("Extension on",(await profile.GetBrowserExtensionsAsync()).First(x=>x.Id==addedId).IsEnabled);
        await Eval("window.sample09=JSON.stringify({roots:{bar:{children:[{url:'https://demo.invalid/',name:'Пример'},{url:'https://demo.invalid/'},{url:'file:///sample'}]}}});previewTransfer(new File([sample09],'Bookmarks'))");
        await Task.Delay(480);
        await AssertUI("Transfer preview","transferData(sample09).entries.length===1&&$('transferPreview').innerText.includes('Пример')");
        await WindowPreview("Extras09");
        await Eval("document.querySelector('#transferPreview .primary').click()");
        await Task.Delay(400);
        await AssertUI("Transfer inserted","$('transferPreview').innerText.includes('Добавлено: 1')");
        await Eval("previewTransfer(new File([sample09],'Bookmarks'))");
        await Task.Delay(300);
        await Eval("document.querySelector('#transferPreview .primary').click()");
        await Task.Delay(350);
        await AssertUI("Transfer dedup","$('transferPreview').innerText.includes('Пропущено: 1')");
        await AssertUI("Firefox JSON","transferData(JSON.stringify({children:[{uri:'https://docs.invalid/'}]})).entries.length===1");
        await Eval("window.history09=transferData(JSON.stringify({'Browser History':[{url:'https://visit.invalid/',time_usec:1700000000000000}]}));mergeTransfer(history09.history,history09.entries).then(n=>window.h09=n)");
        await Task.Delay(400);
        await AssertUI("History transfer","history09.history&&h09===1");
        await Eval("act('dropAddon',0);act('confirm')");
        await Task.Delay(800);
        Check("Extension removed",!(await profile.GetBrowserExtensionsAsync()).Any(x=>x.Id==addedId));
        await VerifyDevices();
        string previous=Environment.GetEnvironmentVariable("GLASS_OLD_INSTALLER");
        if(File.Exists(previous))Check("Local setup version",InspectSetup(previous).Contains("старее"));
    }
}
#endif
