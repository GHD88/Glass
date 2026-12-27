#if TEST
using System;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task BumperSpeechFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();window.qaSpeech=[];window.chrome.webview.addEventListener('message',e=>{if(e.data.message==='bumperSpeechResult')qaSpeech.push(e.data.args)})");
        if(incognito){
            await Eval("host('bumperSpeechPlay',{request:-3500010,text:'synthetic',language:'en'})");
            await Task.Delay(300);await AssertUI("Private speech rejected","qaSpeech.some(x=>x.request===-3500010&&x.error)");
            Check("No speech in private mode",!BumperSpeechActive());Close();return;
        }
        string language;
        using(var s=new SpeechSynthesizer())language=s.GetInstalledVoices().First(v=>v.Enabled).VoiceInfo.Culture.TwoLetterISOLanguageName;
        bumperSpeechTestOutput=new MemoryStream();
        try{
            await Eval("host('bumperSpeechPlay',{request:-3500010,text:'Test. One two three.',language:"+json.Serialize(language)+"})");
            for(int i=0;i<150;i++){if(await Eval("qaSpeech.filter(x=>x.request===-3500010).length>=2")=="true")break;await Task.Delay(100);}
            await AssertUI("Native start and complete emitted","qaSpeech.filter(x=>x.request===-3500010).length>=2&&qaSpeech.filter(x=>x.request===-3500010).every(x=>!x.error)");
            Check("Installed Windows voice synthesized actual WAV without audio-device output",bumperSpeechTestOutput.ToArray().Length>1000);
            Check("Completed voice released",!BumperSpeechActive());
            await Eval("host('bumperSpeechPlay',{request:-3500011,text:'test',language:'invalid-not-language'})");
            await Task.Delay(200);await AssertUI("Invalid language denied","qaSpeech.some(x=>x.request===-3500011&&x.error)");
            await Eval("host('bumperSpeechPlay',{request:-3500012,text:'Test. '.repeat(400),language:"+json.Serialize(language)+"})");
            for(int i=0;i<50&&!BumperSpeechActive();i++)await Task.Delay(100);
            await Eval("host('bumperSpeechStop',{})");
            await Task.Delay(400);Check("Stop releases native voice",!BumperSpeechActive());
            await AssertUI("Stop reported","qaSpeech.some(x=>x.request===-3500012&&x.text)");
            Log("BUMPER SPEECH FIXTURE PASS");Close();
        }finally{StopBumperSpeech(false);bumperSpeechTestOutput.Dispose();bumperSpeechTestOutput=null;}
    }
}
#endif
