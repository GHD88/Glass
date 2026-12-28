using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    // Official Vosk 0.3.38 (Apache-2.0) and the official small Russian model.
    // These are optional local data/runtime; installing them never uses the mic.
    const string VoiceRuntimeUrl="https://api.nuget.org/v3-flatcontainer/vosk/0.3.38/vosk.0.3.38.nupkg";
    const string VoiceModelUrl="https://alphacephei.com/vosk/models/vosk-model-small-ru-0.22.zip";
    const string VoiceRuntimeFallbackUrl="https://www.nuget.org/api/v2/package/Vosk/0.3.38";
    // The pinned Rhasspy mirror has the exact verified original model bytes.
    const string VoiceModelFallbackUrl="https://huggingface.co/rhasspy/vosk-models/resolve/e7ac2109d134b5f2404ba95389b2fb51916d4cab/ru/vosk-model-small-ru-0.22.zip";
    const string VoiceRuntimeSha="d01f96e306f3b6abd68bd0eef6d8aacb15c870b7873a74074c775b13dd50397f";
    const string VoiceModelSha="961d5ff98a17f4aa6de69864d0aa71fa5bac682301d2b5d17a3f24c5c99a46d4";
    const long VoiceRuntimeBytes=24069991,VoiceModelBytes=46236750;
    static readonly Dictionary<string,string> voiceFiles=new Dictionary<string,string>(StringComparer.Ordinal){
        {"bin/libvosk.dll","9ee0301e8c29ba7e2219e99664bcb687fe2575d0379b76b3d0be39ccc0112038"},
        {"bin/libstdc++-6.dll","1766f6e252410086c26400ab085e017e7ad5e8993f3d19dda87a13a1e978f0a2"},
        {"bin/libwinpthread-1.dll","5b60907df42009f1ba437e7f2a6278651be97f4993869105d8a31086138e4570"},
        {"bin/libgcc_s_seh-1.dll","e16de83d48247cde2581ec36279102dda00b7d7b36558cad72164e3c4caae0a4"},
        {"model/graph/phones/word_boundary.int","23081404fe1cc7338c013a4beec133637147d60472c06ab64ff88ee3d028a7b5"},
        {"model/graph/Gr.fst","189b4f67c69eb34b9d8b47b12f184665e5445667ca5264579b61c6b9eb2cef1e"},
        {"model/graph/HCLr.fst","0b096f4676f306aa3e60d2244ef1e24c5c699b8794acf3c3946b59bcc9dca831"},
        {"model/graph/disambig_tid.int","c3af3dbc5eb301c4b282480d785c04b1642a8db83210a12332e9790e50146fd2"},
        {"model/am/final.mdl","36d67b53dc90d96ea48097f9e17e7c5937689ad76cb8bed25091317bbaf25919"},
        {"model/README","b662517cacda14945e159538d6dd8faff23bd706e024c4fb338b6013c9939b9e"},
        {"model/conf/model.conf","dd7178da0e99fdbe489816c1e9702c3daa28e02accacc2993e0becb7af33b80c"},
        {"model/conf/mfcc.conf","1e2228006d01d805ad1c267fee9f79709ca87ac51bd82b0e3f5c69ba543f0fc4"},
        {"model/ivector/final.dubm","7dffe22bd992d7274fba925632bded4756d82dfd9b962d3c703110251fdf35b8"},
        {"model/ivector/global_cmvn.stats","c600cbf4acfbfac99d587040d48dc31129cd635b112ff15bfa2e9d3b0cece1f8"},
        {"model/ivector/final.ie","94f2558d00fe199ac01409281352eb16707ec075baaf9cc0d7b53011583cfa0e"},
        {"model/ivector/final.mat","956577d396b636fe359b4321f10df5ed6a76bdfdec366b4a2b7d3242e524f04f"},
        {"model/ivector/splice.conf","9f0c5f7c82d18eaf25d8bce470efa9f7741f88411fe428774bc0a9bb69a24756"},
        {"model/ivector/online_cmvn.conf","a2f3571754b64297cb7efb2e7ca3df61995c5a45fcbb97188f90613552bb2dfe"}
    };
    static readonly Dictionary<string,long> voiceSizes=new Dictionary<string,long>(StringComparer.Ordinal){
        {"bin/libvosk.dll",25989632},{"bin/libstdc++-6.dll",19442799},{"bin/libwinpthread-1.dll",592104},{"bin/libgcc_s_seh-1.dll",1266641},
        {"model/graph/phones/word_boundary.int",2166},{"model/graph/Gr.fst",32288259},{"model/graph/HCLr.fst",32993810},{"model/graph/disambig_tid.int",25},
        {"model/am/final.mdl",15862383},{"model/README",660},{"model/conf/model.conf",289},{"model/conf/mfcc.conf",131},
        {"model/ivector/final.dubm",168048},{"model/ivector/global_cmvn.stats",1077},{"model/ivector/final.ie",9927287},{"model/ivector/final.mat",44975},
        {"model/ivector/splice.conf",35},{"model/ivector/online_cmvn.conf",95}
    };
    sealed class VoicePackFailure:IOException {public VoicePackFailure(string message):base(message){}}
    readonly object voicePackStatusLock=new object();
    string voiceCheckedRoot="",voiceVerifiedStamp="";
    bool voiceCheckedAvailable,voiceVerifiedOkay;
    DateTime voiceCheckedAt=DateTime.MinValue;
    string VoicePackRoot {get{return Path.Combine(DeviceRoot,"voice-stt-v1");}}
    CancellationTokenSource voiceInstall;
    string VoiceSha(string path){using(var input=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
    static bool VoiceOrdinaryPath(string path){
        try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}catch(Exception){return false;}
    }
    // UI checks validate every expected file's length and ordinary directory
    // path, then cache briefly. The real SHA-256 verification happens off the
    // UI thread before use or reuse, and failures invalidate this layout cache.
    string VoicePackStamp(string folder){
        if(!Directory.Exists(folder)||!VoiceOrdinaryPath(folder)||voiceFiles.Count!=voiceSizes.Count)return null;
        try{
            var stamp=new System.Text.StringBuilder();
            foreach(var pair in voiceFiles.OrderBy(v=>v.Key,StringComparer.Ordinal)){
                var path=Path.Combine(folder,pair.Key.Replace('/',Path.DirectorySeparatorChar));
                if(!File.Exists(path)||!VoiceOrdinaryPath(path))return null;
                for(var parent=Path.GetDirectoryName(path);!String.Equals(parent,folder,StringComparison.OrdinalIgnoreCase);parent=Path.GetDirectoryName(parent)){
                    if(String.IsNullOrEmpty(parent)||!VoiceOrdinaryPath(parent))return null;
                }
                var info=new FileInfo(path);
                if(info.Length!=voiceSizes[pair.Key])return null;
                stamp.Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(':').Append(info.CreationTimeUtc.Ticks).Append(';');
            }
            var bin=Path.Combine(folder,"bin");
            if(Directory.EnumerateFiles(bin).Take(5).Count()!=4||Directory.EnumerateDirectories(bin).Any())return null;
            return stamp.ToString();
        }catch(Exception){return null;}
    }
    void VoiceInvalidatePackStatus(){lock(voicePackStatusLock)voiceCheckedAt=DateTime.MinValue;}
    bool VoicePackPresent(){
        if(incognito)return false;
        string folder=VoicePackRoot;
        lock(voicePackStatusLock){
            if(voiceCheckedRoot==folder&&(DateTime.UtcNow-voiceCheckedAt).TotalSeconds<2&&DateTime.UtcNow>=voiceCheckedAt)return voiceCheckedAvailable;
        }
        string stamp=VoicePackStamp(folder);
        lock(voicePackStatusLock){
            voiceCheckedRoot=folder;voiceCheckedAt=DateTime.UtcNow;
            return voiceCheckedAvailable=stamp!=null&&(voiceVerifiedStamp!=stamp||voiceVerifiedOkay);
        }
    }
    bool VerifyVoicePack(string folder){
        string stamp=VoicePackStamp(folder);
        bool valid=false;
        try{
            if(stamp==null)return false;
            foreach(var pair in voiceFiles){
                var path=Path.Combine(folder,pair.Key.Replace('/',Path.DirectorySeparatorChar));
                if(VoiceSha(path)!=pair.Value)return false;
            }
            valid=String.Equals(stamp,VoicePackStamp(folder),StringComparison.Ordinal);
            return valid;
        }catch(Exception){return false;}
        finally{
            if(String.Equals(folder,VoicePackRoot,StringComparison.OrdinalIgnoreCase)){
                lock(voicePackStatusLock){voiceVerifiedStamp=stamp??"";voiceVerifiedOkay=valid;voiceCheckedAt=DateTime.MinValue;}
            }
        }
    }
    static bool VoiceSourceAllowed(Uri uri,bool runtime){
        if(uri==null||!uri.IsAbsoluteUri||uri.Scheme!="https"||!uri.IsDefaultPort||!String.IsNullOrEmpty(uri.UserInfo))return false;
        string host=uri.IdnHost.ToLowerInvariant();
        if(runtime)return host=="api.nuget.org"||host=="www.nuget.org"||host=="globalcdn.nuget.org";
        return host=="alphacephei.com"||host=="huggingface.co"||host=="cas-bridge.xethub.hf.co"||
            host=="cdn-lfs.hf.co"||host=="cdn-lfs-us-1.hf.co"||host=="cdn-lfs-eu-1.hf.co"||
            host=="cdn-lfs.huggingface.co"||host=="cdn-lfs-us-1.huggingface.co";
    }
    string VoiceProgress(string label,long count,long total){
        return label+" · "+Math.Round(count/1048576d,1)+" / "+Math.Round(total/1048576d,1)+" МиБ";
    }
    async Task VoiceDownloadOnce(string source,string part,long length,string label,bool runtime,CancellationToken cancel){
        using(var attempt=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false})
        using(var client=new HttpClient(handler){Timeout=System.Threading.Timeout.InfiniteTimeSpan}){
            attempt.CancelAfter(TimeSpan.FromMinutes(3));
            client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("identity");
            Uri uri=new Uri(source);HttpResponseMessage response=null;
            try{
                for(int redirect=0;redirect<=5;redirect++){
                    attempt.Token.ThrowIfCancellationRequested();
                    if(!VoiceSourceAllowed(uri,runtime))throw new VoicePackFailure("Небезопасный адрес загрузки отклонён.");
                    using(var header=CancellationTokenSource.CreateLinkedTokenSource(attempt.Token)){
                        header.CancelAfter(TimeSpan.FromSeconds(25));
                        using(header.Token.Register(()=>{try{client.CancelPendingRequests();}catch{}}))
                            response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,header.Token);
                        header.Token.ThrowIfCancellationRequested();
                    }
                    int status=(int)response.StatusCode;
                    if(status==301||status==302||status==303||status==307||status==308){
                        Uri next=response.Headers.Location;
                        response.Dispose();response=null;
                        if(next==null||redirect==5)throw new VoicePackFailure("Сервер перенаправил загрузку недопустимым образом.");
                        uri=next.IsAbsoluteUri?next:new Uri(uri,next);continue;
                    }
                    if(!response.IsSuccessStatusCode)throw new VoicePackFailure("Сервер вернул HTTP "+status+".");
                    break;
                }
                if(response==null)throw new VoicePackFailure("Не удалось открыть сервер загрузки.");
                if(response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value!=length)
                    throw new VoicePackFailure("Сервер вернул файл неправильного размера.");
                // ResponseHeadersRead does not include body timeout. Each read
                // gets an idle deadline and closes the response if it stalls.
                using(attempt.Token.Register(()=>{try{response.Dispose();}catch{}}))
                using(var stream=await response.Content.ReadAsStreamAsync())
                using(var file=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buf=new byte[65536];long total=0;var progressAt=DateTime.MinValue;
                    while(true){
                        attempt.Token.ThrowIfCancellationRequested();
                        int n;
                        using(var idle=CancellationTokenSource.CreateLinkedTokenSource(attempt.Token)){
                            idle.CancelAfter(TimeSpan.FromSeconds(25));
                            using(idle.Token.Register(()=>{try{response.Dispose();}catch{}})){
                                try{n=await stream.ReadAsync(buf,0,buf.Length,idle.Token);idle.Token.ThrowIfCancellationRequested();}
                                catch(Exception){cancel.ThrowIfCancellationRequested();if(idle.IsCancellationRequested)throw new VoicePackFailure("Сервер перестал передавать данные.");throw;}
                            }
                        }
                        if(n==0)break;
                        total+=n;if(total>length)throw new VoicePackFailure("Получен файл неправильного размера.");
                        await file.WriteAsync(buf,0,n,attempt.Token);
                        if(total==length||(DateTime.UtcNow-progressAt).TotalMilliseconds>=750){
                            progressAt=DateTime.UtcNow;VoiceInputStatus(0,"installing",VoiceProgress(label,total,length));
                        }
                    }
                    if(total!=length)throw new VoicePackFailure("Файл загрузился не полностью.");
                }
            }catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();throw new VoicePackFailure("Истёк срок ожидания сервера.");}
            catch(ObjectDisposedException){cancel.ThrowIfCancellationRequested();if(attempt.IsCancellationRequested)throw new VoicePackFailure("Истёк срок ожидания загрузки.");throw;}
            finally{if(response!=null)response.Dispose();}
        }
    }
    async Task VoiceDownload(string[] sources,string output,long length,string hash,string label,bool runtime,CancellationToken cancel){
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            deadline.CancelAfter(TimeSpan.FromMinutes(7));
            string problem="Проверьте интернет.";
            for(int i=0;i<sources.Length;i++){
                for(int retry=0;retry<2;retry++){
                    cancel.ThrowIfCancellationRequested();
                    if(deadline.IsCancellationRequested)throw new VoicePackFailure(label+": истёк общий срок загрузки.");
                    string part=output+".part-"+Guid.NewGuid().ToString("N");
                    string route=i==0?"основной сервер":"резервный сервер";
                    VoiceInputStatus(0,"installing",label+" · "+route+(retry==0?"":" · повторная попытка")+"…");
                    try{
                        await VoiceDownloadOnce(sources[i],part,length,label,runtime,deadline.Token);
                        VoiceInputStatus(0,"installing",label+" · проверка SHA-256…");
                        if(await Task.Run(()=>VoiceSha(part),deadline.Token)!=hash)throw new VoicePackFailure("Контрольная сумма не совпала. Файл отклонён.");
                        deadline.Token.ThrowIfCancellationRequested();
                        File.Move(part,output);return;
                    }catch(VoicePackFailure ex){problem=ex.Message;}
                    catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();problem="Истёк срок загрузки.";}
                    catch(HttpRequestException){problem="Сервер недоступен. Проверьте сеть или прокси.";}
                    catch(UnauthorizedAccessException){throw new VoicePackFailure("Не удалось записать пакет на диск.");}
                    catch(IOException){problem="Не удалось полностью получить или записать файл.";}
                    catch(Exception){problem="Не удалось связаться с сервером загрузки.";}
                    finally{try{if(File.Exists(part)&&VoiceOrdinaryPath(part))File.Delete(part);}catch{}}
                    cancel.ThrowIfCancellationRequested();
                    if(deadline.IsCancellationRequested)throw new VoicePackFailure(label+": истёк общий срок загрузки.");
                    bool more=retry<1||i<sources.Length-1;
                    if(more){VoiceInputStatus(0,"installing",label+" · "+problem+" Повторяем…");await Task.Delay(750,cancel);}
                }
            }
            throw new VoicePackFailure(label+": "+problem+" Можно импортировать официальные архивы вручную.");
        }
    }
    void VoiceExtractPinned(string archive,string hash,long bytes,string folder,string archivePrefix,string targetPrefix,CancellationToken cancel){
        if(!File.Exists(archive)||!VoiceOrdinaryPath(archive)||new FileInfo(archive).Length!=bytes||VoiceSha(archive)!=hash)throw new IOException();
        using(var input=File.OpenRead(archive))using(var zip=new ZipArchive(input,ZipArchiveMode.Read,false)){
            foreach(var file in voiceFiles.Keys.Where(v=>v.StartsWith(targetPrefix,StringComparison.Ordinal))){
                cancel.ThrowIfCancellationRequested();
                string entryName=archivePrefix+file.Substring(targetPrefix.Length);
                var entry=zip.GetEntry(entryName);
                if(entry==null||entry.Length<=0||entry.Length>160000000)throw new IOException();
                string output=Path.Combine(folder,file.Replace('/',Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                using(var data=entry.Open())using(var dst=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))data.CopyTo(dst);
                if(VoiceSha(output)!=voiceFiles[file])throw new IOException();
            }
        }
    }
    string PickVoiceArchive(string title,string filter){
        using(var dlg=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,Multiselect=false,FileName=""})
            return dlg.ShowDialog(Frame)==DialogResult.OK?dlg.FileName:null;
    }
    async void InstallVoicePack(bool import){
        if(incognito||!ModeActive||FrameIconic()||Frame.profileBlocked||Frame.profilePromptOpen||voiceJob!=null||voiceInstall!=null||IsDisposed||Disposing)return;
        // An existing exact pack requires no network; only a genuinely
        // missing/invalid app-owned package is staged and replaced.
        var stop=new CancellationTokenSource();voiceInstall=stop;
        VoiceInputStatus(0,"installing","Проверка установленного локального распознавания речи…");
        string runtime=null,model=null,scratch=null,result="Установка отменена.";
        try{
            if(await Task.Run(()=>VerifyVoicePack(VoicePackRoot),stop.Token)){
                stop.Token.ThrowIfCancellationRequested();
                result="Локальное распознавание уже установлено и проверено. Микрофон выключен.";return;
            }
            stop.Token.ThrowIfCancellationRequested();
            if(import){
                runtime=PickVoiceArchive("Пакет Vosk 0.3.38","Пакет NuGet (*.nupkg)|*.nupkg");if(runtime==null)return;
                model=PickVoiceArchive("Модель vosk-model-small-ru-0.22","Архив ZIP (*.zip)|*.zip");if(model==null)return;
            }
            Directory.CreateDirectory(DeviceRoot);
            if(!VoiceOrdinaryPath(DeviceRoot))throw new VoicePackFailure("Каталог локальных данных перенаправлен. Установка остановлена.");
            scratch=Path.Combine(DeviceRoot,"voice-stt-stage-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var pack=Path.Combine(scratch,"pack");Directory.CreateDirectory(pack);
            if(!import){
                runtime=Path.Combine(scratch,"vosk.nupkg");model=Path.Combine(scratch,"model.zip");
                await VoiceDownload(new[]{VoiceRuntimeUrl,VoiceRuntimeFallbackUrl},runtime,VoiceRuntimeBytes,VoiceRuntimeSha,"Модуль Vosk",true,stop.Token);
                await VoiceDownload(new[]{VoiceModelUrl,VoiceModelFallbackUrl},model,VoiceModelBytes,VoiceModelSha,"Русская модель",false,stop.Token);
            }
            VoiceInputStatus(0,"installing","Проверка и распаковка локального пакета…");
            await Task.Run(()=>{
                VoiceExtractPinned(runtime,VoiceRuntimeSha,VoiceRuntimeBytes,pack,"build/lib/win-x64/","bin/",stop.Token);
                VoiceExtractPinned(model,VoiceModelSha,VoiceModelBytes,pack,"vosk-model-small-ru-0.22/","model/",stop.Token);
                if(!VerifyVoicePack(pack))throw new VoicePackFailure("Файлы модели не прошли проверку.");
                stop.Token.ThrowIfCancellationRequested();
                // Serialize replacement across Glass windows. A valid package
                // installed while this one downloaded wins. An invalid package
                // is preserved as a backup, with rollback if promotion fails.
                WithLocalSecurity("voice-stt",()=>{
                    stop.Token.ThrowIfCancellationRequested();
                    if(VerifyVoicePack(VoicePackRoot))return true;
                    string backup=null;
                    if(Directory.Exists(VoicePackRoot)){
                        if(!VoiceOrdinaryPath(VoicePackRoot))throw new VoicePackFailure("Каталог модели перенаправлен. Установка остановлена.");
                        backup=VoicePackRoot+".old-"+Guid.NewGuid().ToString("N");
                        Directory.Move(VoicePackRoot,backup);
                    }else if(File.Exists(VoicePackRoot))throw new VoicePackFailure("Путь модели занят другим файлом.");
                    try{Directory.Move(pack,VoicePackRoot);}
                    catch{if(backup!=null&&!Directory.Exists(VoicePackRoot)&&!File.Exists(VoicePackRoot))try{Directory.Move(backup,VoicePackRoot);}catch{}throw;}
                    return true;
                });
                VoiceInvalidatePackStatus();
            },stop.Token);
            result="Локальное распознавание установлено. Микрофон выключен.";
        }catch(OperationCanceledException){result="Установка отменена.";}
        catch(VoicePackFailure ex){result=ex.Message;}
        catch(UnauthorizedAccessException){result="Нет доступа к каталогу модели. Проверьте разрешения и свободное место.";}
        catch(IOException){result="Не удалось установить пакет. Проверьте свободное место или целостность официальных архивов.";}
        catch(Exception){result="Не получилось установить пакет. Повторите загрузку или импортируйте официальные архивы.";}
        finally{
            if(Object.ReferenceEquals(voiceInstall,stop))voiceInstall=null;
            stop.Dispose();
            VoiceInvalidatePackStatus();
            try{
                if(scratch!=null&&Directory.Exists(scratch)&&VoiceOrdinaryPath(scratch)&&
                    Path.GetFullPath(scratch).StartsWith(Path.GetFullPath(DeviceRoot).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar+"voice-stt-stage-",StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(scratch,true);
            }catch(Exception){}
            // Emit the terminal detail exactly once, after clearing installing.
            VoiceInputStatus(0,"off",result);
        }
    }
}
