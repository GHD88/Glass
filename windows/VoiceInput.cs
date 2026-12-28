using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    sealed class VoiceJob {
        public int request;
        public string mode,phase="starting";
        public volatile bool outputBusy;
        public readonly CancellationTokenSource stop=new CancellationTokenSource();
    }
    VoiceJob voiceJob;
    System.Windows.Forms.Timer voiceGuard;
    bool voiceCloseWired;
    [DllImport("user32.dll",EntryPoint="GetForegroundWindow")] static extern IntPtr VoiceForeground();
    [DllImport("user32.dll",EntryPoint="GetAncestor")] static extern IntPtr VoiceAncestor(IntPtr h,uint flags);
    bool VoiceFrameFocused(){
        IntPtr front=VoiceForeground();return front!=IntPtr.Zero&&Frame.IsHandleCreated&&VoiceAncestor(front,2)==Frame.Handle;
    }
    bool VoiceAllowed(){return !incognito&&ready&&shellPresented&&!shellFailed&&!resetting&&ModeActive&&!FrameIconic()&&Frame.Visible&&surface.Visible&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&!IsDisposed&&!Disposing&&VoiceFrameFocused();}
    bool VoiceOutputBusy(){return BumperSpeechActive()||videoJob!=null&&videoJob.voice;}
    void VoiceInputStatus(int request,string phase,string detail){
        Send("voiceInputState",new{request,phase,detail,available=VoicePackPresent(),installing=voiceInstall!=null,
            mode=voiceJob==null?"":voiceJob.mode,wake=voiceJob!=null&&voiceJob.mode=="wake"});
    }
    void WireVoiceGuard(){
        if(voiceCloseWired)return;voiceCloseWired=true;
        voiceGuard=new System.Windows.Forms.Timer{Interval=150};
        voiceGuard.Tick+=delegate{
            var current=voiceJob;
            if(current!=null){
                if(!VoiceAllowed())StopVoiceInput("Микрофон выключен.");
                else {
                    current.outputBusy=VoiceOutputBusy();
                    if(current.outputBusy&&current.mode!="wake")StopVoiceInput("Микрофон выключен во время озвучки.");
                }
            }
        };
        voiceGuard.Start();
        Frame.FormClosing+=delegate{StopVoiceInput("");if(voiceInstall!=null)voiceInstall.Cancel();};
        Frame.Deactivate+=delegate{StopVoiceInput("Микрофон выключен при уходе из браузера.");};
        Frame.Resize+=delegate{if(FrameIconic())StopVoiceInput("Микрофон выключен при сворачивании.");};
        FormClosed+=delegate{if(voiceGuard!=null){voiceGuard.Stop();voiceGuard.Dispose();voiceGuard=null;}StopVoiceInput("");};
    }
    void StopVoiceInput(string detail){
        var job=voiceJob;if(job==null)return;
        job.stop.Cancel();
        VoiceInputStatus(job.request,"stopping",detail);
    }
    void VoiceInputCommand(string command,Args a){
        if(command=="voiceInputStatus"){VoiceInputStatus(voiceJob==null?0:voiceJob.request,voiceJob==null?"off":voiceJob.phase,"");return;}
        if(command=="voicePackCancel"){if(voiceInstall!=null)voiceInstall.Cancel();return;}
        if(command=="voicePackInstall"){if(!incognito){WireVoiceGuard();InstallVoicePack(a.ContainsKey("import")&&a["import"] is bool&&(bool)a["import"]);}return;}
        if(command=="voiceInputStop"){StopVoiceInput("Микрофон выключен.");return;}
        if(command!="voiceInputStart")return;
        int request=Number(a,"request");
        string mode=a.ContainsKey("mode")?Convert.ToString(a["mode"]):"";
        if(request<=0||!new[]{"address","home","chat","wake"}.Contains(mode))return;
        if(!VoiceAllowed()||VoiceOutputBusy()){VoiceInputStatus(request,"off","Голосовой ввод недоступен в этом режиме или во время озвучки.");return;}
        if(voiceInstall!=null||voiceJob!=null){VoiceInputStatus(request,"off","Сначала остановите текущий голосовой ввод.");return;}
        if(!VoicePackPresent()){VoiceInputStatus(request,"off","Сначала установите локальную модель распознавания.");return;}
        WireVoiceGuard();
        var job=new VoiceJob{request=request,mode=mode};
        voiceJob=job;
        VoiceInputStatus(request,"starting","Запуск локального распознавания…");
        Task.Run(()=>RunVoiceInput(job,VoicePackRoot));
    }
    void VoicePost(VoiceJob job,Action action){
        if(IsDisposed||Disposing||!IsHandleCreated)return;
        try{BeginInvoke(new Action(()=>{if(Object.ReferenceEquals(voiceJob,job)&&!job.stop.IsCancellationRequested&&VoiceAllowed())action();}));}
        catch(InvalidOperationException){}
    }
    void VoiceFinish(VoiceJob job,string detail){
        if(IsDisposed||Disposing||!IsHandleCreated){job.stop.Dispose();return;}
        try{BeginInvoke(new Action(()=>{
            if(Object.ReferenceEquals(voiceJob,job)){voiceJob=null;VoiceInputStatus(job.request,"off",detail);}
            job.stop.Dispose();
        }));}catch(InvalidOperationException){job.stop.Dispose();}
    }
    void VoicePhase(VoiceJob job,string phase,string text){VoicePost(job,()=>{job.phase=phase;VoiceInputStatus(job.request,phase,text);});}
    // The compact Russian model can clip the end of the spoken product name.
    // Normalize only these exact direct wake commands; never alter dictation
    // or other utterances, and keep the existing safe Bumper action router.
    static string VoiceCommandText(string text,string mode){
        return mode=="command"&&(text=="открой юту"||text=="открой ютюб")?"открой ютуб":text;
    }
    void VoiceText(VoiceJob job,string text,string mode){VoicePost(job,()=>{if(!VoiceOutputBusy())Send("voiceInputResult",new{request=job.request,mode,text=VoiceCommandText(text,mode)});});}
    static string VoiceResult(string source,bool wake){
        try{
            var json=new JavaScriptSerializer();var data=json.DeserializeObject(source) as Dictionary<string,object>;
            if(data==null||!data.ContainsKey("text"))return "";
            string text=(Convert.ToString(data["text"])??"").Trim().ToLowerInvariant();
            if(text.Length==0||text.Length>1000||text.Any(Char.IsControl))return "";
            if(!wake)return text;
            if(text!="гоша слушай"||!data.ContainsKey("result"))return "";
            var words=data["result"] as object[];
            if(words==null||words.Length!=2)return "";
            foreach(var item in words){
                var word=item as Dictionary<string,object>;if(word==null||!word.ContainsKey("conf")||Convert.ToDouble(word["conf"])<0.72)return "";
            }
            return text;
        }catch(Exception){return "";}
    }

    // Load only the pinned native Vosk runtime from its verified explicit path.
    // DLL search is restricted to that runtime directory and System32.
    sealed class VoiceVosk:IDisposable {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr lib,string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr lib);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern uint GetShortPathName(string path,StringBuilder output,uint size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr ModelNew(byte[] path);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Free(IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr RecognizerNew(IntPtr model,float rate);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr RecognizerGrammar(IntPtr model,float rate,byte[] grammar);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Accept(IntPtr recognizer,IntPtr data,int bytes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Result(IntPtr recognizer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetWords(IntPtr recognizer,int enabled);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetLog(int level);
        IntPtr lib,model,recognizer;
        readonly Free freeModel,freeRecognizer;
        readonly RecognizerNew createRecognizer;
        readonly RecognizerGrammar grammarRecognizer;
        readonly Accept accept;
        readonly Result result,final;
        readonly SetWords words;
        T Resolve<T>(string name) where T:class{
            var proc=GetProcAddress(lib,name);if(proc==IntPtr.Zero)throw new IOException();
            return Marshal.GetDelegateForFunctionPointer(proc,typeof(T)) as T;
        }
        static byte[] Cstr(string text,Encoding encoding){return encoding.GetBytes(text+"\0");}
        static string Utf8(IntPtr p){
            if(p==IntPtr.Zero)return "";
            int length=0;while(length<262144&&Marshal.ReadByte(p,length)!=0)length++;
            if(length>=262144)return "";
            var b=new byte[length];Marshal.Copy(p,b,0,length);return Encoding.UTF8.GetString(b);
        }
        public VoiceVosk(string folder){
            lib=LoadLibraryEx(Path.Combine(folder,"bin","libvosk.dll"),IntPtr.Zero,0x00000100|0x00000800);
            if(lib==IntPtr.Zero)throw new IOException();
            try{
                freeModel=Resolve<Free>("vosk_model_free");freeRecognizer=Resolve<Free>("vosk_recognizer_free");
                createRecognizer=Resolve<RecognizerNew>("vosk_recognizer_new");
                grammarRecognizer=Resolve<RecognizerGrammar>("vosk_recognizer_new_grm");
                accept=Resolve<Accept>("vosk_recognizer_accept_waveform");result=Resolve<Result>("vosk_recognizer_result");
                final=Resolve<Result>("vosk_recognizer_final_result");words=Resolve<SetWords>("vosk_recognizer_set_words");
                Resolve<SetLog>("vosk_set_log_level")(-1);
                string modelPath=Path.Combine(folder,"model");
                var shortPath=new StringBuilder(1024);
                uint n=GetShortPathName(modelPath,shortPath,(uint)shortPath.Capacity);
                if(n>0&&n<shortPath.Capacity)modelPath=shortPath.ToString();
                var newModel=Resolve<ModelNew>("vosk_model_new");
                model=newModel(Cstr(modelPath,Encoding.UTF8));
                if(model==IntPtr.Zero&&Encoding.Default.GetString(Encoding.Default.GetBytes(modelPath))==modelPath)model=newModel(Cstr(modelPath,Encoding.Default));
                if(model==IntPtr.Zero)throw new IOException();
            }catch{Dispose();throw;}
        }
        public void Start(bool wake){
            if(recognizer!=IntPtr.Zero){freeRecognizer(recognizer);recognizer=IntPtr.Zero;}
            recognizer=wake?grammarRecognizer(model,16000f,Cstr("[\"гоша слушай\",\"[unk]\"]",Encoding.UTF8)):createRecognizer(model,16000f);
            if(recognizer==IntPtr.Zero)throw new IOException();
            words(recognizer,1);
        }
        public string Feed(IntPtr samples,int length){
            int state=accept(recognizer,samples,length);
            if(state<0)throw new IOException();
            return state!=0?Utf8(result(recognizer)):"";
        }
        public string Final(){return Utf8(final(recognizer));}
        public void Dispose(){
            if(recognizer!=IntPtr.Zero&&freeRecognizer!=null){freeRecognizer(recognizer);recognizer=IntPtr.Zero;}
            if(model!=IntPtr.Zero&&freeModel!=null){freeModel(model);model=IntPtr.Zero;}
            if(lib!=IntPtr.Zero){FreeLibrary(lib);lib=IntPtr.Zero;}
        }
    }

    // PCM16 mono, 16kHz, 4 x 100ms input buffers. Event-based capture avoids
    // callbacks that might deadlock the WinMM driver. No audio is saved.
    sealed class VoiceMic:IDisposable {
        [StructLayout(LayoutKind.Sequential,Pack=2)] struct Format {public ushort tag,channels;public uint rate,average;public ushort align,bits,extra;}
        [StructLayout(LayoutKind.Sequential)] struct Header {public IntPtr data;public uint length,recorded;public IntPtr user;public uint flags,loops;public IntPtr next,reserved;}
        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr h,UIntPtr id,ref Format format,IntPtr callback,IntPtr instance,uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr h,IntPtr p,uint size);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr h);
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        readonly List<IntPtr> headers=new List<IntPtr>();
        readonly HashSet<IntPtr> prepared=new HashSet<IntPtr>();
        readonly uint size=(uint)Marshal.SizeOf(typeof(Header));
        IntPtr handle;
        static void Check(uint code){if(code!=0)throw new IOException("Microphone unavailable.");}
        public VoiceMic(){
            try{
                var fmt=new Format{tag=1,channels=1,rate=16000,average=32000,align=2,bits=16};
                Check(waveInOpen(out handle,new UIntPtr(0xffffffffu),ref fmt,signal.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x00050000));
                for(int i=0;i<4;i++){
                    var data=Marshal.AllocHGlobal(3200);IntPtr header=IntPtr.Zero;
                    try{
                        header=Marshal.AllocHGlobal((int)size);
                        Marshal.StructureToPtr(new Header{data=data,length=3200},header,false);
                    }catch{Marshal.FreeHGlobal(data);if(header!=IntPtr.Zero)Marshal.FreeHGlobal(header);throw;}
                    headers.Add(header);
                    Check(waveInPrepareHeader(handle,header,size));prepared.Add(header);
                    Check(waveInAddBuffer(handle,header,size));
                }
                Check(waveInStart(handle));
            }catch{Dispose();throw;}
        }
        public void Read(CancellationToken cancel,Action<IntPtr,int> frame){
            signal.WaitOne(50);
            foreach(var ptr in headers){
                if(cancel.IsCancellationRequested)return;
                var h=(Header)Marshal.PtrToStructure(ptr,typeof(Header));
                if((h.flags&1)==0)continue;
                int bytes=(int)Math.Min(h.recorded,h.length);
                if(bytes>0)frame(h.data,bytes&~1);
                if(cancel.IsCancellationRequested)return;
                Check(waveInAddBuffer(handle,ptr,size));
            }
        }
        public void Dispose(){
            if(handle!=IntPtr.Zero){
                waveInReset(handle);
                foreach(var ptr in headers){
                    // Never free a buffer still held by a failing driver.
                    if(prepared.Contains(ptr)&&waveInUnprepareHeader(handle,ptr,size)!=0)continue;
                    var h=(Header)Marshal.PtrToStructure(ptr,typeof(Header));Marshal.FreeHGlobal(h.data);Marshal.FreeHGlobal(ptr);
                }
                headers.Clear();prepared.Clear();
                if(waveInClose(handle)==0){handle=IntPtr.Zero;signal.Dispose();}
            }else signal.Dispose();
        }
    }

    void RunVoiceInput(VoiceJob job,string root){
        string detail="";
        try{
            if(!VerifyVoicePack(root))throw new IOException("Локальная модель повреждена. Переустановите пакет.");
            job.stop.Token.ThrowIfCancellationRequested();
            using(var vosk=new VoiceVosk(root)){
                bool wake=job.mode=="wake";
                while(!job.stop.IsCancellationRequested){
                    while(job.outputBusy&&!job.stop.IsCancellationRequested){
                        VoicePhase(job,"paused","Микрофон выключен во время озвучки.");
                        if(job.stop.Token.WaitHandle.WaitOne(200))return;
                    }
                    job.stop.Token.ThrowIfCancellationRequested();
                    bool waiting=wake,paused=false;
                    string phrase="";
                    vosk.Start(waiting);
                    using(var mic=new VoiceMic()){
                        var timer=Stopwatch.StartNew();
                        long deadline=waiting?long.MaxValue:10000;
                        VoicePhase(job,waiting?"wake":"listen",waiting?"Жду фразу «Гоша, слушай».":"Говорите.");
                        while(!job.stop.IsCancellationRequested){
                            if(job.outputBusy){paused=true;phrase="";break;}
                            mic.Read(job.stop.Token,(data,count)=>{if(phrase.Length==0&&!job.outputBusy)phrase=VoiceResult(vosk.Feed(data,count),waiting);});
                            if(job.outputBusy){paused=true;phrase="";break;}
                            if(phrase.Length!=0){
                                if(waiting){
                                    waiting=false;phrase="";vosk.Start(false);deadline=timer.ElapsedMilliseconds+12000;
                                    VoicePhase(job,"command","Гоша слушает команду.");
                                }else{detail="Распознано.";break;}
                            }else if(timer.ElapsedMilliseconds>=deadline){
                                phrase=VoiceResult(vosk.Final(),false);
                                detail=phrase.Length==0?"Не расслышал. Попробуйте ещё раз.":"Распознано.";break;
                            }
                        }
                    }
                    if(job.stop.IsCancellationRequested)return;
                    if(paused&&!wake)return;
                    if(!paused&&phrase.Length!=0){
                        VoicePhase(job,"paused","Микрофон выключен. Выполняю команду.");
                        VoiceText(job,phrase,wake?"command":job.mode);
                    }
                    if(!wake)break;
                    // Close capture before dispatching a spoken command. Leave
                    // wake mode armed and reopen only after a short cooldown
                    // and after the output-voice guard reports silence.
                    VoicePhase(job,"paused",phrase.Length==0?"Возвращаюсь к ожиданию фразы.":"Микрофон на паузе.");
                    if(job.stop.Token.WaitHandle.WaitOne(1500))return;
                }
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){detail=ex is IOException&&ex.Message.StartsWith("Локальная",StringComparison.Ordinal)?"Локальная модель повреждена. Переустановите пакет.":"Не удалось подключить микрофон или локальный движок. Проверьте доступ Windows к микрофону.";}
        finally{VoiceFinish(job,detail);}
    }
}
