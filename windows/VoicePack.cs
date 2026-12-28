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
    string VoicePackRoot {get{return Path.Combine(DeviceRoot,"voice-stt-v1");}}
    CancellationTokenSource voiceInstall;
    string VoiceSha(string path){using(var input=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
    static bool VoiceOrdinaryPath(string path){
        try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}catch(Exception){return false;}
    }
    bool VoicePackPresent(){
        if(incognito)return false;
        try{
            return Directory.Exists(VoicePackRoot)&&VoiceOrdinaryPath(VoicePackRoot)&&
                File.Exists(Path.Combine(VoicePackRoot,"bin","libvosk.dll"))&&
                File.Exists(Path.Combine(VoicePackRoot,"model","am","final.mdl"))&&
                File.Exists(Path.Combine(VoicePackRoot,"model","graph","HCLr.fst"));
        }catch(Exception){return false;}
    }
    bool VerifyVoicePack(string folder){
        if(!Directory.Exists(folder)||!VoiceOrdinaryPath(folder)||!VoiceOrdinaryPath(Path.Combine(folder,"bin"))||!VoiceOrdinaryPath(Path.Combine(folder,"model")))return false;
        // Exact pinned runtime/model bytes; no unknown DLL or reparse traversal.
        if(voiceFiles.Count<=4)return false;
        try{
            foreach(var pair in voiceFiles){
                var path=Path.Combine(folder,pair.Key.Replace('/',Path.DirectorySeparatorChar));
                if(!File.Exists(path)||!VoiceOrdinaryPath(path))return false;
                for(var parent=Path.GetDirectoryName(path);parent!=folder;parent=Path.GetDirectoryName(parent)){
                    if(String.IsNullOrEmpty(parent)||!VoiceOrdinaryPath(parent))return false;
                }
                if(VoiceSha(path)!=pair.Value)return false;
            }
            if(Directory.GetFiles(Path.Combine(folder,"bin")).Length!=4)return false;
            return true;
        }catch(Exception){return false;}
    }
    async Task VoiceDownload(string uri,string output,long length,string hash,CancellationToken cancel){
        using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false})
        using(var client=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(4)}){
            using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel)){
                response.EnsureSuccessStatusCode();
                if(response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value!=length)throw new IOException();
                using(var stream=await response.Content.ReadAsStreamAsync())
                using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buf=new byte[65536];
                    long total=0;
                    while(true){
                        int n=await stream.ReadAsync(buf,0,buf.Length,cancel);if(n==0)break;
                        total+=n;if(total>length)throw new IOException();
                        await file.WriteAsync(buf,0,n,cancel);
                    }
                    if(total!=length)throw new IOException();
                }
            }
        }
        if(VoiceSha(output)!=hash)throw new IOException();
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
        // Download/install only from explicit browser controls. Import is
        // offered for networks where either official host cannot be reached.
        string runtime=null,model=null;
        if(import){
            runtime=PickVoiceArchive("Пакет Vosk 0.3.38","Пакет NuGet (*.nupkg)|*.nupkg");if(runtime==null)return;
            model=PickVoiceArchive("Модель vosk-model-small-ru-0.22","Архив ZIP (*.zip)|*.zip");if(model==null)return;
        }
        var stop=new CancellationTokenSource();voiceInstall=stop;
        VoiceInputStatus(0,"installing","Подготовка локального распознавания речи…");
        string scratch=Path.Combine(DeviceRoot,"voice-stt-stage-"+Guid.NewGuid().ToString("N"));
        try{
            Directory.CreateDirectory(DeviceRoot);
            Directory.CreateDirectory(scratch);
            var pack=Path.Combine(scratch,"pack");Directory.CreateDirectory(pack);
            if(!import){
                runtime=Path.Combine(scratch,"vosk.nupkg");model=Path.Combine(scratch,"model.zip");
                await VoiceDownload(VoiceRuntimeUrl,runtime,VoiceRuntimeBytes,VoiceRuntimeSha,stop.Token);
                await VoiceDownload(VoiceModelUrl,model,VoiceModelBytes,VoiceModelSha,stop.Token);
            }
            await Task.Run(()=>{
                VoiceExtractPinned(runtime,VoiceRuntimeSha,VoiceRuntimeBytes,pack,"build/lib/win-x64/","bin/",stop.Token);
                VoiceExtractPinned(model,VoiceModelSha,VoiceModelBytes,pack,"vosk-model-small-ru-0.22/","model/",stop.Token);
                if(!VerifyVoicePack(pack))throw new IOException();
            },stop.Token);
            stop.Token.ThrowIfCancellationRequested();
            // An existing directory is never overwritten or recursively deleted.
            if(Directory.Exists(VoicePackRoot))Directory.Move(VoicePackRoot,VoicePackRoot+".old-"+Guid.NewGuid().ToString("N"));
            Directory.Move(pack,VoicePackRoot);
            VoiceInputStatus(0,"off","Локальное распознавание установлено. Микрофон выключен.");
        }catch(OperationCanceledException){VoiceInputStatus(0,"off","Установка отменена.");}
        catch(Exception){VoiceInputStatus(0,"off","Не получилось установить пакет. Проверьте интернет или импортируйте два официальных архива.");}
        finally{
            if(Object.ReferenceEquals(voiceInstall,stop))voiceInstall=null;
            stop.Dispose();
            try{if(Directory.Exists(scratch)&&VoiceOrdinaryPath(scratch))Directory.Delete(scratch,true);}catch(Exception){}
            VoiceInputStatus(0,"off","");
        }
    }
}
