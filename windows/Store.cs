using System;
using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    static readonly Regex storePage=new Regex(@"^https://chromewebstore\.google\.com/detail/(?:[^/?#]+/)?([a-p]{32})/?(?:[?#]|$)",RegexOptions.CultureInvariant);
    static bool TrustedPackageUrl(Uri u){
        return u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&
            (u.Host=="clients2.google.com"||u.Host.EndsWith(".googleusercontent.com",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".gvt1.com",StringComparison.OrdinalIgnoreCase));
    }
    static byte[] SystemDownload(Uri url){
        // Use the Windows HTTP client independently of .NET Framework proxy discovery.
        string tool=Path.Combine(Environment.SystemDirectory,"curl.exe");
        string file=Path.GetTempFileName();
        try{
            for(int i=0;i<5;i++){
                if(!TrustedPackageUrl(url)||url.AbsoluteUri.Contains("\""))throw new InvalidDataException();
                var psi=new ProcessStartInfo(tool,"-q -g -s -f --connect-timeout 15 --speed-limit 1024 --speed-time 45 --max-time 180 --max-filesize "+StorePackage.Limit+
                    " -o \""+file+"\" -w \"%{http_code} %{redirect_url}\" --url \""+url.AbsoluteUri+"\""){
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,WorkingDirectory=Environment.SystemDirectory};
                using(var p=Process.Start(psi)){
                    string status=p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit();
                    if(p.ExitCode!=0)throw new IOException("Windows HTTP client failed.");
                    if(status.StartsWith("3")&&status.Length>4){url=new Uri(url,status.Substring(4));continue;}
                    var size=new FileInfo(file).Length;
                    if(status=="200"&&size>12&&size<=StorePackage.Limit)return File.ReadAllBytes(file);
                    throw new IOException();
                }
            }
            throw new InvalidDataException();
        }finally{File.Delete(file);}
    }
    static async Task<byte[]> DownloadPackage(string id){
        if(!Regex.IsMatch(id,"^[a-p]{32}$"))throw new InvalidDataException();
        using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
            client.Timeout=TimeSpan.FromSeconds(180);
            client.MaxResponseContentBufferSize=StorePackage.Limit;
            var url=new Uri("https://clients2.google.com/service/update2/crx?response=redirect&prodversion=145.0.0.0&os=win&arch=x64&prod=chrome&acceptformat=crx3&x=id%3D"+id+"%26uc");
            for(int attempt=0;attempt<2;attempt++){
                try{return await Task.Run(()=>SystemDownload(url));}
                catch(IOException err){Debug.WriteLine(err);}
                catch(Exception err){Debug.WriteLine(err);break;}
                if(attempt==0)await Task.Delay(750);
            }
            for(int i=0;i<5;i++){
                if(!TrustedPackageUrl(url))throw new InvalidDataException();
                using(var reply=await client.GetAsync(url)){
                    if((int)reply.StatusCode>=300&&(int)reply.StatusCode<400&&reply.Headers.Location!=null){
                        url=new Uri(url,reply.Headers.Location);continue;
                    }
                    if((int)reply.StatusCode==204)throw new HttpRequestException("No compatible package");
                    reply.EnsureSuccessStatusCode();
                    var bytes=await reply.Content.ReadAsByteArrayAsync();
                    if(bytes.Length<=12||bytes.Length>StorePackage.Limit)throw new InvalidDataException("Invalid package size");
                    return bytes;
                }
            }
        }
        throw new InvalidDataException();
    }
    static string StoreRoot(CoreWebView2Profile profile){return Path.Combine(profile.ProfilePath,"GlassExtensions","Store");}
    bool storeBusy;
    string StoreKey(CoreWebView2Profile profile,string id){
        var file=Marker(profile,id);
        var key=File.Exists(file)?File.ReadAllText(file):"";
        return Regex.IsMatch(key,@"^[a-p]{32}\z")?key:"";
    }
    static Version PackageVersion(Args info){
        var parts=Convert.ToString(info["version"]).Split('.');
        return new Version(String.Join(".",parts)+new[]{"",".0.0.0",".0.0",".0",""}[parts.Length]);
    }
    string StorePermissions(Args info){
        var access=new StringBuilder();
        foreach(string k in new[]{"permissions","host_permissions","optional_permissions","optional_host_permissions"})
            if(info.ContainsKey(k)){
                string label=k.StartsWith("optional_")?"По запросу":"При установке";
                access.AppendLine(label+(k.EndsWith("host_permissions")?" · сайты":" · функции"));
                access.AppendLine(json.Serialize(info[k]));
            }
        if(info.ContainsKey("content_scripts"))foreach(Args script in (System.Collections.IEnumerable)info["content_scripts"])
            if(script.ContainsKey("matches"))access.AppendLine("Сценарии на сайтах · "+json.Serialize(script["matches"]));
        return access.ToString().Trim();
    }
    object AddonMeta(CoreWebView2Profile profile,CoreWebView2BrowserExtension x){
        string key=StoreKey(profile,x.Id),version="",rights="";
        if(key!="")try{
            var info=json.Deserialize<Args>(File.ReadAllText(Path.Combine(StoreRoot(profile),key,"manifest.json")));
            version=Convert.ToString(info["version"]);rights=StorePermissions(info);
        }catch(Exception){rights="Манифест недоступен";}
        return new{id=x.Id,name=x.Name,enabled=x.IsEnabled,store=key,version,rights};
    }
    async Task UpgradeAddon(CoreWebView2Profile profile,CoreWebView2BrowserExtension current){
        var key=StoreKey(profile,current.Id);
        if(key=="")return;
        if(!current.IsEnabled){Note("Сначала включите расширение для обновления.");return;}
        string dir=Path.Combine(StoreRoot(profile),key),stage=dir+".new-"+Guid.NewGuid().ToString("N"),prior=stage+".old";
        var old=json.Deserialize<Args>(File.ReadAllText(Path.Combine(dir,"manifest.json")));
        try{
            Note("Проверяю обновление · "+current.Name);
            var bytes=await DownloadPackage(key);
            Directory.CreateDirectory(stage);
            await Task.Run(()=>StorePackage.Extract(bytes,key,stage));
            var info=json.Deserialize<Args>(File.ReadAllText(Path.Combine(stage,"manifest.json")));
            if(Number(info,"manifest_version")!=3)throw new InvalidDataException();
            if(PackageVersion(info)<=PackageVersion(old)){Note("Установлена последняя версия · "+current.Name);return;}
            var rights=StorePermissions(info);
            if(rights.Length>1100||!ModeActive){Note("Не удалось показать разрешения. Обновление отменено.");return;}
#if TEST
            if(!testUpgrade)
#endif
            if(MessageBox.Show(Frame,current.Name+" · "+old["version"]+" → "+info["version"]+"\n\nРазрешения новой версии\n"+(rights==""?"Не указаны":rights)+"\n\nОбновить расширение?","Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(!ModeActive||!current.IsEnabled||StoreKey(profile,current.Id)!=key||File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))return;
            await ReplaceAddon(profile,current.Id,dir,stage,prior);
            Note("Расширение обновлено");
        }finally{RemoveStoreFolder(stage);}
    }
    static async Task ReplaceAddon(CoreWebView2Profile profile,string expected,string dir,string stage,string prior){
            Exception failure=null;
            Directory.Move(dir,prior);
            try{
                Directory.Move(stage,dir);
                var next=await profile.AddBrowserExtensionAsync(dir);
                if(next.Id!=expected){await next.RemoveAsync();throw new InvalidDataException();}
            }catch(Exception error){
                failure=error;
                if(Directory.Exists(dir))Directory.Move(dir,stage);
                Directory.Move(prior,dir);
            }
            if(failure!=null){
                await profile.AddBrowserExtensionAsync(dir);
                throw failure;
            }
            RemoveStoreFolder(prior);
    }
    bool ConfirmStoreInstall(Args info,string id){
        string name=info.ContainsKey("name")?Convert.ToString(info["name"]):"Расширение";
        if(name.Length>160)name=name.Substring(0,160);
        string rights=StorePermissions(info);
        if(rights.Length>48000){Note("Список разрешений слишком большой. Установка отменена.");return false;}
#if TEST
        if(testStoreReview.HasValue){Log("Store permission review "+id+" "+rights.Length);return testStoreReview.Value;}
#endif
        using(var form=new Form{Text="Glass — установка расширения",StartPosition=FormStartPosition.CenterParent,
            ClientSize=new System.Drawing.Size(490,390),MinimumSize=new System.Drawing.Size(380,290),MaximizeBox=false,MinimizeBox=false,
            ShowInTaskbar=false,BackColor=System.Drawing.Color.FromArgb(32,23,48),ForeColor=System.Drawing.Color.White,Font=new System.Drawing.Font("Segoe UI",10)}){
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=4};
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label{Text=name+" · "+Convert.ToString(info["version"]),AutoSize=true,MaximumSize=new System.Drawing.Size(430,0),Font=new System.Drawing.Font("Segoe UI",12,System.Drawing.FontStyle.Bold)},0,0);
            layout.Controls.Add(new Label{Text="Пакет проверен. Проверьте разрешения перед установкой в Glass.",AutoSize=true,MaximumSize=new System.Drawing.Size(430,0),Margin=new Padding(0,8,0,8)},0,1);
            layout.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,WordWrap=true,Dock=DockStyle.Fill,
                BackColor=System.Drawing.Color.FromArgb(48,35,68),ForeColor=System.Drawing.Color.White,BorderStyle=BorderStyle.FixedSingle,
                Text=rights==""?"Дополнительные разрешения не указаны.":rights.Replace("\n",Environment.NewLine)},0,2);
            var actions=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,8,0,0)};
            var cancel=new Button{Text="Отмена",DialogResult=DialogResult.No,AutoSize=true,FlatStyle=FlatStyle.Flat};
            var install=new Button{Text="Установить",DialogResult=DialogResult.Yes,AutoSize=true,FlatStyle=FlatStyle.Flat,BackColor=System.Drawing.Color.FromArgb(95,49,207)};
            actions.Controls.Add(install);actions.Controls.Add(cancel);layout.Controls.Add(actions,0,3);form.Controls.Add(layout);
            form.CancelButton=cancel;form.Shown+=(s,e)=>cancel.Focus();
            return form.ShowDialog(Frame)==DialogResult.Yes;
        }
    }
