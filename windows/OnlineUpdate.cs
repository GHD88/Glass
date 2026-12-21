using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    const string UpdateReleaseRoot="https://github.com/GHD88/Glass/releases/";
    const long MaxUpdateBytes=256L*1024*1024;
    sealed class OnlineManifest {
        public Version Version;
        public string Hash;
        public long Bytes;
    }
    OnlineManifest pendingOnlineManifest;
    string pendingOnlineSetup;
    bool onlineUpdateBusy;
    string onlineUpdateStatus="Проверьте наличие новой версии.";

    static OnlineManifest ReadUpdateManifest(Args data){
        string versionText=Convert.ToString(data["version"]),hash=Convert.ToString(data["sha256"]);
        long bytes=Convert.ToInt64(data["bytes"],CultureInfo.InvariantCulture);
        Version version;
        if(!Version.TryParse(versionText,out version)||version.Revision<0||version.ToString()!=versionText||
           !Regex.IsMatch(hash,"^[a-f0-9]{64}$")||bytes<=0||bytes>MaxUpdateBytes)throw new InvalidDataException("Сведения об обновлении повреждены.");
        var message=Encoding.ASCII.GetBytes("Glass update v1\n"+versionText+"\n"+hash+"\n"+bytes.ToString(CultureInfo.InvariantCulture)+"\n");
        using(var rsa=new RSACryptoServiceProvider()){
            rsa.PersistKeyInCsp=false;
            rsa.FromXmlString(UpdatePublicKey);
            if(!rsa.VerifyData(message,"SHA256",Convert.FromBase64String(Convert.ToString(data["signature"]))))
                throw new InvalidDataException("Подпись обновления не прошла проверку.");
        }
        return new OnlineManifest{Version=version,Hash=hash,Bytes=bytes};
    }
    static bool IsUpdateUrl(Uri uri){
        return uri!=null&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&
            (uri.Host=="github.com"||uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
    }
    static async Task<HttpResponseMessage> GetUpdateFile(HttpClient client,string url,CancellationToken cancel){
        var uri=new Uri(url);
        for(int i=0;i<5;i++){
            if(!IsUpdateUrl(uri))throw new InvalidDataException("Неизвестный адрес обновления.");
            var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel);
            if((int)response.StatusCode>=300&&(int)response.StatusCode<400){
                var location=response.Headers.Location;
                response.Dispose();
                if(location==null)throw new InvalidDataException("Отсутствует адрес загрузки.");
                uri=new Uri(uri,location);continue;
            }
            return response;
        }
        throw new InvalidDataException("Слишком много перенаправлений.");
    }
    static bool VerifyUpdate(FileStream input,OnlineManifest manifest,string file){
        if(input.Length!=manifest.Bytes||SetupVersion(file)!=manifest.Version)return false;
        using(var sha=SHA256.Create()){
            input.Position=0;
            string hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            return String.Equals(hash,manifest.Hash,StringComparison.Ordinal);
        }
    }
    static bool IsInstalledForUpdate(){
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassBeta")){
            string path=key==null?null:key.GetValue("InstallLocation") as string;
            return !String.IsNullOrEmpty(path)&&String.Equals(Path.GetFullPath(path).TrimEnd('\\'),Root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
                &&File.Exists(Path.Combine(Root,"Uninstall.exe"));
        }
    }
    static bool OtherGlassWindows(){
        int current=Process.GetCurrentProcess().Id;
        foreach(var process in Process.GetProcessesByName("Glass"))using(process){
            if(process.Id==current)continue;
            try{
                if(!process.HasExited&&String.Equals(process.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return true;
            }catch(System.ComponentModel.Win32Exception){return true;}
            catch(InvalidOperationException){}
        }
        return false;
    }
    void ReportOnlineUpdate(string status,bool busy){
        onlineUpdateStatus=status;
        Send("onlineUpdateState",new{status,busy,version=typeof(Glass).Assembly.GetName().Version.ToString()});
    }
    async void CheckOnlineUpdate(){
        if(incognito||!ModeActive||IsDisposed)return;
        if(onlineUpdateBusy){ReportOnlineUpdate(onlineUpdateStatus,true);return;}
        if(pendingOnlineSetup!=null){
            if(OtherGlassWindows()){ReportOnlineUpdate("Закройте остальные окна Glass и нажмите «Обновить».",false);return;}
            Close();return;
        }
        onlineUpdateBusy=true;
        ReportOnlineUpdate("Проверяем обновления…",true);
        string staged=null;
        Form popup=null;
        try{
            using(var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Glass-Updater/1.0");
                OnlineManifest manifest;
                using(var reply=await GetUpdateFile(client,UpdateReleaseRoot+"latest/download/glass-update.json",cancel.Token)){
                    if(reply.StatusCode==HttpStatusCode.NotFound){ReportOnlineUpdate("Новых обновлений пока нет.",false);return;}
                    reply.EnsureSuccessStatusCode();
                    if(reply.Content.Headers.ContentLength>16384)throw new InvalidDataException("Файл обновления слишком большой.");
                    using(var source=await reply.Content.ReadAsStreamAsync())
                    using(var memory=new MemoryStream()){
                        byte[] buffer=new byte[4096];int read;
                        while((read=await source.ReadAsync(buffer,0,buffer.Length,cancel.Token))>0){
                            if(memory.Length+read>16384)throw new InvalidDataException();
                            memory.Write(buffer,0,read);
                        }
                        manifest=ReadUpdateManifest(json.Deserialize<Args>(Encoding.UTF8.GetString(memory.ToArray())));
                    }
                }
                if(manifest.Version<=typeof(Glass).Assembly.GetName().Version){ReportOnlineUpdate("Установлена актуальная версия Glass.",false);return;}
                if(IsDisposed||resetting)return;
                if(!IsInstalledForUpdate()){
                    ReportOnlineUpdate("Доступна версия "+manifest.Version+". Откройте страницу загрузки Glass для установки.",false);
                    return;
                }
                popup=new Form{Text="Обновление Glass",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
                    ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(424,164),BackColor=Color.FromArgb(25,18,42),ForeColor=Color.White,
                    Font=new Font("Segoe UI",10)};
                var heading=new Label{Text="Glass "+manifest.Version+" · обновление",Left=20,Top=16,Width=384,Height=28,Font=new Font("Segoe UI",13,FontStyle.Bold)};
                var status=new Label{Text="Загрузка установщика…",Left=20,Top=53,Width=384,Height=26};
                var meter=new ProgressBar{Left=20,Top=82,Width=384,Height=16,Minimum=0,Maximum=100};
                var stop=new Button{Text="Отмена",Left=310,Top=113,Width=94,Height=32,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(61,40,103)};
                stop.Click+=delegate{cancel.Cancel();stop.Enabled=false;};
                popup.FormClosing+=delegate(object s,FormClosingEventArgs e){if(!IsDisposed&&onlineUpdateBusy){cancel.Cancel();e.Cancel=true;}};
                popup.Controls.AddRange(new Control[]{heading,status,meter,stop});
                popup.Show(Frame);
                Directory.CreateDirectory(DeviceRoot);
                staged=Path.Combine(DeviceRoot,"GlassUpdate-"+Guid.NewGuid().ToString("N")+".exe");
                using(var reply=await GetUpdateFile(client,UpdateReleaseRoot+"download/v"+manifest.Version+"/Glass-1.0-Setup-x64.exe",cancel.Token)){
                    reply.EnsureSuccessStatusCode();
                    if(reply.Content.Headers.ContentLength.HasValue&&reply.Content.Headers.ContentLength.Value!=manifest.Bytes)throw new InvalidDataException();
                    using(var source=await reply.Content.ReadAsStreamAsync())
                    using(var target=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                        byte[] buffer=new byte[65536];long total=0;int last=-1,read;
                        while((read=await source.ReadAsync(buffer,0,buffer.Length,cancel.Token))>0){
                            total+=read;if(total>manifest.Bytes)throw new InvalidDataException();
                            await target.WriteAsync(buffer,0,read,cancel.Token);
                            int percent=(int)(total*100/manifest.Bytes);
                            if(percent!=last){meter.Value=percent;status.Text="Загрузка · "+percent+"%";last=percent;}
                        }
                        if(total!=manifest.Bytes)throw new InvalidDataException("Загрузка прервана.");
                    }
                }
                status.Text="Проверяем подпись и целостность…";stop.Enabled=false;
                bool verified=await Task.Run(()=>{
                    using(var input=File.OpenRead(staged))return VerifyUpdate(input,manifest,staged);
                });
                if(!verified)throw new InvalidDataException("Контрольная сумма установщика не совпадает.");
                if(IsDisposed||resetting||cancel.IsCancellationRequested)return;
                pendingOnlineSetup=staged;pendingOnlineManifest=manifest;
                if(pendingSetup!=null){
                    var superseded=pendingSetup;pendingSetup=null;
                    try{File.Delete(superseded);}catch(IOException){}
                }
                if(OtherGlassWindows()){
                    ReportOnlineUpdate("Обновление готово. Закройте остальные окна Glass и нажмите «Обновить».",false);
                    return;
                }
                status.Text="Обновление проверено. Перезапускаем Glass…";
                ReportOnlineUpdate("Обновление готово к установке.",false);
                await Task.Delay(350);
                if(!IsDisposed){onlineUpdateBusy=false;popup.Dispose();popup=null;Close();}
            }
        }catch(OperationCanceledException){if(!IsDisposed)ReportOnlineUpdate("Обновление отменено или соединение прервано.",false);}
        catch(Exception ex){
            if(!IsDisposed)ReportOnlineUpdate(ex is InvalidDataException?ex.Message:"Не удалось проверить обновление. Попробуйте позже.",false);
        }finally{
            onlineUpdateBusy=false;
            if(popup!=null)popup.Dispose();
            if(staged!=null&&staged!=pendingOnlineSetup)try{File.Delete(staged);}catch(IOException){}
        }
    }
    bool LaunchOnlinePending(){
        if(pendingOnlineSetup==null||pendingOnlineManifest==null||resetting)return false;
        try{
            if(OtherGlassWindows())return true;
            using(var input=new FileStream(pendingOnlineSetup,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!VerifyUpdate(input,pendingOnlineManifest,pendingOnlineSetup))throw new InvalidDataException();
                Process.Start(new ProcessStartInfo(pendingOnlineSetup,"--auto-update "+Process.GetCurrentProcess().Id){UseShellExecute=false,WorkingDirectory=DeviceRoot});
            }
        }catch(Exception){MessageBox.Show("Не удалось запустить обновление Glass. Скачайте установщик с официального сайта.");}
        return true;
    }
}
