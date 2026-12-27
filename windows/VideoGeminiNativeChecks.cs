
#if TEST
using System;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Threading.Tasks;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task VideoGeminiNativeFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        GeminiStoreKey("fixture-video-native-key",false);
        var stub=new GeminiStub{Mode="video"};geminiTestClient=new HttpClient(stub);
        bumperOfflineOnly=false;
        try{

        string site="https://sample.invalid/video-translate.html";
        File.WriteAllText(Path.Combine(DeviceRoot,"video-translate.html"),"<title>Video translation fixture</title><style>body{margin:0}video{width:560px;height:340px}</style><video id='v' muted playsinline></video><canvas id='cv' width='320' height='180' style='display:none'></canvas>");
        await Eval("dismiss();window.qaV=createNewTab(true,'"+site+"')");
        int id=Int32.Parse(await Eval("qaV"));Page p=null;
        for(int i=0;i<100;i++){if(pages.TryGetValue(id,out p)&&p.loaded&&p.committed&&!p.loading)break;await Task.Delay(150);}
        Check("Video page loaded",p!=null&&p.committed&&!p.loading);
        var c=p.view.CoreWebView2;
        var create=@"(async()=>{const x=cv.getContext('2d');x.fillStyle='blue';x.fillRect(0,0,320,180);setInterval(()=>x.fillRect(0,0,320,180),100);
            const ac=window.fixtureAudio=new AudioContext(),osc=ac.createOscillator(),gain=ac.createGain(),dest=ac.createMediaStreamDestination();gain.gain.value=.15;osc.connect(gain);gain.connect(dest);osc.start();await ac.resume();
            const stream=new MediaStream([...cv.captureStream(10).getVideoTracks(),...dest.stream.getAudioTracks()]);
            v.srcObject=stream;v.volume=.8;await v.play();const t=v.addTextTrack('captions','English','en');t.mode='showing';const now=v.currentTime;
            t.addCue(new VTTCue(now,now+45,'Good morning'));t.addCue(new VTTCue(now+45,now+95,'We test a video'));return true})()";
        var setup=await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=create,awaitPromise=true,returnByValue=true,userGesture=true}));
        Check("Synthetic video/audio stream and captions created",setup.Contains("\"value\":true"));
        // A test-only Gemini transport receives synthetic speech from a local TTS source.
        byte[] speechWav;
        using(var audio=new MemoryStream())using(var synth=new SpeechSynthesizer()){
            var english=synth.GetInstalledVoices().First(x=>x.Enabled&&x.VoiceInfo.Culture.Name.StartsWith("en"));
            synth.SelectVoice(english.VoiceInfo.Name);synth.SetOutputToWaveStream(audio);
            synth.Speak("Good morning. This is a new synthetic video fixture. Good morning.");
            speechWav=audio.ToArray();
        }
        var speechScript="(async()=>{const a=fixtureAudio,buf=Uint8Array.from(atob('"+Convert.ToBase64String(speechWav)+"'),c=>c.charCodeAt(0)).buffer;const source=a.createBufferSource(),dest=a.createMediaStreamDestination();source.buffer=await a.decodeAudioData(buf);source.loop=true;source.connect(dest);source.start();v.srcObject=new MediaStream([...cv.captureStream(10).getVideoTracks(),...dest.stream.getAudioTracks()]);await v.play();return true})()";
        await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=speechScript,awaitPromise=true,returnByValue=true,userGesture=true}));
        await Eval("glassCommand.action('gVideoTranslate','')");
        await WaitBackground("!!$('videoTrack')&&[...$('videoTrack').options].some(o=>o.value==='gemini')");
        await Eval("$('videoTrack').value='gemini';$('videoTrack').dispatchEvent(new Event('change'));$('videoConsent').checked=true;$('videoConsent').dispatchEvent(new Event('change'));$('videoGeminiCheck').click()");
        await WaitBackground("$('videoGeminiModel').value==='gemini-fixture'");
        await AssertUI("Cloud model listing does not upload audio; unchecked consent blocks start","$('videoStart').disabled&&!$('videoGeminiConsent').checked");
        Check("No audio request before consent",stub.AudioCalls==0);
        await Eval("$('videoGeminiConsent').checked=true;$('videoGeminiConsent').dispatchEvent(new Event('change'))");
        await AssertUI("Cloud audio consent enables start","!$('videoStart').disabled");
        await Eval("$('videoStart').click()");
        for(int i=0;i<220;i++){if(videoJob!=null&&videoJob.gemini&&videoJob.countSpoken>0)break;await Task.Delay(150);}
        var cloud=videoJob;
        Check("Synthetic speech reaches actual native Gemini transport and flows to local dubbing",cloud!=null&&cloud.gemini&&cloud.countSpoken>0&&stub.AudioCalls>0&&stub.ValidAudio&&cloud.cache.ContainsKey("Good morning")&&cloud.cache["Good morning"]=="Доброе утро");
        await c.ExecuteScriptAsync("v.pause()");
        for(int i=0;i<30&&videoJob!=null;i++)await Task.Delay(100);
        Check("Cloud pause stops and cancels session",videoJob==null&&cloud.cancel.IsCancellationRequested);
        int calls=stub.AudioCalls;await Task.Delay(350);
        Check("No late upload after pause",stub.AudioCalls==calls);
        bumperOfflineOnly=true;
        await Eval("dismiss();glassCommand.action('gVideoTranslate','')");
        await WaitBackground("!!$('videoTrack')");
        await AssertUI("Offline hides Gemini and disables internet translation","![...$('videoTrack').options].some(o=>o.value==='gemini')&&$('videoTranslate').disabled");
        bumperOfflineOnly=false;
        int recognizers=VideoRecognizers().Length;
        if(recognizers==0){Log("No installed Windows recognizer; recognition engine itself not tested (gated).");}
        else Log("Installed recognizers detected; real speech recognition accuracy not measured in fixture.");
        Log("GEMINI VIDEO NATIVE FIXTURE PASS");Close();
        }finally{StopVideoAll();GeminiRemoveKey();geminiTestClient.Dispose();geminiTestClient=null;}
    }
}
#endif
