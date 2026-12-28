using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    sealed class ArcOcrLine{public string text;public double x,y,w,h;public bool box;}
    sealed class ArcOcrLayout{public string text;public ArcOcrLine[] lines;}
    ArcOcrLayout arcImageReview;
    string arcImageReviewToken="";
    bool ArcImageReviewAllowed(ArcTarget target){
        // The owned review dialog hides the content WebView; the original page
        // must still be the foreground navigation and remain permitted.
        if(incognito||!aiPageAccess||!arcImageOn||target==null||target.kind!="image"||!ArcTargetValid(target))return false;
        try{return !arcExcluded.Contains(new Uri(target.uri).IdnHost);}catch{return false;}
    }
    static readonly HashSet<string> ArcImageLanguages=new HashSet<string>{"ru","en","de","es","fr","it","tr","uk","ja","ko","zh-CN"};
    static bool ArcImageSensitive(string text){
        return Regex.IsMatch(text,@"(?i)(?:password|passcode|пароль|код\s+доступа|api[ _-]?key|secret|токен|token|otp|cvv|cvc)\s*[:=]\s*\S")||
               Regex.IsMatch(text,@"(?<!\d)(?:\d[ -]?){12,18}\d(?!\d)");
    }
#if TEST
    string[] arcImageTestSubmitted;
    string arcImageTestLanguage="";
    int arcImageTestCalls;
#endif
    async void ArcTranslateImageReview(Args a){
        int request=Number(a,"request");
        string ticket=ArcString(a,"token",64),lang=ArcString(a,"language",12);
        var target=arcTarget;var review=arcImageReview;
        if(incognito||GeminiOfflineOnly()||!aiPageAccess||arcBusy||generation!=null||review==null||arcImageReviewToken!=ticket||arcImageToken!=ticket||!ArcImageReviewAllowed(target)||!ArcImageLanguages.Contains(lang)){
            Send("arcImageTranslated",new{request,error="Изображение или язык недоступны. Откройте картинку заново."});return;
        }
        var indices=new List<int>();var texts=new List<string>();int total=0;object raw;
        try{
            if(!a.TryGetValue("lines",out raw)||!(raw is IEnumerable)||raw is string)throw new ArgumentException();
            foreach(object item in (IEnumerable)raw){
                var row=item as Args;if(row==null)throw new ArgumentException();int i=Number(row,"index");
                string text=ArcString(row,"text",600).Trim();
                if(i<0||i>=review.lines.Length||indices.Contains(i)||String.IsNullOrWhiteSpace(text)||text.Any(c=>Char.IsControl(c)))throw new ArgumentException();
                if(ArcImageSensitive(text)){
                    Send("arcImageTranslated",new{request,error="Похоже, в выбранном тексте есть пароль, код или номер карты. Исключите или отредактируйте строку."});return;
                }
                indices.Add(i);texts.Add(text);total+=text.Length+1;
                if(indices.Count>24||total>1750)throw new ArgumentException();
            }
            if(indices.Count==0)throw new ArgumentException();
        }catch{Send("arcImageTranslated",new{request,error="Выберите до 24 строк, не более 1750 символов."});return;}
        arcBusy=true;arcPageScoped=true;int grant=aiAccessEpoch;var stop=arcCancel=new CancellationTokenSource(30000);
        try{
            string result;
#if TEST
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-image-translation-fixture")>=0){
                arcImageTestSubmitted=texts.ToArray();arcImageTestLanguage=lang;arcImageTestCalls++;
                result=arcImageTestCalls==2?"Общий перевод без надёжной привязки строк.":String.Join("\n",texts.Select((x,i)=>i==0?"Доброе утро":"Открой окно"));
            }else
#endif
            using(var client=new GoogleSession(this,target.page.id,false)){
                result=await GoogleText(client,texts.ToArray(),lang,stop.Token);
            }
            if(stop.IsCancellationRequested||GeminiOfflineOnly()||grant!=aiAccessEpoch||!ReferenceEquals(arcTarget,target)||!ReferenceEquals(arcImageReview,review)||!ArcImageReviewAllowed(target)||arcImageReviewToken!=ticket)throw new IOException();
            if(String.IsNullOrWhiteSpace(result)||result.Length>12000)throw new InvalidDataException();
            var split=result.Replace("\r","").Trim().Split('\n');
            // Mapping is optional. Unexpected line counts cannot be assigned to
            // bounding boxes; the whole translated text remains available.
            object[] mapped=split.Length==indices.Count?indices.Select((x,i)=>(object)new{index=x,text=split[i].Trim()}).ToArray():new object[0];
            Send("arcImageTranslated",new{request,text=result.Trim(),mapped,language=lang});
        }catch(OperationCanceledException){Send("arcImageTranslated",new{request,error="Перевод отменён или истекло время ожидания."});}
        catch(IOException ex){Send("arcImageTranslated",new{request,error=ex.Message=="RateLimited"?"Google ограничил частоту переводов. Попробуйте позже.":"Перевод недоступен или вкладка изменилась."});}
        catch{Send("arcImageTranslated",new{request,error="Google не вернул перевод. Исходный текст остаётся доступен."});}
        finally{arcPageScoped=false;arcCancel=null;stop.Dispose();arcBusy=false;}
    }
}
