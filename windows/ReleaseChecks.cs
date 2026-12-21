#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    bool testUpgrade;
    const string demoKey="aapbdbdomjkkjkaonfhkkikfgjllcleb";
    const string testSite="https://sample.invalid";
    async Task CheckUpgradeAndReset(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing")&&!incognito);
        File.WriteAllText(Path.Combine(DeviceRoot,"page.html"),"<title>Release</title>Release");
        await Eval("navigate('https://sample.invalid/page.html')");
        for(int i=0;i<60;i++){await Task.Delay(150);if(await Eval("active().title==='Release'")=="true")break;}
        var c=pages[1].view.CoreWebView2;
        var profile=c.Profile;
        await Eval("localStorage.setItem('test.reset','yes');act('bookmark');act('saveBackup')");
        await c.ExecuteScriptAsync("localStorage.setItem('marker','yes');document.cookie='fixture=present; path=/'");
        await profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Geolocation,testSite,CoreWebView2PermissionState.Deny);
        await Task.Delay(500);
        Check("Cookie seeded",(await c.CookieManager.GetCookiesAsync(testSite)).Count>0);
        await AssertUI("Bookmark seeded","bookmarkLinks.length>0&&localStorage.getItem('test.reset')==='yes'");
        File.WriteAllLines(Path.Combine(DeviceRoot,"baseline.txt"),(await profile.GetBrowserExtensionsAsync()).Select(x=>x.Id));
        var dir=Path.Combine(StoreRoot(profile),demoKey);
        Directory.CreateDirectory(dir);
        var bytes=await DownloadPackage(demoKey);
        StorePackage.Extract(bytes,demoKey,dir);
        var file=Path.Combine(dir,"manifest.json");
        var info=json.Deserialize<Args>(File.ReadAllText(file));
        string actual=Convert.ToString(info["version"]);
        info["version"]="0.0.1";
        File.WriteAllText(file,json.Serialize(info));
        var old=await InstallAddon(profile,dir);
        string id=old.Id;
        File.WriteAllText(Marker(profile,id),demoKey);
        testUpgrade=true;
        await UpgradeAddon(profile,old);
        testUpgrade=false;
        var current=(await profile.GetBrowserExtensionsAsync()).Single(x=>x.Id==id);
        Check("Real package upgraded from simulated version",current.IsEnabled&&Convert.ToString(json.Deserialize<Args>(File.ReadAllText(file))["version"])==actual);
        Log("Installed "+actual);
        testUpgrade=true;
        await UpgradeAddon(profile,current);
        testUpgrade=false;
        Check("Current version unchanged",current.IsEnabled&&File.Exists(file)&&!Directory.GetDirectories(StoreRoot(profile),demoKey+".new-*").Any());
        var broken=dir+".fixture";
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken,"manifest.json"),"{}");
        bool rejected=false;
        try{await ReplaceAddon(profile,id,dir,broken,broken+".old");}catch(Exception){rejected=true;}
        Check("Rollback",rejected&&File.Exists(file)&&(await profile.GetBrowserExtensionsAsync()).Any(x=>x.Id==id&&x.IsEnabled)&&!Directory.Exists(broken+".old"));
        RemoveStoreFolder(broken);
        Check("Unsigned application rejected",!TrustedExecutable(System.Windows.Forms.Application.ExecutablePath));
        var marker=Marker(profile,id);
        await ClearGlassProfile();
        File.WriteAllText(Path.Combine(DeviceRoot,"installed-id.txt"),id);
        Check("Managed store deleted",!Directory.Exists(dir)&&!File.Exists(marker));
        Log("Reset done");
    }
    async Task CheckCleanProfile(bool welcome){
        Check("Fresh first run",welcome);
        await Eval("window.emptyStores=false;database.then(db=>{let tx=db.transaction(['history','favorites']);let a=tx.objectStore('favorites').count(),b=tx.objectStore('history').count();tx.oncomplete=()=>window.emptyStores=!a.result&&!b.result})");
        await Task.Delay(500);
        await AssertUI("Clean shell","window.emptyStores&&!localStorage.getItem('test.reset')&&!localStorage.getItem(backupKey)&&tabs.size===1&&active().home");
        using(var view=MakeView(false)){
            await InitializeView(view,await content);
            var c=view.CoreWebView2;
            var baseline=File.ReadAllLines(Path.Combine(DeviceRoot,"baseline.txt"));
            var installed=File.ReadAllText(Path.Combine(DeviceRoot,"installed-id.txt"));
            var remaining=await c.Profile.GetBrowserExtensionsAsync();
            foreach(var x in remaining)Log("Remaining "+x.Id+" "+x.Name);
            Check("Extensions cleared",!remaining.Any(x=>x.Id==installed||!baseline.Contains(x.Id)));
            Check("Cookies cleared",!(await c.CookieManager.GetCookiesAsync(testSite)).Any());
            Check("Permissions cleared",!(await c.Profile.GetNonDefaultPermissionSettingsAsync()).Any(x=>x.PermissionOrigin.StartsWith(testSite)));
            c.SetVirtualHostNameToFolderMapping("sample.invalid",DeviceRoot,CoreWebView2HostResourceAccessKind.Deny);
            c.Navigate(testSite+"/page.html");
            for(int i=0;i<50&&c.DocumentTitle!="Release";i++)await Task.Delay(150);
            Check("Site data cleared",c.DocumentTitle=="Release"&&await c.ExecuteScriptAsync("localStorage.getItem('marker')")=="null");
        }
        Log("Reopen done");
    }
}
#endif
