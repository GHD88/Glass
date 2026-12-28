using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Media;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    CancellationTokenSource bumperSpeechCancel;
    Process bumperSpeechProcess;
    SoundPlayer bumperSpeechPlayer;
    int bumperSpeechRequest;
    bool bumperSpeechCloseWired,voiceSpeechPrompt;
#if TEST
    MemoryStream bumperSpeechTestOutput;
#endif
    partial void BumperCheckVideo(ref bool busy);
    partial void BumperCheckVideo(ref bool busy){busy=videoJob!=null&&videoJob.voice;}
    bool BumperSpeechActive(){return bumperSpeechCancel!=null;}
    // The dependency manifest is itself pinned: a modified installed plan
    // cannot redirect the offline interpreter to attacker-selected packages.
    const string GoshaVoiceManifestSha="b907b1b193f5fae6bfc26e2f6d84dfe19f25099483369c62c2f1ac0362e7d706";
    string GoshaVoiceManifest {get{return Path.Combine(Root,"ui","gosha-voice-pack.json");}}
    string GoshaVoiceRoot {get{return Path.Combine(DeviceRoot,"VoiceModels","piper-denis-1");}}
    static string GoshaVoiceHash(string file){using(var input=File.OpenRead(file))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
    bool GoshaVoiceReady(){
        try{return File.Exists(Path.Combine(GoshaVoiceRoot,"python","python.exe"))&&File.Exists(Path.Combine(GoshaVoiceRoot,"model","ru_RU-denis-medium.onnx"))&&File.Exists(Path.Combine(GoshaVoiceRoot,"model","ru_RU-denis-medium.onnx.json"))&&File.ReadAllText(Path.Combine(GoshaVoiceRoot,"verified.sha256")).Trim()==GoshaVoiceManifestSha&&GoshaVoiceHash(GoshaVoiceManifest)==GoshaVoiceManifestSha;}catch{return false;}
    }
    void StopBumperSpeech(bool notify){
        var c=bumperSpeechCancel;var p=bumperSpeechProcess;var player=bumperSpeechPlayer;int request=bumperSpeechRequest;
        bumperSpeechCancel=null;bumperSpeechProcess=null;bumperSpeechPlayer=null;bumperSpeechRequest=0;
        if(c!=null)try{c.Cancel();}catch{}
        if(p!=null)try{if(!p.HasExited)p.Kill();}catch{}
        if(player!=null)try{player.Stop();}catch{}
        if(notify&&request!=0)Send("bumperSpeechResult",new {request,text="Озвучка остановлена."});
    }
    public sealed class GoshaVoiceSource {public string name{get;set;}public string url{get;set;}public string kind{get;set;}public long bytes{get;set;}public string sha256{get;set;}}
    public sealed class GoshaVoicePlan {public string version{get;set;}public GoshaVoiceSource[] sources{get;set;}}
    static void GoshaVoiceExtract(string archive,string destination,ref long expanded){
        Directory.CreateDirectory(destination);string prefix=Path.GetFullPath(destination)+Path.DirectorySeparatorChar;
        using(var file=File.OpenRead(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
            if(zip.Entries.Count>20000)throw new IOException("Voice archive too large");
            foreach(var entry in zip.Entries){
                if(String.IsNullOrEmpty(entry.Name))continue;
                string relative=entry.FullName.Replace('/',Path.DirectorySeparatorChar);
                if(Path.IsPathRooted(relative)||relative.IndexOf(':')>=0)throw new IOException("Voice archive path");
                string target=Path.GetFullPath(Path.Combine(destination,relative));
                if(!target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||entry.Length<0||entry.Length>256L*1024*1024||(expanded+=entry.Length)>800L*1024*1024)throw new IOException("Voice archive rejected");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using(var input=entry.Open())using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
            }
        }
    }
    async Task InstallGoshaVoice(CancellationToken token){
        if(GoshaVoiceHash(GoshaVoiceManifest)!=GoshaVoiceManifestSha)throw new IOException("Voice manifest checksum mismatch");
        var plan=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<GoshaVoicePlan>(File.ReadAllText(GoshaVoiceManifest));
        if(plan==null||plan.version!="piper-denis-1"||plan.sources==null||plan.sources.Length!=11||plan.sources.Sum(x=>x.bytes)>160000000)throw new IOException("Voice manifest rejected");
        string models=Path.GetDirectoryName(GoshaVoiceRoot),stage=Path.Combine(models,".piper-stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(models);if((File.GetAttributes(models)&FileAttributes.ReparsePoint)!=0)throw new IOException("Voice directory redirected");
        Directory.CreateDirectory(stage);string py=Path.Combine(stage,"python"),wheels=Path.Combine(py,"site-packages"),model=Path.Combine(stage,"model");long expanded=0;
        try{
            using(var handler=new HttpClientHandler{UseCookies=false,AllowAutoRedirect=true,MaxAutomaticRedirections=6})using(var client=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(3)}){
                foreach(var source in plan.sources){
                    token.ThrowIfCancellationRequested();
                    Uri uri;if(!Uri.TryCreate(source.url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!(uri.Host=="www.python.org"||uri.Host=="files.pythonhosted.org"||uri.Host=="huggingface.co")||source.name!=Path.GetFileName(source.name)||!Regex.IsMatch(source.sha256??"","^[0-9a-f]{64}$")||source.bytes<1||source.bytes>100000000)throw new IOException("Voice source rejected");
                    string download=Path.Combine(stage,"part-"+Guid.NewGuid().ToString("N"));
                    using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                        response.EnsureSuccessStatusCode();if(response.RequestMessage.RequestUri.Scheme!="https")throw new IOException("Voice HTTPS required");
                        using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))using(var output=new FileStream(download,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                            byte[] buffer=new byte[65536];long count=0;int n;while((n=await input.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){count+=n;if(count>source.bytes)throw new IOException("Voice file too large");await output.WriteAsync(buffer,0,n,token).ConfigureAwait(false);}if(count!=source.bytes)throw new IOException("Incomplete voice file");
                        }
                    }
                    if(GoshaVoiceHash(download)!=source.sha256)throw new IOException("Voice checksum mismatch");
                    if(source.kind=="python")GoshaVoiceExtract(download,py,ref expanded);
                    else if(source.kind=="wheel")GoshaVoiceExtract(download,wheels,ref expanded);
                    else if(source.kind=="model"){Directory.CreateDirectory(model);File.Move(download,Path.Combine(model,source.name));continue;}
                    else throw new IOException("Voice source kind");
                    File.Delete(download);
                }
            }
            token.ThrowIfCancellationRequested();File.WriteAllText(Path.Combine(py,"python313._pth"),"python313.zip\r\n.\r\nsite-packages\r\n",Encoding.ASCII);
            File.WriteAllText(Path.Combine(stage,"verified.sha256"),GoshaVoiceHash(GoshaVoiceManifest),Encoding.ASCII);
            // Never replace an unrelated existing voice directory. A completed concurrent install is fine.
            if(Directory.Exists(GoshaVoiceRoot)){if(!GoshaVoiceReady())throw new IOException("Voice directory already exists");}
            else Directory.Move(stage,GoshaVoiceRoot);
        }finally{if(Directory.Exists(stage)&&Path.GetFullPath(stage).StartsWith(Path.GetFullPath(models)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))try{Directory.Delete(stage,true);}catch{}}
    }
    async Task<byte[]> GoshaVoiceRender(string text,CancellationToken token){
        string python=Path.Combine(GoshaVoiceRoot,"python","python.exe"),script=Path.Combine(Root,"ui","gosha-voice.py"),model=Path.Combine(GoshaVoiceRoot,"model","ru_RU-denis-medium.onnx");
        var start=new ProcessStartInfo(python,"-I -B \""+script+"\" \""+model+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(python)};
        using(var proc=new Process{StartInfo=start}){
            token.ThrowIfCancellationRequested();proc.Start();bumperSpeechProcess=proc;
            try{using(token.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}})){
                var errors=proc.StandardError.ReadToEndAsync();
                byte[] encoded=Encoding.UTF8.GetBytes(text);await proc.StandardInput.BaseStream.WriteAsync(encoded,0,encoded.Length,token);proc.StandardInput.Close();
                using(var wav=new MemoryStream()){
                    byte[] buffer=new byte[65536];int n;while((n=await proc.StandardOutput.BaseStream.ReadAsync(buffer,0,buffer.Length,token))>0){if(wav.Length+n>48L*1024*1024)throw new IOException("Speech audio too large");wav.Write(buffer,0,n);}
                    await errors;await Task.Run(()=>proc.WaitForExit());token.ThrowIfCancellationRequested();if(proc.ExitCode!=0||wav.Length<1000)throw new IOException("Voice did not synthesize");byte[] bytes=wav.ToArray();if(Encoding.ASCII.GetString(bytes,0,4)!="RIFF"||Encoding.ASCII.GetString(bytes,8,4)!="WAVE")throw new IOException("Invalid voice audio");return bytes;
                }
            }}finally{try{if(!proc.HasExited)proc.Kill();}catch{}}
        }
    }
    async void BumperSpeechCommand(string command,Args a){
        if(command=="bumperSpeechStop"){StopBumperSpeech(true);return;}if(command!="bumperSpeechPlay")return;
        int request=Number(a,"request");if(!GatewayRequestId(request))return;
        if(incognito){Send("bumperSpeechResult",new {request,error="Озвучка агента недоступна в инкогнито."});return;}
        string text,language;if(!GatewayArg(a,"text",10000,out text)||String.IsNullOrWhiteSpace(text)||!GatewayArg(a,"language",16,out language)||!Regex.IsMatch(language,@"^[A-Za-z]{2,3}(-[A-Za-z]{2,4})?$")){Send("bumperSpeechResult",new {request,error="Проверьте язык и текст озвучки."});return;}
        bool videoBusy=false;BumperCheckVideo(ref videoBusy);if(videoBusy){Send("bumperSpeechResult",new {request,error="Остановите озвучку видео, затем включите голос Гоши."});return;}
        StopBumperSpeech(false);if(!bumperSpeechCloseWired){bumperSpeechCloseWired=true;FormClosed+=delegate{StopBumperSpeech(false);};}
        if(!GoshaVoiceReady()){
#if TEST
            Send("bumperSpeechResult",new {request,error="Локальный голос Гоши не установлен."});return;
#else
            DialogResult accept;voiceSpeechPrompt=true;
            try{accept=MessageBox.Show(this,"Установить нейросетевой мужской голос Гоши (около 140 МБ)? Голос будет работать без интернета. Текст ответов не отправляется в сеть для озвучивания.","Голос Гоши",MessageBoxButtons.YesNo,MessageBoxIcon.Question);}
            finally{voiceSpeechPrompt=false;}
            if(accept!=DialogResult.Yes){Send("bumperSpeechResult",new {request,error="Голос Гоши не установлен."});return;}
#endif
        }
        var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(5));bumperSpeechCancel=cancel;bumperSpeechRequest=request;var token=cancel.Token;
        try{
            if(!GoshaVoiceReady()){Send("bumperSpeechResult",new {request,text="Устанавливаю локальный голос Гоши…"});await InstallGoshaVoice(token);}
            token.ThrowIfCancellationRequested();if(!Object.ReferenceEquals(cancel,bumperSpeechCancel))return;
            Send("bumperSpeechResult",new {request,text="Гоша готовит озвучку…"});byte[] audio=await GoshaVoiceRender(text,token);
            token.ThrowIfCancellationRequested();if(!Object.ReferenceEquals(cancel,bumperSpeechCancel))return;bumperSpeechProcess=null;
#if TEST
            if(bumperSpeechTestOutput!=null){bumperSpeechTestOutput.Write(audio,0,audio.Length);}
            else
#endif
            {using(var stream=new MemoryStream(audio))using(var player=new SoundPlayer(stream)){
                bumperSpeechPlayer=player;Send("bumperSpeechResult",new {request,text="Гоша говорит…"});await Task.Run(()=>{token.ThrowIfCancellationRequested();player.PlaySync();});}
            }
            if(Object.ReferenceEquals(cancel,bumperSpeechCancel)&&!token.IsCancellationRequested){StopBumperSpeech(false);Send("bumperSpeechResult",new {request,text="Озвучка завершена."});}
        }catch(OperationCanceledException){if(Object.ReferenceEquals(cancel,bumperSpeechCancel)){StopBumperSpeech(false);Send("bumperSpeechResult",new {request,error="Озвучка остановлена или истекло время ожидания."});}}
        catch(Exception){if(Object.ReferenceEquals(cancel,bumperSpeechCancel)){StopBumperSpeech(false);Send("bumperSpeechResult",new {request,error="Не удалось запустить локальный голос Гоши. Проверьте подключение при первой установке и свободное место."});}}
        finally{cancel.Dispose();}
    }
}
