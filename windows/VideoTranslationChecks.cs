
#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task VideoTranslateFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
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
        await Eval("glassCommand.action('gVideoTranslate','')");
        await WaitBackground("!!$('videoTrack')&&$('videoTrack').options.length>0");
        await AssertUI("Detected real caption track","$('videoTrack').options[0].textContent.includes('English')");
        await AssertUI("Translation needs explicit per-video consent","$('videoStart').disabled&&!$('videoConsent').checked");
        await Eval("$('videoConsent').checked=true;$('videoConsent').dispatchEvent(new Event('change'));$('videoVoice').checked=!$('videoVoice').disabled;$('videoVoice').dispatchEvent(new Event('change'));$('videoDuck').checked=!$('videoDuck').disabled;$('videoDuck').dispatchEvent(new Event('change'))");
        await AssertUI("Consent enables confirmed start","!$('videoStart').disabled");
        bool tts=VideoVoices().Any();
        await AssertUI("Installed Russian voice is selectable","!$('videoVoice').disabled");
        await Eval("$('videoStart').click()");
        for(int i=0;i<160;i++){if(videoJob!=null&&videoJob.cache.ContainsKey("Good morning")&&videoJob.countSpoken>0)break;await Task.Delay(150);}
        var j=videoJob;
        Log("Final shell status "+await Eval("$('videoTranslateStatus')?.textContent||''"));
        Log("Final DOM "+await c.ExecuteScriptAsync("({playing:!v.paused,time:v.currentTime,session:!!window.__glassVideoSession,shown:window.__glassVideoSession?.shown,track:v.textTracks[0].mode,cues:v.textTracks[0].cues?.length,active:v.textTracks[0].activeCues?.length})"));
        Log("Final job "+(j==null?"null":"cache="+j.cache.Count+" spoken="+j.countSpoken+" current="+CurrentVideoJob(j)));
        Check("Actual caption translation path and deterministic test provider",j!=null&&j.cache.ContainsKey("Good morning")&&j.cache["Good morning"]=="Доброе утро");
        Check("Native local TTS invoked",j!=null&&j.countSpoken>0&&j.synth!=null&&j.testSpeech!=null);
        for(int i=0;i<30&&j.testSpeech.Length<=44;i++)await Task.Delay(150);
        Check("Speech synthesizer produced real WAV audio in memory",j.testSpeech.Length>44);
        Check("Translated caption rendered on actual video",await c.ExecuteScriptAsync("window.__glassVideoSession?.shown.includes('Доброе утро')")=="true");
        Check("Explicit volume duck and hidden selected original track",await c.ExecuteScriptAsync("Math.abs(v.volume-.192)<.01&&v.textTracks[0].mode==='hidden'")=="true");
        await Eval("dismiss()");
        await c.ExecuteScriptAsync("v.pause()");
        await Task.Delay(600);
        Check("Pause cancels speech and video overlay",j.spoken==""&&await c.ExecuteScriptAsync("window.__glassVideoSession?.shown===''")=="true");
        await c.ExecuteScriptAsync("v.play()");
        await Eval("glassCommand.action('gVideoTranslate','')");
        await WaitBackground("!$('videoLiveTools').hidden&&!$('videoTranscript').disabled");
        await Eval("$('videoTranscript').click()");
        await Task.Delay(400);Log("Transcript status "+await Eval("$('videoTranscriptRows')?.textContent||''"));Log("Transcript native job "+(videoJob==null?"null":CurrentVideoJob(videoJob).ToString()));
        await WaitBackground("document.querySelectorAll('.videoTranscriptList>div').length===2");
        await AssertUI("Transcript contains actual timestamped text","$('videoTranscriptRows').textContent.includes('Good morning')&&$('videoTranscriptRows').textContent.includes('We test a video')");
        await Eval("dismiss();createNewTab(true)");
        for(int i=0;i<30&&videoJob!=null;i++)await Task.Delay(100);
        Check("Tab switch stops active translation",videoJob==null);
        for(int i=0;i<30;i++){if(await c.ExecuteScriptAsync("!window.__glassVideoSession&&Math.abs(v.volume-.8)<.001&&v.textTracks[0].mode==='showing'")=="true")break;await Task.Delay(100);}
        Check("Stop restores original volume and track mode",await c.ExecuteScriptAsync("!window.__glassVideoSession&&Math.abs(v.volume-.8)<.001&&v.textTracks[0].mode==='showing'")=="true");
        await Eval("switchToTab(qaV)");
        await Task.Delay(300);
        var probe=new VideoJob{page=p,navigation=p.navigation,uri=site,id=Guid.NewGuid().ToString("N"),asr=true,language="en"};
        videoJob=probe;
        string capture=await StartVideoDOM(probe,0,-1,false);
        Check("Selected media element capture starts (not microphone/system)",capture=="ready");
        await Task.Delay(5600);
        var state=await SampleVideo(probe);
        Check("Actual local PCM chunk is bounded in memory",state!=null&&state.chunk!=null&&Convert.FromBase64String(state.chunk.pcm).Length==160000);
        Check("Actual synthetic audio samples captured",Convert.FromBase64String(state.chunk.pcm).Any(x=>x!=0));
        EndVideo(probe,"Fixture capture stopped");
        await Task.Delay(250);
        Check("Capture cleanup removes session",await c.ExecuteScriptAsync("!window.__glassVideoSession")=="true");
        int recognizers=VideoRecognizers().Length;
        if(recognizers==0){Log("No installed Windows recognizer; recognition engine itself not tested (gated).");}
        else Log("Installed recognizers detected; real speech recognition accuracy not measured in fixture.");
        Log("Video translation fixture done");Close();
    }
}
#endif
