using System;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args = System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    bool changingExtensions;
    // Best-effort Chromium WebRTC IP policy. WebView2 flags can be ignored
    // or change in later runtimes; this is not a proxy, VPN or leak guarantee.
    const string PrivacyArguments="--force-webrtc-ip-handling-policy=default_public_interface_only";
    async Task<CoreWebView2Environment> WebEnvironment(string data){
        string path=Path.Combine(data,"Web");
        try {
            var opt=new CoreWebView2EnvironmentOptions(PrivacyArguments);
            opt.AreBrowserExtensionsEnabled=true;
            opt.EnableTrackingPrevention=true;
            return await CoreWebView2Environment.CreateAsync(null,path,opt);
        } catch(Exception ex){Debug.WriteLine(ex.GetType().Name);}
        // Restore compatibility with older runtimes without enabling extra
        // extensions. Never retry by silently dropping the privacy arguments.
        return await CoreWebView2Environment.CreateAsync(null,path,new CoreWebView2EnvironmentOptions(PrivacyArguments));
    }
    static string Marker(CoreWebView2Profile profile,string id){
        return Path.Combine(profile.ProfilePath,"GlassExtensions",id+".installed");
    }
    static async Task<CoreWebView2BrowserExtension> InstallAddon(CoreWebView2Profile profile,string dir){
        Directory.CreateDirectory(Path.Combine(profile.ProfilePath,"GlassExtensions"));
        var addon=await profile.AddBrowserExtensionAsync(dir);
        Exception error=null;
        try { File.WriteAllText(Marker(profile,addon.Id),""); }
        catch(Exception ex){error=ex;}
        if(error!=null){await addon.RemoveAsync();throw error;}
        return addon;
    }
    async void Extensions(string cmd,Args args){
        if(incognito||changingExtensions||storeBusy&&cmd!="extList")return;
        changingExtensions=true;
        using(var view=new WebView2()){
            try {
                view.Visible=false;
                Controls.Add(view);
                await InitializeView(view,await content);
                var profile=view.CoreWebView2.Profile;
                if(cmd=="extAdd"){
                    using(var choose=new OpenFileDialog{Title="Выберите manifest.json доверенного расширения",Filter="Расширение|manifest.json"}){
                        if(choose.ShowDialog(this)==DialogResult.OK && Path.GetFileName(choose.FileName)=="manifest.json"){
                            var dir=Path.GetDirectoryName(choose.FileName);
                            if(MessageBox.Show(this,"Расширение может читать и менять данные сайтов, включая чаты. Устанавливайте только из доверенной папки. Не перемещайте её после установки.\n\n"+dir+"\n\nДобавить расширение?", "GLASS", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                                {var added=await InstallAddon(profile,dir);File.WriteAllText(Marker(profile,added.Id),dir);}
                        }
                    }
                } else if(cmd=="extEnable"||cmd=="extRemove"||cmd=="extUpdate"){
                    var item=(await profile.GetBrowserExtensionsAsync()).FirstOrDefault(x=>x.Id==(string)args["id"]);
                    if(item!=null&&File.Exists(Marker(profile,item.Id))){
                        if(cmd=="extUpdate")await UpgradeAddon(profile,item);
                        else if(cmd=="extRemove"){
                            string file=Marker(profile,item.Id),storeId=File.ReadAllText(file);
                            await item.RemoveAsync();File.Delete(file);installedStoreIds.Remove(storeId);foreach(var page in pages.Values)UpdateStoreOffer(page);
                            if(System.Text.RegularExpressions.Regex.IsMatch(storeId,@"^[a-p]{32}\z"))
                                RemoveStoreFolder(Path.Combine(StoreRoot(profile),storeId));
                        }
                        else await item.EnableAsync((bool)args["enabled"]);
                    }
                }
                var list=await profile.GetBrowserExtensionsAsync();
                Send("addons",new {items=list.Where(x=>File.Exists(Marker(profile,x.Id))).Select(x=>AddonMeta(profile,x)).ToArray()});
            } catch(Exception ex){
                System.Diagnostics.Debug.WriteLine(ex);
                if(!IsDisposed)Send("addons",new {error="Не удалось выполнить действие. Проверьте папку расширения, обновите WebView2 и закройте другие версии Glass."});
            } finally {changingExtensions=false;}
        }
    }
    static string InspectSetup(string path){
        var info=FileVersionInfo.GetVersionInfo(path);
        if(info.FileDescription!="GLASS — Установка")throw new InvalidDataException();
        var version=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
        var current=typeof(Glass).Assembly.GetName().Version;
        return Path.GetFileName(path)+" · "+version.ToString()+
            (version>current?" · Доступна более новая версия":version==current?" · Версии совпадают":" · Версия старее текущей");
    }
    void InspectUpdate(){
        if(incognito)return;
        using(var pick=new OpenFileDialog{Title="Выберите установщик GLASS",Filter="Установщик GLASS|*.exe"}){
            if(pick.ShowDialog(this)!=DialogResult.OK)return;
            try {Send("setupInfo",new {text=InspectSetup(pick.FileName)});}
            catch {Send("setupInfo",new {text="Файл не распознан как установщик GLASS."});}
        }
    }
}
