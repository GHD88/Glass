#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task BumperSpeechFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();window.qaSpeech=[];window.chrome.webview.addEventListener('message',e=>{if(e.data.message==='bumperSpeechResult')qaSpeech.push(e.data.args)})");
        if(incognito){await Eval("host('bumperSpeechPlay',{request:-3500010,text:'synthetic',language:'ru'})");await Task.Delay(300);await AssertUI("Private speech rejected","qaSpeech.some(x=>x.request===-3500010&&x.error)");Check("No speech in private mode",!BumperSpeechActive());Close();return;}
        var source=Environment.GetEnvironmentVariable("GOSHA_QA_VOICE_PACK");
        if(!String.IsNullOrEmpty(source)&&Directory.Exists(source)){
            Directory.CreateDirectory(GoshaVoiceRoot);
            foreach(var file in Directory.GetFiles(source,"*",SearchOption.AllDirectories)){
                var relative=file.Substring(source.TrimEnd(Path.DirectorySeparatorChar).Length+1);var dest=Path.Combine(GoshaVoiceRoot,relative);Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(file,dest,true);
            }
        }
        Check("Pinned local pack is present",GoshaVoiceReady());
        bumperSpeechTestOutput=new MemoryStream();
        try{
            await Eval("host('bumperSpeechPlay',{request:-3500010,text:'Привет. Я Гоша Бампер.',language:'ru-RU'})");
            for(int i=0;i<300;i++){if(await Eval("qaSpeech.filter(x=>x.request===-3500010).length>=2")=="true")break;await Task.Delay(100);}
            await AssertUI("Native start and complete emitted","qaSpeech.filter(x=>x.request===-3500010).length>=2&&qaSpeech.filter(x=>x.request===-3500010).every(x=>!x.error)");
            Check("Piper produced actual WAV without audio-device output",bumperSpeechTestOutput.Length>22050);
            Check("Completed voice released",!BumperSpeechActive());
            await Eval("host('bumperSpeechPlay',{request:-3500011,text:'test',language:'invalid-not-language'})");await Task.Delay(200);await AssertUI("Invalid language denied","qaSpeech.some(x=>x.request===-3500011&&x.error)");
            await Eval("host('bumperSpeechPlay',{request:-3500012,text:'Проверка. '.repeat(400),language:'ru-RU'})");for(int i=0;i<50&&!BumperSpeechActive();i++)await Task.Delay(100);
            await Eval("host('bumperSpeechStop',{})");await Task.Delay(500);Check("Stop releases native voice",!BumperSpeechActive());await AssertUI("Stop reported","qaSpeech.some(x=>x.request===-3500012&&x.text)");
            Log("GOSHA LOCAL VOICE FIXTURE PASS");Close();
        }finally{StopBumperSpeech(false);bumperSpeechTestOutput.Dispose();bumperSpeechTestOutput=null;}
    }
}
#endif
