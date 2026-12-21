#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task LaunchChecks(){
        Log("New "+await Eval("[modal,firstGlassRun,space().quick.length,space().groups.length,typeof glassLogin]"));
        await Eval("welcome()");
        await Task.Delay(500);await Snapshot("welcome",ui.CoreWebView2);
        await AssertUI("Empty profile","!space().quick.length&&!space().groups.length");
        await AssertUI("Short URL","compactUrl('https://www.example.org/page')==='www.example.org/page'");
        if(Environment.GetEnvironmentVariable("GLASS_ACCOUNT_ORIGIN")=="http://127.0.0.1:8461"){
            await Eval("$('createAccount').click();window.sampleName='qa'+Date.now();var [u,p]=$('accountForm').querySelectorAll('input');u.value=window.sampleName;p.value=crypto.randomUUID();$('accountForm').requestSubmit();dismiss()");
            for(int i=0;i<120&&await Eval("glassLogin==window.sampleName")!="true";i++)await Task.Delay(200);
            await AssertUI("Account login after closing dialog","glassLogin===window.sampleName");
            await Eval("profileMenu()");
            await AssertUI("Profile menu account","$('profileButton').title.includes(window.sampleName)&&modal==='profileMenu'");
            await Eval("accountPanel()");
            Log("Account "+await Eval("[glassLogin==window.sampleName,$('accountStatus')?.innerText]"));
            if(await Eval("!!$('vault')")=="true"){
                for(int i=0;i<90&&await Eval("$('cloudState')?.textContent.startsWith('Синхронизировано')")!="true";i++)await Task.Delay(200);
                Log("Sync "+await Eval("$('cloudState')?.textContent"));
                for(int i=0;i<60&&await Eval("!!$('newCredential')")!="true";i++)await Task.Delay(150);
                await AssertUI("Automatic vault visible","!!$('newCredential')&&!$('syncVisits')&&!$('syncLogins')");
                Check("Windows protected account saved",File.Exists(AccountPath));
                await Snapshot("vault",ui.CoreWebView2);
                await Eval("glassCloud.stop()");
            }
        }
        await Eval("dismiss()");
        using(var view=MakeView(false)){
            await InitializeView(view,await content);
            if(accountToken!=null){
                var testDir=Path.Combine(Root,"testing","loginFixture");
                Directory.CreateDirectory(testDir);
                File.WriteAllText(Path.Combine(testDir,"index.html"),"<title>Form ready</title><form><input type=email id=u><input type=password id=p></form>");
                var core=view.CoreWebView2;
                core.SetVirtualHostNameToFolderMapping("login.invalid",testDir,Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Deny);
                core.Navigate("https://login.invalid/index.html");
                for(int i=0;i<50&&core.DocumentTitle!="Form ready";i++)await Task.Delay(100);
                var input=new System.Collections.Generic.Dictionary<string,object>{{"origin","https://different.invalid"},{"login","demo@example.invalid"},{"secret","fixture-only"}};
                var mock=new Page{view=view,loaded=true};
                FillSavedLogin(mock,input);await Task.Delay(200);
                Check("Other origin blocked",await core.ExecuteScriptAsync("p.value===''")== "true");
                input["origin"]="https://login.invalid";
                FillSavedLogin(mock,input);await Task.Delay(350);
                Check("Exact origin fill",await core.ExecuteScriptAsync("u.value==='demo@example.invalid'&&p.value==='fixture-only'")=="true");
            }
            string dir=Path.Combine(Root,"testing","extensionFixture");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"manifest.json"),"{\"manifest_version\":3,\"name\":\"Glass test\",\"version\":\"1.0\",\"action\":{\"default_popup\":\"view.html\"}}");
            File.WriteAllText(Path.Combine(dir,"view.html"),"<title>Launch success</title><p>Glass test</p>");
            var profile=view.CoreWebView2.Profile;
            var ext=await InstallAddon(profile,dir);
            File.WriteAllText(Marker(profile,ext.Id),dir);
            LaunchAddon(ext.Id);
            await Task.Delay(1300);
            if(addonWindow!=null&&!addonWindow.IsDisposed){
                var web=(Microsoft.Web.WebView2.WinForms.WebView2)addonWindow.Controls[0];
                Log("Popup "+web.CoreWebView2.DocumentTitle);
                addonWindow.Close();
            }else Log("Popup failed");
            await ext.RemoveAsync();
        }
        try{
            var pkg=await DownloadPackage("aapbdbdomjkkjkaonfhkkikfgjllcleb");
            StorePackage.Extract(pkg,"aapbdbdomjkkjkaonfhkkikfgjllcleb",Path.Combine(Root,"testing","storeProbe"));
            Log("Store download verified");
        }catch(Exception e){Log(e.Message);}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--store-live")>=0){
            using(var control=MakeView(false)){
                await InitializeView(control,await content);
                var profile=control.CoreWebView2.Profile;
                foreach(string key in new[]{"mmioliijnhnoblpgimnlajmefafdfilb","aapbdbdomjkkjkaonfhkkikfgjllcleb"}){
                    try{
                        var dir=Path.Combine(StoreRoot(profile),key);
                        Directory.CreateDirectory(dir);
                        StorePackage.Extract(await DownloadPackage(key),key,dir);
                        var addon=await InstallAddon(profile,dir);
                        try{
                            File.WriteAllText(Marker(profile,addon.Id),key);
                            Log("Installed "+addon.Name);
                            await addon.EnableAsync(false);await addon.EnableAsync(true);
                            LaunchAddon(addon.Id);
                            await Task.Delay(3200);
                            if(addonWindow!=null&&!addonWindow.IsDisposed){
                                var popup=((Microsoft.Web.WebView2.WinForms.WebView2)addonWindow.Controls[0]).CoreWebView2;
                                Log("Popup "+await popup.ExecuteScriptAsync("JSON.stringify({ready:document.readyState,text:document.body.innerText.slice(0,120),tabs:typeof chrome.tabs,tabCapture:typeof chrome.tabCapture?.capture,streamId:typeof chrome.tabCapture?.getMediaStreamId})"));
                                Log("Window "+await popup.ExecuteScriptAsync("[innerWidth,innerHeight,document.documentElement.scrollWidth,document.documentElement.scrollHeight]"));
                                await Snapshot(key,popup);addonWindow.Close();
                            }else Log("Popup unavailable");
                        }catch(Exception e){Log(e.Message);}
                        await addon.RemoveAsync();
                    }catch(Exception e){Log(key+" "+e.ToString());}
                }
            }
        }
        Log("Launch done");
    }
}
#endif
