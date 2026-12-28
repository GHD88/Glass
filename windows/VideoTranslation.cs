using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass{
    const string VideoProbe=@"(()=>[...document.querySelectorAll('video')].slice(0,8).map((v,index)=>({index,width:v.videoWidth,height:v.videoHeight,ready:v.readyState>0,playing:!v.paused&&!v.ended,encrypted:!!v.mediaKeys,capture:typeof v.captureStream==='function',tracks:[...v.textTracks].slice(0,16).map((t,index)=>({index,kind:t.kind,label:(t.label||'').slice(0,120),language:(t.language||'').slice(0,20)})).filter(t=>t.kind==='captions'||t.kind==='subtitles')})))()";
    const string VideoInstall=@"(async cfg=>{
        const old=window.__glassVideoSession;if(old&&typeof old.stop==='function')old.stop();
        const video=[...document.querySelectorAll('video')][cfg.index];
        if(!video||!video.isConnected||video.readyState<1)return 'missing';
        const track=cfg.track>=0?video.textTracks[cfg.track]:null;
        if(!cfg.asr&&(!track||!['subtitles','captions'].includes(track.kind)))return 'no-track';
        if(cfg.gemini&&(video.paused||video.ended||video.seeking))return 'paused';
        if(cfg.asr&&(video.mediaKeys||typeof video.captureStream!=='function'))return 'no-capture';
        const s={id:cfg.id,video,track,epoch:0,chunk:null,pcm:[],samples:0,start:0,acc:0,count:0,phase:0,stream:null,context:null,processor:null,source:null,imposed:null,originalVolume:video.volume,trackMode:track?track.mode:null,shown:'',stopped:false};
        const host=document.createElement('div');host.dataset.glassVideoCaption='1';host.style.cssText='all:initial;position:fixed;z-index:2147483647;pointer-events:none;display:none;box-sizing:border-box;text-align:center';
        const root=host.attachShadow({mode:'closed'}),box=document.createElement('div');box.style.cssText='display:inline-block;max-width:100%;border-radius:8px;padding:7px 13px;background:rgba(10,10,16,.88);color:white;font:600 clamp(14px,2.1vw,25px)/1.35 Segoe UI,sans-serif;white-space:pre-wrap;overflow-wrap:anywhere;box-shadow:0 2px 12px #0008';root.append(box);document.documentElement.append(host);
        s.clear=()=>{s.shown='';host.style.display='none';box.textContent=''};
        s.place=()=>{
            if(!s.shown||video.paused||video.seeking||video.ended||!video.isConnected){host.style.display='none';return}
            const r=video.getBoundingClientRect();const l=Math.max(0,r.left),right=Math.min(innerWidth,r.right),b=Math.min(innerHeight,r.bottom),top=Math.max(0,r.top);
            if(right-l<100||b-top<75){host.style.display='none';return}
            host.style.left=l+'px';host.style.width=(right-l)+'px';host.style.top='auto';host.style.bottom=Math.max(0,innerHeight-b+Math.min(54,(b-top)*.09))+'px';host.style.display='block';
        };
        s.show=t=>{s.shown=t;box.textContent=t;s.place()};
        s.reset=()=>{s.epoch++;s.pcm=[];s.samples=0;s.phase=0;s.acc=0;s.count=0;s.chunk=null;s.clear()};
        const events=['pause','play','seeking','ratechange','ended','emptied','loadstart'];
        for(const e of events)video.addEventListener(e,s.reset);
        s.stop=()=>{
            if(s.stopped)return;s.stopped=true;s.reset();
            for(const e of events)video.removeEventListener(e,s.reset);
            if(track&&track.mode==='hidden'&&s.trackMode!==null)try{track.mode=s.trackMode}catch{}
            if(s.imposed!==null&&Math.abs(video.volume-s.imposed)<.001)try{video.volume=s.originalVolume}catch{}
            try{s.processor?.disconnect();s.source?.disconnect();s.context?.close().catch(()=>{});s.stream?.getTracks().forEach(t=>t.stop())}catch{}
            host.remove();if(window.__glassVideoSession===s)delete window.__glassVideoSession;
        };
        window.__glassVideoSession=s;
        try{
            if(track)track.mode='hidden';
            if(cfg.asr){
                // Capture only the explicitly selected media element; no mic, screen or system loopback.
                const stream=s.stream=video.captureStream();if(!stream.getAudioTracks().length)throw Error('audio-track');
                const Context=window.AudioContext||window.webkitAudioContext;if(!Context)throw Error('audio-context');
                const ctx=s.context=new Context(),source=s.source=ctx.createMediaStreamSource(stream),process=s.processor=ctx.createScriptProcessor(4096,1,1);
                const mute=ctx.createGain();mute.gain.value=0;source.connect(process);process.connect(mute);mute.connect(ctx.destination);
                process.onaudioprocess=e=>{
                    if(s.stopped||video.mediaKeys||video.paused||video.seeking||video.ended||!video.isConnected){s.pcm=[];s.samples=0;s.phase=0;s.acc=0;s.count=0;return}
                    const a=e.inputBuffer.getChannelData(0),rate=e.inputBuffer.sampleRate;if(rate<16000||rate>192000)return;
                    if(!s.samples)s.start=video.currentTime;
                    for(let i=0;i<a.length;i++){
                        const n=a[i];s.acc+=Number.isFinite(n)?n:0;s.count++;s.phase+=16000;
                        if(s.phase>=rate){s.phase-=rate;const v=Math.round(Math.max(-1,Math.min(1,s.acc/s.count))*32767);s.pcm.push(v&255,(v>>8)&255);s.samples++;s.acc=0;s.count=0}
                        if(s.samples>=80000){if(!s.chunk){let str='';for(let j=0;j<s.pcm.length;j+=8192)str+=String.fromCharCode(...s.pcm.slice(j,j+8192));s.chunk={pcm:btoa(str),epoch:s.epoch,start:s.start,end:video.currentTime}}s.pcm=[];s.samples=0;s.start=video.currentTime}
                    }
                };
                await ctx.resume();if(ctx.state!=='running')throw Error('audio-context');
            }
            if(cfg.duck){s.imposed=Math.max(0,Math.min(1,s.originalVolume*.24));video.volume=s.imposed}
            return 'ready'
        }catch(e){s.stop();return 'no-capture'}
    })";
    const string VideoRead=@"(key=>{
        const s=window.__glassVideoSession;if(!s||s.id!==key||!s.video.isConnected||s.stopped||(s.context&&s.video.mediaKeys))return null;
        const v=s.video,r={time:v.currentTime,paused:v.paused||v.seeking,ended:v.ended,epoch:s.epoch,rate:v.playbackRate,cues:[],chunk:s.chunk};s.chunk=null;
        if(v.paused||v.seeking||v.ended)s.clear();else s.place();
        const text=c=>{try{return (c.getCueAsHTML?c.getCueAsHTML().textContent:String(c.text||'').replace(/<[^>]*>/g,'')).replace(/\s+/g,' ').trim().slice(0,700)}catch{return ''}};
        if(s.track?.cues){
            const list=s.track.cues,t=v.currentTime;let count=0,total=0;
            // Look up nearby track cues, never read the whole transcript on normal polling.
            let lo=0,hi=list.length;
            while(lo<hi){const mid=(lo+hi)>>1;if(list[mid].startTime<t)lo=mid+1;else hi=mid}
            for(let i=Math.max(0,lo-8);i<list.length&&count<4;i++){
                const c=list[i];if(c.startTime>t+15)break;if(c.endTime<t)continue;
                const line=text(c);if(!line||total+line.length>1800)continue;
                total+=line.length;count++;r.cues.push({start:c.startTime,end:c.endTime,text:line});
            }
            for(const c of (s.track.activeCues||[])){if(r.cues.length>=6)break;const line=text(c);if(line&&c.endTime>=t&&!r.cues.some(x=>x.start===c.startTime&&x.text===line))r.cues.unshift({start:c.startTime,end:c.endTime,text:line})}
        }
        return r;
    })";
    const string VideoShow=@"(arg=>{const s=window.__glassVideoSession;if(s&&s.id===arg.id){if(s.epoch!==arg.epoch||s.video.paused||s.video.seeking||s.video.currentTime<arg.start-.2||s.video.currentTime>arg.until+.2){s.clear();return false}s.show(arg.text);return true}return false})";
    const string VideoStopScript=@"(key=>{const s=window.__glassVideoSession;if(s&&s.id===key)s.stop()})";
    const string VideoTranscriptScript=@"(key=>{const s=window.__glassVideoSession;if(!s||s.id!==key||!s.track?.cues)return [];
      const list=s.track.cues,out=[];let total=0;
      for(let i=0;i<list.length&&out.length<160;i++){
         const c=list[i];let text='';
         try{text=(c.getCueAsHTML?c.getCueAsHTML().textContent:String(c.text||'').replace(/<[^>]*>/g,'')).replace(/\s+/g,' ').trim().slice(0,700)}catch{}
         if(!text)continue;if(total+text.length>24000)break;total+=text.length;out.push({start:c.startTime,end:c.endTime,text});
      }return out})";
    const string VideoJumpScript=@"(arg=>{const s=window.__glassVideoSession;if(!s||s.id!==arg.id||!s.video.isConnected||arg.time<0||!Number.isFinite(arg.time))return false;
        const v=s.video;if(!v.seekable.length)return false;
        for(let i=0;i<v.seekable.length;i++)if(arg.time>=v.seekable.start(i)&&arg.time<=v.seekable.end(i)){v.currentTime=arg.time;return true}return false})";
    sealed class VideoCue{public double start{get;set;}public double end{get;set;}public string text{get;set;}}
    sealed class VideoChunk{public string pcm{get;set;}public int epoch{get;set;}public double start{get;set;}public double end{get;set;}}
    sealed class VideoState{public double time{get;set;}public bool paused{get;set;}public bool ended{get;set;}public int epoch{get;set;}public double rate{get;set;}public VideoCue[] cues{get;set;}public VideoChunk chunk{get;set;}}
    sealed class VideoJob{
        public Page page;public ulong navigation;public string uri,id,language,subtitle,recognizer;
        public bool translate,voice,asr,gemini;
        public string geminiModel;public int geminiCalls;public DateTime geminiStarted;
        public readonly CancellationTokenSource cancel=new CancellationTokenSource();
        public SpeechSynthesizer synth;public Stream testSpeech;
        public HttpClient translator;
        public readonly Dictionary<string,string> cache=new Dictionary<string,string>(StringComparer.Ordinal);
        public readonly Queue<string> queue=new Queue<string>();
        public readonly HashSet<string> queued=new HashSet<string>(StringComparer.Ordinal);
        public bool translating,recognizing;
        public DateTime nextRequest,lastForeground=DateTime.UtcNow;
        public VideoCue recognized;public int recognizedEpoch=-1;
        public readonly List<VideoCue> transcript=new List<VideoCue>();
        public int epoch=-1,countSpoken=0;
        public string spoken="",shown="",status="";
    }
    VideoJob videoJob;
    static readonly Regex VideoLanguage=new Regex(@"^(ru|en|de|es|fr|it|tr|uk|ja|ko|zh-CN)$",RegexOptions.CultureInvariant);
    bool CurrentVideoDocument(Page p,string uri,ulong nav){
        try{return p!=null&&ModeActive&&!resetting&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&p.id>0&&p.loaded&&!p.loading&&!p.view.IsDisposed&&p.navigation==nav&&
             Frame.WindowState!=FormWindowState.Minimized&&p.view.CoreWebView2!=null&&!p.view.CoreWebView2.IsSuspended&&
             IsWeb(uri)&&String.Equals(p.view.CoreWebView2.Source,uri,StringComparison.Ordinal);}
        catch{return false;}
    }
    bool CurrentVideoPage(Page p,string uri,ulong nav){return CurrentVideoDocument(p,uri,nav)&&foreground.Contains(p.id);}
    bool CurrentVideoJob(VideoJob j){
        if(j==null||!ReferenceEquals(videoJob,j)||j.cancel.IsCancellationRequested||!CurrentVideoDocument(j.page,j.uri,j.navigation))return false;
        if(foreground.Contains(j.page.id)){j.lastForeground=DateTime.UtcNow;return true;}
        // Shell dialogs can briefly send an empty layout while keeping the same tab.
        // Never speak while no content is foreground, but allow a bounded transition.
        return foreground.Count==0&&(DateTime.UtcNow-j.lastForeground).TotalMilliseconds<=1200;
    }
    static bool VideoCueGood(VideoCue c){
        return c!=null&&c.text!=null&&c.text.Length>0&&c.text.Length<=700&&!String.IsNullOrWhiteSpace(c.text)&&
          !Double.IsNaN(c.start)&&!Double.IsInfinity(c.start)&&!Double.IsNaN(c.end)&&!Double.IsInfinity(c.end)&&c.start>=0&&c.end>=c.start&&c.end<86401;
    }
    static string VoiceLanguage(string culture){return culture.StartsWith("zh",StringComparison.OrdinalIgnoreCase)?"zh-CN":culture.Split('-')[0].ToLowerInvariant();}
    static bool VideoBool(Args a,string key){return a.ContainsKey(key)&&a[key] is bool&&(bool)a[key];}
    static object[] VideoVoices(){
        try{using(var speech=new SpeechSynthesizer()){return speech.GetInstalledVoices().Where(x=>x.Enabled).Select(x=>(object)new{name=x.VoiceInfo.Name,language=VoiceLanguage(x.VoiceInfo.Culture.Name),culture=x.VoiceInfo.Culture.Name}).Take(50).ToArray();}}catch{return new object[0];}
    }
    static object[] VideoRecognizers(){
        try{return SpeechRecognitionEngine.InstalledRecognizers().Select(x=>(object)new{id=x.Id,language=x.Culture.Name,name=x.Name}).Take(30).ToArray();}catch{return new object[0];}
    }
    static bool HasVideoRecognizer(string id){try{return SpeechRecognitionEngine.InstalledRecognizers().Any(x=>x.Id==id);}catch{return false;}}
    async void ScanVideo(Page p,int ticket,string uri){
        if(p==null||ticket<=0||!CurrentVideoPage(p,uri,p.navigation)){Send("videoScanResult",new{ticket,error="Откройте видимую вкладку с видео."});return;}
        var nav=p.navigation;
        try{
            var raw=await p.view.CoreWebView2.ExecuteScriptAsync(VideoProbe);
            if(!CurrentVideoPage(p,uri,nav))throw new InvalidOperationException();
            if(raw.Length>64000)throw new InvalidDataException();
            var players=json.Deserialize<object[]>(raw);
            var active=videoJob!=null&&videoJob.page==p?videoJob.id:"";
            Send("videoScanResult",new{ticket,tabId=p.id,uri,players,voices=VideoVoices(),recognizers=VideoRecognizers(),geminiConfigured=GeminiConfigured()&&!incognito&&!GeminiOfflineOnly(),offline=GeminiOfflineOnly(),active});
        }catch{Send("videoScanResult",new{ticket,error="Не удалось проверить видеоплееры."});}
    }
    async void VideoGeminiModelList(Page p,Args a){
        int ticket=Number(a,"ticket");
        string uri=a.ContainsKey("uri")?Convert.ToString(a["uri"]):"";
        var nav=p==null?0UL:p.navigation;
        if(ticket<=0||!CurrentVideoPage(p,uri,nav)||incognito||GeminiOfflineOnly()||!GeminiConfigured()){
            Send("videoGeminiModelsResult",new{ticket,error="Настройте Gemini в G и разрешите сеть."});return;
        }
        try{
            using(var cancel=new CancellationTokenSource(15000)){
                var models=await GeminiVideoModels(cancel.Token);
                if(!CurrentVideoPage(p,uri,nav)||GeminiOfflineOnly())return;
                Send("videoGeminiModelsResult",new{ticket,models=models??new string[0]});
            }
        }catch{if(CurrentVideoPage(p,uri,nav))Send("videoGeminiModelsResult",new{ticket,error="Не удалось проверить модели Gemini."});}
    }
    void SayVideo(VideoJob j,string phase,string title){
        if(j!=videoJob||j.status==phase+"\n"+title)return;
        j.status=phase+"\n"+title;
        Send("videoStatus",new{id=j.id,tabId=j.page.id,uri=j.uri,phase,title,spoken=j.countSpoken});
    }
    static void VideoCancelSpeech(VideoJob j){try{if(j.synth!=null&&j.synth.State!=SynthesizerState.Ready)j.synth.SpeakAsyncCancelAll();}catch{}}
    void CheckVideoForeground(){if(videoJob!=null){if(!foreground.Contains(videoJob.page.id))VideoCancelSpeech(videoJob);if(!CurrentVideoJob(videoJob))EndVideo(videoJob,"Перевод остановлен при смене вкладки или режима.");}}
    void StopVideoFor(Page p){if(videoJob!=null&&videoJob.page==p)EndVideo(videoJob,"Перевод видео остановлен.");}
    void StopVideoAll(){if(videoJob!=null)EndVideo(videoJob,"Перевод видео остановлен.");}
    void EndVideo(VideoJob j,string reason){
        if(j==null)return;
        if(ReferenceEquals(videoJob,j)){videoJob=null;Send("videoStatus",new{id=j.id,tabId=j.page.id,uri=j.uri,phase="stopped",title=reason,spoken=j.countSpoken});}
        if(j.cancel.IsCancellationRequested)return;
        j.cancel.Cancel();VideoCancelSpeech(j);
        try{if(j.synth!=null)j.synth.Dispose();}catch{}finally{j.synth=null;}
        try{if(j.translator!=null)j.translator.Dispose();}catch{}finally{j.translator=null;}
        try{if(j.testSpeech!=null)j.testSpeech.Dispose();}catch{}finally{j.testSpeech=null;}
        j.cache.Clear();j.queue.Clear();j.queued.Clear();j.transcript.Clear();j.recognized=null;
        RestoreVideoDOM(j);
    }
    async void RestoreVideoDOM(VideoJob j){
        try{if(j.page.loaded&&!j.page.view.IsDisposed&&j.page.navigation==j.navigation&&j.page.view.CoreWebView2.Source==j.uri)
            await j.page.view.CoreWebView2.ExecuteScriptAsync(VideoStopScript+"("+json.Serialize(j.id)+")");}catch{}
    }
    async Task<string> StartVideoDOM(VideoJob j,int index,int track,bool duck){
        string expression=VideoInstall+"("+json.Serialize(new{id=j.id,index,track,asr=j.asr,gemini=j.gemini,duck})+")";
        var core=j.page.view.CoreWebView2;
        // The user explicitly pressed Start. Runtime receives that gesture only for this selected video.
        var raw=await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression,awaitPromise=true,returnByValue=true,userGesture=true}));
        var data=json.Deserialize<Args>(raw);
        var obj=data.ContainsKey("result")?data["result"] as Args:null;
        return obj!=null&&obj.ContainsKey("value")?Convert.ToString(obj["value"]):"unavailable";
    }
    async void StartVideo(Page p,Args a){
        string uri=a.ContainsKey("uri")?Convert.ToString(a["uri"]):"";
        string lang=a.ContainsKey("language")?Convert.ToString(a["language"]):"";
        string subtitle=a.ContainsKey("subtitle")?Convert.ToString(a["subtitle"]):"both";
        string recognizer=a.ContainsKey("recognizer")?Convert.ToString(a["recognizer"]):"";
        int index=Number(a,"index"),track=Number(a,"track");
        string model=a.ContainsKey("geminiModel")?Convert.ToString(a["geminiModel"]):"";
        bool gemini=VideoBool(a,"gemini");
        bool translate=VideoBool(a,"translate"),voice=VideoBool(a,"voice"),asr=VideoBool(a,"asr"),duck=VideoBool(a,"duck")&&voice;
        if(p==null||!CurrentVideoPage(p,uri,p.navigation)||!VideoLanguage.IsMatch(lang)||index<0||index>=8||track< -1||track>=16||
            !new[]{"both","translated","original","none"}.Contains(subtitle)||(translate&&!VideoBool(a,"consent"))||
            (gemini&&(!asr||!VideoBool(a,"geminiConsent")||!GeminiConfigured()||!GeminiKnownModels().Contains(model)))||
            (asr&&(track!=-1||!VideoBool(a,"captureConsent")))||(!asr&&track<0)||(!voice&&subtitle=="none")){
            Send("videoStatus",new{tabId=p==null?0:p.id,uri,phase="error",title="Проверьте параметры, вкладку и разрешения.",id=""});return;
        }
        if((incognito||GeminiOfflineOnly())&&(translate||gemini)){Send("videoStatus",new{tabId=p.id,uri,phase="error",title="В инкогнито доступно только локальное чтение оригинала.",id=""});return;}
        if(asr&&!gemini&&!HasVideoRecognizer(recognizer)){
            Send("videoStatus",new{tabId=p.id,uri,phase="error",title="Установленного распознавателя речи Windows для выбранного языка нет. Используйте субтитры.",id=""});return;
        }
        if(voice&&BumperSpeechActive()){Send("videoStatus",new{tabId=p.id,uri,phase="error",title="Сначала остановите озвучку ответа агента.",id=""});return;}
        if(videoJob!=null)EndVideo(videoJob,"Предыдущий перевод остановлен.");
        var j=new VideoJob{page=p,navigation=p.navigation,uri=uri,id=Guid.NewGuid().ToString("N"),language=lang,subtitle=subtitle,translate=translate,voice=voice,asr=asr,recognizer=recognizer,gemini=gemini,geminiModel=model,geminiStarted=DateTime.UtcNow};
        videoJob=j;
        try{
            if(voice){
                j.synth=new SpeechSynthesizer();
                var choice=j.synth.GetInstalledVoices().FirstOrDefault(x=>x.Enabled&&VoiceLanguage(x.VoiceInfo.Culture.Name)==lang);
                if(choice==null){EndVideo(j,"Голос Windows на выбранном языке не установлен.");return;}
                j.synth.SelectVoice(choice.VoiceInfo.Name);
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video-translate-fixture")>=0){j.testSpeech=new MemoryStream();j.synth.SetOutputToWaveStream(j.testSpeech);}
                else
#endif
                j.synth.SetOutputToDefaultAudioDevice();
                j.synth.Volume=100;
            }
            if(translate)j.translator=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(7),MaxResponseContentBufferSize=1024*1024};
            SayVideo(j,"starting","Подключаем видео…");
            var readyTask=StartVideoDOM(j,index,track,duck);
            if(await Task.WhenAny(readyTask,Task.Delay(5000,j.cancel.Token))!=readyTask)throw new IOException();
            var result=await readyTask;
            if(!CurrentVideoJob(j)){RestoreVideoDOM(j);return;}
            if(result!="ready"){EndVideo(j,result=="no-track"?"Субтитры этого плеера недоступны.":"Не удалось подключить выбранный плеер или его аудиодорожку.");return;}
            
            SayVideo(j,"active",gemini?"Gemini · распознавание с задержкой, до 24 фрагментов / 3 минут.":asr?"Локальное распознавание речи · задержка несколько секунд.":"Видео подключено. Ожидаем доступные реплики.");
            await VideoLoop(j);
        }catch{if(ReferenceEquals(videoJob,j))EndVideo(j,"Не удалось запустить или продолжить перевод видео.");}
        finally{if(ReferenceEquals(videoJob,j))EndVideo(j,"Перевод остановлен при смене вкладки, страницы или завершении видео.");else RestoreVideoDOM(j);}
    }
    static string VideoCleanTranslation(object[] data){
        if(data==null||data.Length<1)throw new InvalidDataException();
        var rows=data[0] as IList;if(rows==null)throw new InvalidDataException();
        var sb=new StringBuilder();foreach(var row in rows){var fields=row as IList;if(fields!=null&&fields.Count>0&&fields[0] is string)sb.Append((string)fields[0]);}
        var text=sb.ToString().Trim();if(text.Length==0||text.Length>1500)throw new InvalidDataException();return text;
    }
    async Task<string> TranslateVideoCue(VideoJob j,string text){
#if TEST
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--video-translate-fixture")>=0)return text=="Good morning"?"Доброе утро":text=="We test a video"?"Проверяем видео":text;
#endif
        string url="https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl="+j.language+"&dt=t&q="+Uri.EscapeDataString(text);
        // Only text of the chosen caption/locally recognized speech goes to Google after explicit consent.
        using(var response=await j.translator.GetAsync(url,j.cancel.Token)){
            if(!response.IsSuccessStatusCode)throw new IOException();
            return VideoCleanTranslation(json.Deserialize<object[]>(await response.Content.ReadAsStringAsync()));
        }
    }
    void VideoQueue(VideoJob j,string text){
        if(!j.translate||String.IsNullOrWhiteSpace(text)||text.Length>700||j.cache.ContainsKey(text)||j.queued.Contains(text)||j.queue.Count>=8)return;
        j.queued.Add(text);j.queue.Enqueue(text);
    }
    async void VideoPump(VideoJob j){
        if(!CurrentVideoJob(j)||!foreground.Contains(j.page.id)||incognito||GeminiOfflineOnly()||j.translating||j.queue.Count==0||DateTime.UtcNow<j.nextRequest)return;
        j.translating=true;string text=j.queue.Dequeue();
        try{
            var value=await TranslateVideoCue(j,text);
            if(CurrentVideoJob(j)&&foreground.Contains(j.page.id)&&!GeminiOfflineOnly()&&!incognito){
                if(j.cache.Count>=220)j.cache.Clear();
                j.cache[text]=value;j.nextRequest=DateTime.UtcNow.AddMilliseconds(280);
            }
        }catch{if(CurrentVideoJob(j)){j.nextRequest=DateTime.UtcNow.AddSeconds(3);SayVideo(j,"waiting","Google не ответил. Оригинальные субтитры остаются доступны.");}}
        finally{j.queued.Remove(text);j.translating=false;}
    }
    static string RecognizeVideoPcm(string recognizer,string pcm){
        if(String.IsNullOrEmpty(pcm)||pcm.Length>220000)return "";
        byte[] raw=Convert.FromBase64String(pcm);
        try{
            if(raw.Length<16000||raw.Length>160000||raw.Length%2!=0)return "";
            var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Id==recognizer);
            if(info==null)return "";
            using(var engine=new SpeechRecognitionEngine(info))
            using(var stream=new MemoryStream(raw,false)){
                engine.LoadGrammar(new DictationGrammar());
                engine.SetInputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
                engine.InitialSilenceTimeout=TimeSpan.FromSeconds(5);
                var sb=new StringBuilder();for(int i=0;i<3;i++){var r=engine.Recognize(TimeSpan.FromSeconds(5));if(r==null)break;if(r.Confidence>=.30f)sb.Append(r.Text).Append(' ');}
                return sb.ToString().Trim().Substring(0,Math.Min(700,sb.ToString().Trim().Length));
            }
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    static byte[] VideoPcmWav(string pcm){
        if(String.IsNullOrEmpty(pcm)||pcm.Length>220000)return null;
        byte[] raw=Convert.FromBase64String(pcm);
        try{
            if(raw.Length!=160000)return null;
            bool nonsilent=false;
            for(int i=0;i<raw.Length;i+=2){int sample=(short)(raw[i]|(raw[i+1]<<8));if(Math.Abs(sample)>160){nonsilent=true;break;}}
            if(!nonsilent)return null;
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.ASCII,true)){
                w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+raw.Length);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));w.Write(raw.Length);w.Write(raw);return stream.ToArray();
            }
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    async void VideoRecognize(VideoJob j,VideoChunk chunk){
        if(chunk==null||j.recognizing||!j.asr||chunk.pcm==null||chunk.pcm.Length>220000)return;
        j.recognizing=true;
        try{
            string text;
            if(j.gemini){
                if(GeminiOfflineOnly()||incognito||!CurrentVideoJob(j)||!foreground.Contains(j.page.id)||j.epoch!=chunk.epoch||j.geminiCalls>=24)return;
                byte[] wav=VideoPcmWav(chunk.pcm);chunk.pcm=null;
                if(wav==null)return;
                try{
                    j.geminiCalls++;
                    text=await GeminiTranscribeWav(wav,j.geminiModel,j.cancel.Token);
                }finally{Array.Clear(wav,0,wav.Length);}
                if(text!=null){text=text.Trim();if(text.Length>700)text=text.Substring(0,700);}
            }else text=await Task.Run(()=>RecognizeVideoPcm(j.recognizer,chunk.pcm));
            chunk.pcm=null;
            if(!CurrentVideoJob(j)||!foreground.Contains(j.page.id)||j.epoch!=chunk.epoch||String.IsNullOrWhiteSpace(text))return;
            var cue=new VideoCue{start=chunk.start,end=chunk.end,text=text};
            if(!VideoCueGood(cue))return;
            j.recognized=cue;j.recognizedEpoch=chunk.epoch;
            if(j.transcript.Count>=160)j.transcript.RemoveAt(0);j.transcript.Add(cue);VideoQueue(j,text);
        }catch{if(CurrentVideoJob(j)){if(j.gemini)EndVideo(j,"Gemini не смог распознать аудио. Проверьте модель, ключ или лимит.");else SayVideo(j,"waiting","Распознавание Windows недоступно для этого аудио.");}}
        finally{chunk.pcm=null;j.recognizing=false;}
    }
    async Task<VideoState> SampleVideo(VideoJob j){
        var task=j.page.view.CoreWebView2.ExecuteScriptAsync(VideoRead+"("+json.Serialize(j.id)+")");
        if(await Task.WhenAny(task,Task.Delay(2600,j.cancel.Token))!=task)return null;
        var raw=await task;if(raw.Length>260000)return null;
        return json.Deserialize<VideoState>(raw);
    }
    void SpeakVideo(VideoJob j,string key,string text,double remaining,double rate){
        if(!j.voice||j.synth==null||!foreground.Contains(j.page.id)||j.spoken==key||String.IsNullOrWhiteSpace(text)||remaining<.34)return;
        j.spoken=key;VideoCancelSpeech(j);
        try{
            // Speed up longer lines modestly, cancel at each cue boundary rather than queue stale speech.
            j.synth.Rate=Math.Max(-3,Math.Min(6,(int)Math.Ceiling((text.Length/Math.Max(.6,remaining)*Math.Max(.5,Math.Min(2,rate))-14)/6)));
            j.synth.SpeakAsync(text);j.countSpoken++;
        }catch{}
    }
    async Task VideoLoop(VideoJob j){
        var token=j.cancel.Token;int missed=0;
        while(CurrentVideoJob(j)){
            if((j.translate||j.gemini)&&GeminiOfflineOnly()){EndVideo(j,"Сетевой перевод остановлен: выбран автономный режим.");return;}
            if(j.gemini&&(DateTime.UtcNow-j.geminiStarted>TimeSpan.FromMinutes(3)||j.geminiCalls>=24&&!j.recognizing)){EndVideo(j,"Лимит облачного распознавания достигнут. Для продолжения запустите новую сессию.");return;}
            if(!foreground.Contains(j.page.id)){VideoCancelSpeech(j);j.spoken="";j.shown="";await Task.Delay(150,token);continue;}
            var state=await SampleVideo(j);
            if(!CurrentVideoJob(j))return;
            if(state==null){VideoCancelSpeech(j);j.spoken="";j.shown="";if(++missed>=2)return;await Task.Delay(180,token);continue;}
            missed=0;
            if(state.ended||Double.IsNaN(state.time)||Double.IsInfinity(state.time))return;
            if(!foreground.Contains(j.page.id)){VideoCancelSpeech(j);await Task.Delay(150,token);continue;}
            if(j.gemini&&(state.paused||j.epoch>=0&&j.epoch!=state.epoch)){EndVideo(j,"Облачное распознавание остановлено: пауза или перемотка. Запустите снова.");return;}
            if(j.epoch!=state.epoch||state.paused){
                VideoCancelSpeech(j);j.spoken="";j.shown="";
                if(j.epoch!=state.epoch){j.queue.Clear();j.queued.Clear();j.epoch=state.epoch;}
                if(j.recognizedEpoch!=state.epoch)j.recognized=null;
            }
            if(state.paused){await Task.Delay(180,token);continue;}
            if(j.asr)VideoRecognize(j,state.chunk);
            var cues=(state.cues??new VideoCue[0]).Take(6).Where(VideoCueGood).OrderBy(x=>x.start).ToArray();
            if(!j.asr)foreach(var c in cues)VideoQueue(j,c.text);
            VideoPump(j);
            var cue=j.asr?(j.recognizedEpoch==state.epoch&&j.recognized!=null&&state.time>=j.recognized.end&&state.time-j.recognized.end<=12?j.recognized:null):cues.FirstOrDefault(c=>c.start<=state.time+.10&&c.end>state.time);
            if(cue==null){
                VideoCancelSpeech(j);j.spoken="";
                if(j.shown!=""){j.shown="";await j.page.view.CoreWebView2.ExecuteScriptAsync(VideoShow+"("+json.Serialize(new{id=j.id,epoch=state.epoch,start=state.time,until=state.time+.5,text=""})+")");}
                await Task.Delay(220,token);continue;
            }
            string translated="";
            bool available=!j.translate||j.cache.TryGetValue(cue.text,out translated);
            if(!j.translate)translated=cue.text;
            if(!available)translated="";
            string visible=j.subtitle=="none"?"":j.subtitle=="original"?cue.text:
                j.subtitle=="both"?(available&&translated!=cue.text?cue.text+"\n"+translated:cue.text):
                (available?translated:cue.text);
            double until=j.asr?cue.end+12:cue.end;
            string key=state.epoch+":"+cue.start.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+cue.text;
            string shownKey=key+"\n"+visible;
            if(j.shown!=shownKey){
                j.shown=shownKey;
                string result=await j.page.view.CoreWebView2.ExecuteScriptAsync(VideoShow+"("+json.Serialize(new{id=j.id,epoch=state.epoch,start=cue.start,until,text=visible})+")");
                if(result!="true"){j.shown="";VideoCancelSpeech(j);await Task.Delay(180,token);continue;}
            }
            if(available){SpeakVideo(j,key,translated,until-state.time,state.rate);SayVideo(j,"active",j.gemini?"Gemini · облачное распознавание с задержкой.":j.asr?"Локальное распознавание · озвучка с задержкой.":(j.voice?"Субтитры и озвучка работают.":"Субтитры работают."));}
            else if(j.spoken!=key)VideoCancelSpeech(j);
            await Task.Delay(200,token);
        }
    }
    async void VideoTranscript(Page p,Args args){
        var j=videoJob;string id=Convert.ToString(args["id"]);
        if(!CurrentVideoJob(j)||j.page!=p||id!=j.id){if(p!=null)Send("videoTranscriptResult",new{id,tabId=p.id,uri=p.loaded&&!p.view.IsDisposed?p.view.CoreWebView2.Source:"",error=true});return;}
        try{
            VideoCue[] cues;
            if(j.asr)cues=j.transcript.ToArray();
            else{
                var task=p.view.CoreWebView2.ExecuteScriptAsync(VideoTranscriptScript+"("+json.Serialize(j.id)+")");
                if(await Task.WhenAny(task,Task.Delay(5000,j.cancel.Token))!=task)throw new IOException();
                cues=json.Deserialize<VideoCue[]>(await task);
            }
            if(CurrentVideoJob(j)){Send("videoTranscriptResult",new{id=j.id,tabId=p.id,uri=j.uri,cues=(cues??new VideoCue[0]).Where(VideoCueGood).Take(160).ToArray(),partial=true});}
        }catch{if(CurrentVideoJob(j))Send("videoTranscriptResult",new{id=j.id,tabId=p.id,uri=j.uri,error=true});}
    }
    async void JumpVideo(Page p,Args a){
        var j=videoJob;if(!CurrentVideoJob(j)||j.page!=p||Convert.ToString(a["id"])!=j.id)return;
        try{
            double time=Convert.ToDouble(a["time"]);if(Double.IsNaN(time)||Double.IsInfinity(time)||time<0||time>86400)return;
            VideoCancelSpeech(j);j.spoken="";
            var result=await p.view.CoreWebView2.ExecuteScriptAsync(VideoJumpScript+"("+json.Serialize(new{id=j.id,time})+")");if(CurrentVideoJob(j)&&result!="true")Note("Это видео не поддерживает переход к этой отметке.");
        }catch{}
    }
}
