using System;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    SpeechSynthesizer bumperSpeech;
    int bumperSpeechRequest;
    bool bumperSpeechCloseWired;
#if TEST
    MemoryStream bumperSpeechTestOutput;
#endif
    partial void BumperCheckVideo(ref bool busy);
    partial void BumperCheckVideo(ref bool busy){busy=videoJob!=null&&videoJob.voice;}
    bool BumperSpeechActive(){return bumperSpeech!=null;}
    void StopBumperSpeech(bool notify){
        var s=bumperSpeech;int request=bumperSpeechRequest;
        bumperSpeech=null;bumperSpeechRequest=0;
        if(s!=null){try{s.SpeakAsyncCancelAll();}catch{}try{s.Dispose();}catch{}}
        if(notify&&request!=0)Send("bumperSpeechResult",new {request,text="Озвучка остановлена."});
    }
    void BumperSpeechCommand(string command,Args a) {
        if(command=="bumperSpeechStop"){StopBumperSpeech(true);return;}
        if(command!="bumperSpeechPlay")return;
        int request=Number(a,"request");
        if(!GatewayRequestId(request))return;
        if(incognito){Send("bumperSpeechResult",new {request,error="Озвучка агента недоступна в инкогнито."});return;}
        string text,language;
        if(!GatewayArg(a,"text",10000,out text)||String.IsNullOrWhiteSpace(text)||
            !GatewayArg(a,"language",16,out language)||!Regex.IsMatch(language,@"^[A-Za-z]{2,3}(-[A-Za-z]{2,4})?$")) {
            Send("bumperSpeechResult",new {request,error="Проверьте язык и текст озвучки."});return;
        }
        bool videoBusy=false;BumperCheckVideo(ref videoBusy);
        if(videoBusy){Send("bumperSpeechResult",new {request,error="Остановите озвучку видео, затем включите чтение ответа."});return;}
        StopBumperSpeech(false);
        SpeechSynthesizer synth=null;
        try{
            synth=new SpeechSynthesizer();
            string primary=language.Split('-')[0];
            var voice=synth.GetInstalledVoices()
                .Where(x=>x.Enabled&&String.Equals(x.VoiceInfo.Culture.TwoLetterISOLanguageName,primary,StringComparison.OrdinalIgnoreCase))
                .OrderBy(x=>String.Equals(x.VoiceInfo.Culture.Name,language,StringComparison.OrdinalIgnoreCase)?0:1).FirstOrDefault();
            if(voice==null){
                synth.Dispose();Send("bumperSpeechResult",new {request,error="В Windows нет голоса выбранного языка. Установите голос в настройках речи Windows."});return;
            }
            synth.SelectVoice(voice.VoiceInfo.Name);
            synth.Rate=0;synth.Volume=100;
#if TEST
            if(bumperSpeechTestOutput!=null)synth.SetOutputToWaveStream(bumperSpeechTestOutput);
            else synth.SetOutputToDefaultAudioDevice();
#else
            synth.SetOutputToDefaultAudioDevice();
#endif
            if(!bumperSpeechCloseWired){bumperSpeechCloseWired=true;FormClosed+=delegate{StopBumperSpeech(false);};}
            bumperSpeech=synth;bumperSpeechRequest=request;
            var current=synth;
            synth.SpeakCompleted+=delegate(object sender,SpeakCompletedEventArgs e){
                try{if(IsDisposed||Disposing)return;BeginInvoke(new Action(delegate{
                    if(!Object.ReferenceEquals(bumperSpeech,current))return;
                    string result=e.Cancelled?"Озвучка остановлена.":"Озвучка завершена.";
                    bool failed=e.Error!=null;StopBumperSpeech(false);
                    if(failed)Send("bumperSpeechResult",new {request,error="Голос Windows не смог прочитать ответ."});
                    else Send("bumperSpeechResult",new {request,text=result});
                }));}catch(InvalidOperationException){}
            };
            // Plain speech only: never interpret model text as SSML or commands.
            synth.SpeakAsync(text);
            Send("bumperSpeechResult",new {request,text="Озвучка началась."});
        }catch(Exception){
            if(Object.ReferenceEquals(bumperSpeech,synth))StopBumperSpeech(false);
            else if(synth!=null)try{synth.Dispose();}catch{}
            Send("bumperSpeechResult",new {request,error="Не удалось запустить установленный голос Windows."});
        }
    }
}