#if TEST
    bool? testStoreReview;
#endif

    async void StoreInstall(Page site){
        if(incognito||storeBusy||changingExtensions||site==null||!site.loaded||!site.view.Visible||!ModeActive)return;
        var core=site.view.CoreWebView2;
        var match=storePage.Match(core.Source);if(!match.Success)return;
        string id=match.Groups[1].Value,dir=null;
        bool owned=false;
        storeBusy=true;
        UpdateStoreOffer(site);
        Send("storeBusy",new{busy=true,stage="Загрузка…"});
        try{
            var profile=core.Profile;
            dir=Path.Combine(StoreRoot(profile),id);
            if(Directory.Exists(dir)){
                var list=await profile.GetBrowserExtensionsAsync();
                foreach(var item in list)if(StoreKey(profile,item.Id)==id){dir=null;Note("Расширение уже добавлено.");return;}
                Directory.Move(dir,dir+".previous-"+Guid.NewGuid().ToString("N"));
            }
            var bytes=await DownloadPackage(id);
            if(site.view.IsDisposed||!site.view.Visible||!ModeActive||storePage.Match(core.Source).Groups[1].Value!=id)return;
            Send("storeBusy",new{busy=true,stage="Проверка…"});
            if(Directory.Exists(dir)){dir=null;return;}
            Directory.CreateDirectory(dir);owned=true;
            await Task.Run(()=>StorePackage.Extract(bytes,id,dir));
            string manifest=File.ReadAllText(Path.Combine(dir,"manifest.json"),Encoding.UTF8);
            var info=json.Deserialize<Args>(manifest);
            if(Number(info,"manifest_version")!=3){Note("Эта сборка поддерживает установку из магазина для Manifest V3.");return;}
            if(site.view.IsDisposed||!site.view.Visible||!ModeActive||storePage.Match(core.Source).Groups[1].Value!=id)return;
            Send("storeBusy",new{busy=true,stage="Установка…"});
            if(!ConfirmStoreInstall(info,id))return;
            if(site.view.IsDisposed||!site.view.Visible||!ModeActive||storePage.Match(core.Source).Groups[1].Value!=id)return;
            var installed=await InstallAddon(profile,dir);
            dir=null;
            File.WriteAllText(Marker(profile,installed.Id),id);
            installedStoreIds.Add(id);
            Note("Расширение добавлено · "+installed.Name);
            Extensions("extList",new Args());
        }catch(Exception ex){
            System.Diagnostics.Debug.WriteLine(ex);
#if TEST
            Log("Store error "+ex.GetType().Name+": "+ex.Message);
#endif
            Note(ex is HttpRequestException||ex is TaskCanceledException?"Не удалось скачать пакет из магазина. Проверьте сеть и повторите.":"Установка остановлена. Проверьте совместимость расширения и версию WebView2.");
        }finally{
            if(owned&&dir!=null)RemoveStoreFolder(dir);
            storeBusy=false;
            if(!site.view.IsDisposed)UpdateStoreOffer(site);
            Send("storeBusy",new{busy=false});
        }
    }
    static void RemoveStoreFolder(string path){
        try{if(Directory.Exists(path)&&!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))Directory.Delete(path,true);}
        catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
    }
}
