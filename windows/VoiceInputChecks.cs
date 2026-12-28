#if TEST
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task VoiceInputFixture(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Exact wake phrase accepted only with confident words",VoiceResult("{\"text\":\"гоша слушай\",\"result\":[{\"conf\":0.91},{\"conf\":0.94}]}",true)=="гоша слушай");
        Check("Unrelated or low-confidence words cannot trigger wake",VoiceResult("{\"text\":\"гоша слушай\",\"result\":[{\"conf\":0.4},{\"conf\":0.95}]}",true)==""&&VoiceResult("{\"text\":\"слушай\",\"result\":[{\"conf\":0.99}]}",true)=="");
        Check("Raw command bounded",VoiceResult("{\"text\":\"открой ютуб\"}",false)=="открой ютуб");
        Check("Only exact direct wake aliases are normalized",VoiceCommandText("открой юту","command")=="открой ютуб"&&VoiceCommandText("открой ютюб","command")=="открой ютуб"&&VoiceCommandText("открой юту","home")=="открой юту"&&VoiceCommandText("найди открой юту","command")=="найди открой юту"&&VoiceCommandText("открой юту канал","command")=="открой юту канал");
        Check("No mic running on startup",voiceJob==null);
        // UI receives synthetic recognition results via the same adapter; do
        // not call a real microphone device here or access any personal audio.
        await Eval("dismiss();act('home');window.qaVoiceHost=host;window.qaVoiceCalls=[];host=function(m,a){if(typeof m==='string'&&(m.startsWith('voiceInput')||m.startsWith('voiceWake')||m.startsWith('voicePack')||m.startsWith('bumperSpeech'))){qaVoiceCalls.push({m,a});return;}qaVoiceHost(m,a)};glassVoice.event('voiceInputState',{request:0,phase:'off',available:true,wake:false,installing:false,mode:''});glassVoice.render()");
        await AssertUI("Home mic visible, ongoing microphone badge off by default","document.querySelector('[data-voice-action=home]').offsetWidth>0&&$('glassVoiceIndicator').hidden");
        await Eval("document.querySelector('[data-voice-action=home]').click();window.qaVoiceRequest=qaVoiceCalls.at(-1).a.request");
        await AssertUI("Explicit mic click requests home mode and displays indicator","qaVoiceCalls.at(-1).m==='voiceInputStart'&&qaVoiceCalls.at(-1).a.mode==='home'&&!$('glassVoiceIndicator').hidden");
        await Eval("glassVoice.event('voiceInputResult',{request:qaVoiceRequest+100,mode:'home',text:'неверно'});");
        await AssertUI("Stale vocal result ignored","$('query').value!=='неверно'");
        await Eval("glassVoice.event('voiceInputResult',{request:qaVoiceRequest,mode:'home',text:'голосовой тест'});glassVoice.event('voiceInputState',{request:qaVoiceRequest,phase:'off',available:true,wake:false,installing:false,mode:''});");
        await AssertUI("Transcript placed in search field without automatic network submission","$('query').value==='голосовой тест'&&active().home&&$('glassVoiceIndicator').hidden");
        await Eval("glassBumper.open();window.qaBeforeVoice=tabs.size;$('voiceWakeSwitch').click();window.qaWakeRequest=qaVoiceCalls.at(-1).a.request;glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'wake',available:true,wake:true,installing:false,mode:'wake',cycle:0});");
        await AssertUI("Visible activation switch and background status","qaVoiceCalls.at(-1).m==='voiceInputStart'&&qaVoiceCalls.at(-1).a.mode==='wake'&&$('glassVoiceIndicator').classList.contains('recording')&&$('voiceWakeSwitch').getAttribute('aria-checked')==='true'");
        await Eval("glassVoice.event('voiceInputState',{request:0,phase:'off',available:true,wake:false,installing:false,mode:''});");
        await AssertUI("Delayed startup status cannot retire active wake request","$('glassVoiceIndicator').classList.contains('recording')");
        await Eval("hideAssistant(false,true);$('glassVoiceIndicator').click()");
        await AssertUI("Background badge opens chat and highlights toggle, not stop","viewMode==='bumper'&&!$('side').hidden&&$('voiceWakeSwitch').classList.contains('voiceAttention')&&!qaVoiceCalls.some(c=>c.m==='voiceInputStop')");
        await Eval("hideAssistant(false,true);window.qaBeforeWakeTurn=$('side').hidden;glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'waking',available:true,wake:true,installing:false,mode:'wake',cycle:1});glassVoice.event('voiceInputWake',{request:qaWakeRequest,cycle:1});");
        await AssertUI("Wake phrase opens chat and acknowledges before any command","qaBeforeWakeTurn&&!$('side').hidden&&viewMode==='bumper'&&qaVoiceCalls.some(c=>c.m==='voiceWakeReady'&&c.a.cycle===1)&&!qaVoiceCalls.some(c=>c.m==='bumperSpeechPlay')");
        await Eval("glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'command',available:true,wake:true,installing:false,mode:'wake',cycle:1});glassVoice.event('voiceInputResult',{request:qaWakeRequest,mode:'command',cycle:99,text:'новая вкладка'});");
        await AssertUI("Wrong wake cycle cannot execute a command","tabs.size===qaBeforeVoice");
        await Eval("glassVoice.event('voiceInputResult',{request:qaWakeRequest,mode:'command',cycle:1,text:'что такое ютуб'});");
        await AssertUI("One spoken answer for the wake turn; native audio mocked","qaVoiceCalls.filter(c=>c.m==='bumperSpeechPlay').length===1");
        await Eval("glassBumper.handle('что такое ютуб',true);");
        await AssertUI("Typed follow-up does not speak automatically","qaVoiceCalls.filter(c=>c.m==='bumperSpeechPlay').length===1");
        await Eval("glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'wake',available:true,wake:true,installing:false,mode:'wake',cycle:1});glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'waking',available:true,wake:true,installing:false,mode:'wake',cycle:2});glassVoice.event('voiceInputWake',{request:qaWakeRequest,cycle:2});");
        await Eval("glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'command',available:true,wake:true,installing:false,mode:'wake',cycle:2});glassVoice.event('voiceInputResult',{request:qaWakeRequest,mode:'command',cycle:2,text:'новая вкладка'});");
        await AssertUI("Spoken navigation executes and confirms aloud without disarming wake","tabs.size===qaBeforeVoice+1&&qaVoiceCalls.filter(c=>c.m==='bumperSpeechPlay').length===2&&!qaVoiceCalls.some(c=>c.m==='voiceInputStop')");
        await Eval("$('glassVoiceIndicator').click();$('voiceWakeSwitch').click();glassVoice.event('voiceInputState',{request:qaWakeRequest,phase:'off',available:true,wake:false,installing:false,mode:''});host=qaVoiceHost");
        await AssertUI("Explicit activation toggle stops voice","$('glassVoiceIndicator').hidden&&qaVoiceCalls.some(c=>c.m==='voiceInputStop')");
        Check("Synthetic UI fixture never opened microphone",voiceJob==null);
        // No real capture, no live profile: exercise the native background
        // policy and tray lifecycle with an inert job on disposable TEST shell.
        WireVoiceGuard();
        Check("Session-lock subscription available",WireVoiceSession());
        Check("Native wake indicator starts explicitly",StartWakeIndicator());
        var fake=new VoiceJob{request=777,mode="wake",phase="wake"};voiceJob=fake;
        try{
            Check("Background wake owns explicit visible tray indicator",VoiceBackgroundAllowed()&&voiceWakeTray.Visible);
            Frame.WindowState=System.Windows.Forms.FormWindowState.Minimized;await Task.Delay(350);
            Check("Minimized ordinary window retains background wake without manual capture",FrameIconic()&&VoiceBackgroundAllowed()&&!VoiceAllowed()&&!fake.stop.IsCancellationRequested);
            RestoreTrayBackground(true);await Task.Delay(500);
            Check("Ordinary window restores without enabling capture",!FrameIconic()&&VoiceBackgroundAllowed());
            VoiceSessionChanged(this,new Microsoft.Win32.SessionSwitchEventArgs(Microsoft.Win32.SessionSwitchReason.SessionLock));
            Check("Session lock cancels inert wake job immediately",fake.stop.IsCancellationRequested);
        }finally{
            voiceJob=null;fake.stop.Dispose();fake.wakeAck.Dispose();DisposeWakeIndicator();
        }
        Check("Native indicator removed; no jobs on exit",voiceWakeTray==null&&wakeOwner==null&&voiceJob==null);
        string pack=Environment.GetEnvironmentVariable("GOSHA_QA_STT_PACK");
        string wav=Environment.GetEnvironmentVariable("GOSHA_QA_WAKE_WAV");
        string commandWav=Environment.GetEnvironmentVariable("GOSHA_QA_COMMAND_WAV");
        if(!String.IsNullOrEmpty(pack)&&!String.IsNullOrEmpty(wav)){
            Check("Exact optional model and runtime manifest verified",VerifyVoicePack(pack));
            var pcm=VoiceFixturePcm(wav);
            using(var vosk=new VoiceVosk(pack)){
                vosk.Start(true);
                string text="";
                var data=Marshal.AllocHGlobal(3200);
                try{
                    for(int i=0;i<pcm.Length;i+=3200){
                        int n=Math.Min(3200,pcm.Length-i);Marshal.Copy(pcm,i,data,n);
                        string decoded=VoiceResult(vosk.Feed(data,n),true);
                        if(decoded.Length>0)text=decoded;
                    }
                    string tail=VoiceResult(vosk.Final(),true);if(tail.Length>0)text=tail;
                }finally{Marshal.FreeHGlobal(data);}
                Check("Synthetic local WAV recognizes wake phrase",text=="гоша слушай");
                if(!String.IsNullOrEmpty(commandWav)){
                    vosk.Start(false);text="";
                    pcm=VoiceFixturePcm(commandWav);data=Marshal.AllocHGlobal(3200);
                    try{
                        for(int i=0;i<pcm.Length;i+=3200){
                            int n=Math.Min(3200,pcm.Length-i);Marshal.Copy(pcm,i,data,n);
                            string decoded=VoiceResult(vosk.Feed(data,n),false);
                            if(decoded.Length>0)text=decoded;
                        }
                        string last=VoiceResult(vosk.Final(),false);if(last.Length>0)text=last;
                    }finally{Marshal.FreeHGlobal(data);}
                    string recognized=VoiceCommandText(text,"command");
                    Check("Synthetic local command recognized and normalized",recognized=="открой ютуб"||recognized=="открой ютьюб");
                    Check("Manual recognition remains unchanged",VoiceCommandText(text,"chat")==text);
                    await AssertUI("Recognized YouTube command routes to its fixed HTTPS destination","glassBumper.parse("+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(recognized)+",glassBumper.name()).uri==='https://www.youtube.com/'");
                }
            }
        }else Log("Synthetic PCM decoder optional: no model/WAV fixture supplied; real mic not exercised.");
        Log("VOICE INPUT FIXTURE PASS");Close();
    }
    static byte[] VoiceFixturePcm(string path){
        byte[] file=File.ReadAllBytes(path);
        if(file.Length<44||file.Length>4000000||Encoding.ASCII.GetString(file,0,4)!="RIFF"||Encoding.ASCII.GetString(file,8,4)!="WAVE")throw new IOException();
        int rate=0,channels=0,bits=0,start=0,length=0;
        for(int p=12;p+8<=file.Length;){
            string chunk=Encoding.ASCII.GetString(file,p,4);
            int bytes=BitConverter.ToInt32(file,p+4);p+=8;
            if(bytes<0||bytes>file.Length-p)throw new IOException();
            if(chunk=="fmt "&&bytes>=16){
                if(BitConverter.ToInt16(file,p)!=1)throw new IOException();
                channels=BitConverter.ToInt16(file,p+2);rate=BitConverter.ToInt32(file,p+4);bits=BitConverter.ToInt16(file,p+14);
            }else if(chunk=="data"){start=p;length=bytes;break;}
            p+=bytes+(bytes&1);
        }
        if(channels!=1||bits!=16||rate<8000||rate>48000||length==0)throw new IOException();
        int samples=length/2,n=(int)((long)samples*16000/rate);
        byte[] pcm=new byte[(n+16000)*2]; // trailing silence to trigger final segmentation
        for(int i=0;i<n;i++){
            double x=(double)i*rate/16000;int a=(int)x,b=Math.Min(samples-1,a+1);
            short v=(short)(BitConverter.ToInt16(file,start+2*a)*(1-(x-a))+BitConverter.ToInt16(file,start+2*b)*(x-a));
            pcm[i*2]=(byte)v;pcm[i*2+1]=(byte)(v>>8);
        }
        return pcm;
    }
}
#endif
