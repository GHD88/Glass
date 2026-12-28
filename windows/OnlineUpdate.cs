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
    const string OfficialUpdateOrigin="https://glass-browser.host67.com";
    const string MirrorManifestPath="/glass-update.json", MirrorInstallerPath="/Glass-1.0-Setup-x64.exe";
    const long MaxUpdateBytes=256L*1024*1024;
    static readonly TimeSpan InstallerIdleBudget=TimeSpan.FromSeconds(60);
    static readonly TimeSpan InstallerOverallBudget=TimeSpan.FromMinutes(20);
    static HttpClient NewUpdateClient(bool download){
        var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false});
        client.Timeout=download?Timeout.InfiniteTimeSpan:TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Glass-Updater/1.0");
        return client;
    }
    // Some .NET Framework HTTP streams ignore cancellation tokens during ReadAsync.
    // Race cancellation against the read; the caller owns/disposes the response once we unwind.
    static async Task<int> ReadWithCancel(Stream source,byte[] buffer,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var read=source.ReadAsync(buffer,0,buffer.Length,cancel);
        var interrupted=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using(cancel.Register(()=>interrupted.TrySetResult(true))){
            if(await Task.WhenAny(read,interrupted.Task)!=read){
                ObserveLateUpdateRead(read);
                cancel.ThrowIfCancellationRequested();
            }
            int count=await read;
            cancel.ThrowIfCancellationRequested();
            return count;
        }
    }
    static void ObserveLateUpdateRead(Task<int> read){
        read.ContinueWith(t=>{var ignored=t.Exception;},CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }
    static async Task<int> ReadInstallerChunk(Stream source,byte[] buffer,CancellationToken cancel,TimeSpan idleBudget){
        using(var idle=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            idle.CancelAfter(idleBudget);
            try{return await ReadWithCancel(source,buffer,idle.Token);}
            catch(OperationCanceledException){
                cancel.ThrowIfCancellationRequested();
                throw new InvalidDataException("Загрузка остановилась: сервер перестал отправлять данные.");
            }
        }
    }
    static async Task WriteInstaller(HttpResponseMessage reply,OnlineManifest manifest,string staged,CancellationToken cancel,TimeSpan idleBudget,Action<int> progress){
        if((int)reply.StatusCode==407)throw new InvalidDataException("Системный прокси требует авторизации (HTTP 407). Проверьте подключение Windows.");
        reply.EnsureSuccessStatusCode();
        if(reply.Content.Headers.ContentLength.HasValue&&reply.Content.Headers.ContentLength.Value!=manifest.Bytes)throw new InvalidDataException("Размер установщика не совпадает со сведениями об обновлении.");
        using(var source=await reply.Content.ReadAsStreamAsync())
        using(var target=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
            byte[] buffer=new byte[65536];long total=0;int last=-1,read;
            while((read=await ReadInstallerChunk(source,buffer,cancel,idleBudget))>0){
                total+=read;
                if(total>manifest.Bytes)throw new InvalidDataException("Установщик больше ожидаемого размера.");
                await target.WriteAsync(buffer,0,read,cancel);
                int percent=(int)(total*100/manifest.Bytes);
                if(percent!=last){if(progress!=null)progress(percent);last=percent;}
            }
            if(total!=manifest.Bytes)throw new InvalidDataException("Загрузка прервана.");
        }
    }
    static void DeleteStagedUpdate(string path){
        if(String.IsNullOrEmpty(path))return;
        try{File.Delete(path);}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
    }
    sealed class OnlineManifest {
        public Version Version;
        public bool FromMirror;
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
            uri.Fragment.Length==0&&
            ((uri.Host=="github.com"&&uri.AbsolutePath.StartsWith("/GHD88/Glass/releases/",StringComparison.OrdinalIgnoreCase)&&uri.Query.Length==0)||
             uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
    }
    static bool IsOfficialMirrorUrl(Uri uri){
        return uri!=null&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo.Length==0
            &&uri.Host=="glass-browser.host67.com"&&uri.Query.Length==0&&uri.Fragment.Length==0
            &&(uri.AbsolutePath==MirrorManifestPath||uri.AbsolutePath==MirrorInstallerPath);
    }
    static async Task<HttpResponseMessage> GetUpdateFile(HttpClient client,string url,CancellationToken cancel,bool mirror=false){
        var uri=new Uri(url);
        for(int i=0;i<5;i++){
            if(!(mirror?IsOfficialMirrorUrl(uri):IsUpdateUrl(uri)))throw new InvalidDataException("Неизвестный адрес обновления.");
            var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel);
            if((int)response.StatusCode>=300&&(int)response.StatusCode<400){
                var location=response.Headers.Location;
                response.Dispose();
                if(mirror)throw new InvalidDataException("Официальный сервер обновлений неожиданно перенаправил запрос.");
                if(location==null)throw new InvalidDataException("Отсутствует адрес загрузки.");
                uri=new Uri(uri,location);continue;
            }
            return response;
        }
        throw new InvalidDataException("Слишком много перенаправлений.");
    }
    static bool IsUpdateTransportStatus(HttpStatusCode status){
        int code=(int)status;
        // Public GitHub assets may be blocked by a network with HTTP 403/451. The mirror is
        // a separate owner-operated, pinned HTTPS origin and documents are verified independently.
        return code==403||code==408||code==429||code==451||code==500||code==502||code==503||code==504;
    }
    static bool IsUpdateTlsError(Exception e){
        for(;e!=null;e=e.InnerException){
            if(e is System.Security.Authentication.AuthenticationException)return true;
            var web=e as WebException;
            if(web!=null&&(web.Status==WebExceptionStatus.TrustFailure||web.Status==WebExceptionStatus.SecureChannelFailure))return true;
        }
        return false;
    }
    static async Task<HttpResponseMessage> GetBudgetedUpdateFile(HttpClient client,string url,CancellationToken cancel,bool mirror=false,int seconds=15){
        using(var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            budget.CancelAfter(TimeSpan.FromSeconds(seconds));
            return await GetUpdateFile(client,url,budget.Token,mirror);
        }
    }
    // Only network/access failures on the public upstream trigger this fallback. Unexpected redirects, application/validation failures,
    // a missing release, and bad signatures never cause retry against another origin.
    static async Task<HttpResponseMessage> GetUpdateWithMirror(HttpClient client,string githubPath,string mirrorPath,CancellationToken cancel){
        try{
            var response=await GetBudgetedUpdateFile(client,UpdateReleaseRoot+githubPath,cancel,false,15);
            if(!IsUpdateTransportStatus(response.StatusCode))return response;
            response.Dispose();
        }catch(HttpRequestException e){if(IsUpdateTlsError(e))throw;cancel.ThrowIfCancellationRequested();}
        catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();}
        cancel.ThrowIfCancellationRequested();
        return await GetBudgetedUpdateFile(client,OfficialUpdateOrigin+mirrorPath,cancel,true,30);
    }
    static async Task<OnlineManifest> ReadOnlineResponse(HttpResponseMessage reply,System.Web.Script.Serialization.JavaScriptSerializer json,CancellationToken cancel){
        if(reply.StatusCode==HttpStatusCode.NotFound)return null;
        if((int)reply.StatusCode==407)throw new InvalidDataException("Системный прокси требует авторизации (HTTP 407). Проверьте подключение Windows.");
        reply.EnsureSuccessStatusCode();
        if(reply.Content.Headers.ContentLength>16384)throw new InvalidDataException("Файл обновления слишком большой.");
        using(var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        using(var source=await reply.Content.ReadAsStreamAsync())
        using(var memory=new MemoryStream()){
            budget.CancelAfter(TimeSpan.FromSeconds(15));
            byte[] buffer=new byte[4096];int read;
            while((read=await ReadWithCancel(source,buffer,budget.Token))>0){
                if(memory.Length+read>16384)throw new InvalidDataException("Файл обновления слишком большой.");
                memory.Write(buffer,0,read);
            }
            var manifest=ReadUpdateManifest(json.Deserialize<Args>(Encoding.UTF8.GetString(memory.ToArray())));
            manifest.FromMirror=IsOfficialMirrorUrl(reply.RequestMessage.RequestUri);
            return manifest;
        }
    }
    static async Task<OnlineManifest> SelectOnlineManifest(HttpClient client,Version installed,System.Web.Script.Serialization.JavaScriptSerializer json,CancellationToken cancel){
        OnlineManifest primary;
        bool retryMirror=false;
        primary=null;
        using(var response=await GetUpdateWithMirror(client,"latest/download/glass-update.json",MirrorManifestPath,cancel)){
            // If GitHub's headers arrived but its body timed out, allow a separate mirror attempt.
            // Malformed/untrusted manifests, TLS validation failures and unknown redirects never retry.
            bool fromMirror=IsOfficialMirrorUrl(response.RequestMessage.RequestUri);
            try{primary=await ReadOnlineResponse(response,json,cancel);}
            catch(OperationCanceledException){if(fromMirror||!response.IsSuccessStatusCode||cancel.IsCancellationRequested)throw;retryMirror=true;}
            catch(HttpRequestException e){if(fromMirror||!response.IsSuccessStatusCode||IsUpdateTlsError(e)||cancel.IsCancellationRequested)throw;retryMirror=true;}
        }
        if(retryMirror){
            cancel.ThrowIfCancellationRequested();
            using(var response=await GetBudgetedUpdateFile(client,OfficialUpdateOrigin+MirrorManifestPath,cancel,true,30))
                primary=await ReadOnlineResponse(response,json,cancel);
        }
        // An authenticated but already-installed GitHub version is not a failure. Check whether
        // the pinned official mirror advertises an independently signed, strictly newer version.
        // An original 404, malformed or untrusted response, or transport-origin mirror response
        // does not become an opportunity to retry validation with a different origin.
        if(primary==null||primary.FromMirror||primary.Version>installed)return primary;
        // The extra check must not turn a verified current version into a transient connection error.
        // Never hide malformed/signature/TLS/redirect/authentication failures from the official mirror.
        HttpResponseMessage secondary;
        try{secondary=await GetBudgetedUpdateFile(client,OfficialUpdateOrigin+MirrorManifestPath,cancel,true,30);}
        catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();return primary;}
        catch(HttpRequestException e){if(IsUpdateTlsError(e))throw;cancel.ThrowIfCancellationRequested();return primary;}
        using(secondary){
            if(IsUpdateTransportStatus(secondary.StatusCode))return primary;
            // HTTP 401/407/etc. still propagate, as do invalid data and invalid signatures.
            if(secondary.StatusCode!=HttpStatusCode.NotFound&&!secondary.IsSuccessStatusCode){
                if((int)secondary.StatusCode==407)throw new InvalidDataException("Системный прокси требует авторизации (HTTP 407). Проверьте подключение Windows.");
                secondary.EnsureSuccessStatusCode();
            }
            try{
                var mirror=await ReadOnlineResponse(secondary,json,cancel);
                return mirror!=null&&mirror.Version>installed&&mirror.Version>primary.Version?mirror:primary;
            }catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();return primary;}
            catch(HttpRequestException e){if(IsUpdateTlsError(e))throw;cancel.ThrowIfCancellationRequested();return primary;}
        }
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
            if(OtherGlassWindows()){ReportOnlineUpdate("Закройте все остальные окна Glass (включая другие сеансы Windows), затем нажмите «Обновить».",false);return;}
            Close();return;
        }
        onlineUpdateBusy=true;
        ReportOnlineUpdate("Проверяем обновления…",true);
        string staged=null;
        Form popup=null;
        try{
            OnlineManifest manifest;
            using(var checkCancel=new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            using(var client=NewUpdateClient(false))
                manifest=await SelectOnlineManifest(client,typeof(Glass).Assembly.GetName().Version,json,checkCancel.Token);
            using(var cancel=new CancellationTokenSource(InstallerOverallBudget)){
                if(manifest==null){ReportOnlineUpdate("Новых обновлений пока нет.",false);return;}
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
                using(var download=NewUpdateClient(true))
                using(var reply=manifest.FromMirror
                    ?await GetBudgetedUpdateFile(download,OfficialUpdateOrigin+MirrorInstallerPath,cancel.Token,true,30)
                    :await GetUpdateWithMirror(download,"download/v"+manifest.Version+"/Glass-1.0-Setup-x64.exe",MirrorInstallerPath,cancel.Token)){
                    await WriteInstaller(reply,manifest,staged,cancel.Token,InstallerIdleBudget,percent=>{
                        if(!IsDisposed&&popup!=null&&!popup.IsDisposed){meter.Value=percent;status.Text="Загрузка · "+percent+"%";}
                    });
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
                    DeleteStagedUpdate(superseded);
                }
                if(OtherGlassWindows()){
                    ReportOnlineUpdate("Обновление готово. Закройте все остальные окна Glass (включая другие сеансы Windows), затем нажмите «Обновить».",false);
                    return;
                }
                status.Text="Обновление проверено. Перезапускаем Glass…";
                ReportOnlineUpdate("Обновление готово к установке.",false);
                await Task.Delay(350);
                if(!IsDisposed){onlineUpdateBusy=false;popup.Dispose();popup=null;Close();}
            }
        }catch(OperationCanceledException){if(!IsDisposed)ReportOnlineUpdate("Обновление отменено или соединение прервано.",false);}
        catch(HttpRequestException error){
            if(!IsDisposed)ReportOnlineUpdate(UpdateNetworkMessage(error),false);
        }catch(Exception ex){
            if(!IsDisposed)ReportOnlineUpdate(ex is InvalidDataException?ex.Message:"Не удалось обработать обновление Glass. Попробуйте позже.",false);
        }finally{
            onlineUpdateBusy=false;
            if(popup!=null)popup.Dispose();
            if(staged!=null&&staged!=pendingOnlineSetup)DeleteStagedUpdate(staged);
        }
    }
    bool LaunchOnlinePending(){
        if(pendingOnlineSetup==null||pendingOnlineManifest==null||resetting)return false;
        try{
            if(OtherGlassWindows())return true;
            if(pendingOnlineManifest.Version<=typeof(Glass).Assembly.GetName().Version||!IsInstalledForUpdate()||
                (File.GetAttributes(pendingOnlineSetup)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            using(var input=new FileStream(pendingOnlineSetup,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!VerifyUpdate(input,pendingOnlineManifest,pendingOnlineSetup))throw new InvalidDataException();
                Process.Start(new ProcessStartInfo(pendingOnlineSetup,"--auto-update "+Process.GetCurrentProcess().Id){UseShellExecute=false,WorkingDirectory=DeviceRoot});
            }
        }catch(Exception){MessageBox.Show("Не удалось запустить обновление Glass. Скачайте установщик с официального сайта.");}
        return true;
    }
}
