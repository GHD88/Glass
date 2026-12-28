using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    static bool Risky(string name){
        if(name==null)return false;
        // Executable and script associations, shortcuts/control files,
        // macro-capable documents, mountable images, and deceptive names.
        // Keep this check even on volumes without Zone.Identifier support.
        if(name.Any(x=>Char.IsControl(x)||x>='\u202a'&&x<='\u202e'||x>='\u2066'&&x<='\u2069'||x>='\u200b'&&x<='\u200f'))return true;
        string ext;
        try{ext=Path.GetExtension(name.TrimEnd(' ','.')).ToLowerInvariant();}
        catch(ArgumentException){return true;}
        return ("|.exe|.com|.scr|.dll|.msi|.msp|.msix|.msixbundle|.appx|.appxbundle|.msu|.application|.appref-ms|"+
            ".bat|.cmd|.ps1|.psm1|.psd1|.pssc|.psrc|.msh|.msh1|.msh2|.jar|.jnlp|.hta|.js|.jse|.vbs|.vbe|.wsf|.wsh|.wsc|.sct|"+
            ".lnk|.url|.website|.pif|.scf|.reg|.inf|.ins|.isp|.udl|.msc|.chm|.cpl|.ocx|.sys|.vxd|"+
            ".search-ms|.searchconnector-ms|.library-ms|.settingcontent-ms|.diagcab|"+
            ".iso|.img|.vhd|.vhdx|.vmdk|"+
            ".doc|.xls|.ppt|.dot|.xla|.xll|.pps|.pot|.docm|.dotm|.xlsm|.xlsb|.xltm|.xlam|.pptm|.potm|.ppsm|.ppam|"+
            ".svg|.svgz|.html|.htm|.shtml|.xhtml|.xht|.mht|.mhtml|").Contains("|"+ext+"|");
    }
    void DailyAttach(Page page,CoreWebView2 core,CoreWebView2Environment env){
        if(page.id<1)return;
        ArcAttach(page,core,env);
        BumperAttach(page,core,env);
        core.ContextMenuRequested+=(s,e)=>{
            if(!IsWeb(core.Source)||!ModeActive||!page.view.Visible)return;
            var url=core.Source;
            foreach(var pair in new Dictionary<string,string>{{"pageFind","Поиск на странице"},{"translateNow","Перевести страницу"},{"access","Данные и разрешения сайта"},{"split","Открыть рядом"},{"bookmarkTab","Добавить в закладки"}}){
                var action=pair.Key;
                if(incognito&&action=="bookmarkTab")continue;
                var entry=env.CreateContextMenuItem(pair.Value,null,CoreWebView2ContextMenuItemKind.Command);
                entry.CustomItemSelected+=delegate{if(!page.view.IsDisposed&&ModeActive&&core.Source==url)Send("siteAction",new{action,tabId=page.id});};
                e.MenuItems.Add(entry);
            }
        };
        page.view.ZoomFactorChanged+=delegate{
            if(!page.view.IsDisposed&&page.view.Visible&&IsWeb(core.Source))
                Send("siteScale",new{tabId=page.id,uri=core.Source,scale=(int)Math.Round(page.view.ZoomFactor*100)});
        };
    }
    async void DetectLanguage(Page p){
        try{
            if(p.id<1||p.view.IsDisposed)return;
            var c=p.view.CoreWebView2;string uri=c.Source;
            var language=json.Deserialize<string>(await c.ExecuteScriptAsync("String(document.documentElement.lang||'').slice(0,12).toLowerCase()"));
            if(!p.view.IsDisposed&&c.Source==uri)Send("siteReady",new{tabId=p.id,uri,language});
        }catch(Exception){}
    }
    async void DailyCommand(string command,Page p,Args a){
        if(p==null||p.id<1||!p.loaded||p.view.IsDisposed)return;
        try{
            var c=p.view.CoreWebView2;
            if(!IsWeb(c.Source))return;
            var uri=c.Source;
            if(command=="findStop"){c.Find.Stop();return;}
            if(command=="findNext"){c.Find.FindNext();return;}
            if(command=="findPrev"){c.Find.FindPrevious();return;}
            if(command=="pageFind"){
                string term=Convert.ToString(a["term"]);
                if(String.IsNullOrEmpty(term)){c.Find.Stop();return;}
                var options=(await content).CreateFindOptions();
                options.FindTerm=term;options.SuppressDefaultFindDialog=true;
                options.ShouldHighlightAllMatches=true;
                await c.Find.StartAsync(options);
                return;
            }
            if(uri!=Convert.ToString(a["uri"]))return;
            if(command=="scale"){
                double zoom=Math.Max(25,Math.Min(500,Number(a,"scale")))/100.0;
                if(Math.Abs(p.view.ZoomFactor-zoom)>.001)p.view.ZoomFactor=zoom;
                return;
            }
            var origin=new Uri(uri).GetLeftPart(UriPartial.Authority);
            if(command=="clearOrigin"){
                await c.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin",json.Serialize(new{origin,storageTypes="cookies,local_storage,indexeddb,cache_storage,service_workers,file_systems,websql"}));
                Note("Данные сайта очищены. Обновите страницу.");
            }
            if(command=="clearGrants"||command=="clearOrigin"){
                var profile=c.Profile;
                foreach(var grant in await profile.GetNonDefaultPermissionSettingsAsync())
                    if(String.Equals(grant.PermissionOrigin.TrimEnd('/'),origin,StringComparison.OrdinalIgnoreCase))
                        await profile.SetPermissionStateAsync(grant.PermissionKind,grant.PermissionOrigin,CoreWebView2PermissionState.Default);
                if(command=="clearGrants")AccessCard(p,a);
            }
        }catch(Exception){Note("Не удалось выполнить действие. Проверьте страницу и версию WebView2.");}
    }
    bool resetting;
    async void ResetGlass(){
        if(resetting||incognito||Shell.Contains("?"))return;
        if(storeBusy||changingExtensions||checkingRelease){Note("Дождитесь окончания обновления.");return;}
        if(System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).Length>1||
           downloads.Values.Any(TransferBusy)){
            Note("Закройте остальные окна Glass и завершите загрузки.");return;
        }
        if(MessageBox.Show(Frame,"Будут удалены закладки, настройки, пароли, расширения, история и данные сайтов Glass. Скачанные файлы и внешние копии останутся. Закрыть Glass и очистить профиль?","Сброс Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{await ClearGlassProfile();}
        catch(Exception){MessageBox.Show(Frame,"Сброс выполнен не полностью. Перезапустите Glass и проверьте данные.");}
        Frame.Close();
    }
    async System.Threading.Tasks.Task ClearGlassProfile(){
            resetting=true;
            timer.Stop();
            foreach(var t in translations.Values)t.stop.Cancel();
            DisposeAlternate();
            await ui.CoreWebView2.ExecuteScriptAsync("restoring=true;window.removeEventListener('pagehide',saveSession);database.then(db=>db.close());");
            if(pendingSetup!=null){var path=pendingSetup;pendingSetup=null;File.Delete(path);}
            using(var view=new WebView2()){
                Controls.Add(view);view.Visible=false;
                await InitializeView(view,await content);
                var profile=view.CoreWebView2.Profile;
                foreach(var addon in await profile.GetBrowserExtensionsAsync()){
                    var file=Marker(profile,addon.Id);
                    if(!File.Exists(file))continue;
                    var sid=File.ReadAllText(file);
                    await addon.RemoveAsync();File.Delete(file);
                    if(System.Text.RegularExpressions.Regex.IsMatch(sid,@"^[a-p]{32}\z"))RemoveStoreFolder(Path.Combine(StoreRoot(profile),sid));
                }
                ClearSiteNotices();foreach(var x in pages.Values.ToArray())x.view.Dispose();
                pages.Clear();
                foreach(var grant in await profile.GetNonDefaultPermissionSettingsAsync())
                    await profile.SetPermissionStateAsync(grant.PermissionKind,grant.PermissionOrigin,CoreWebView2PermissionState.Default);
                await profile.ClearBrowsingDataAsync();
                ClearPersistentDownloadHistory();
                foreach(var k in new[]{"sync","releases","device","account"})File.Delete(Path.Combine(DeviceRoot,k+".location"));
                await ui.CoreWebView2.ExecuteScriptAsync("localStorage.clear();sessionStorage.clear();");
                await ui.CoreWebView2.Profile.ClearBrowsingDataAsync();
            }

    }
}
