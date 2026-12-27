using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    readonly HttpClient arcToolsClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=262144};
    CancellationTokenSource arcWeatherRequest,arcCurrencyRequest;
    static string ArcStr(Args a,string name,int limit){object obj;if(a==null||!a.TryGetValue(name,out obj)||!(obj is string))return "";string s=(string)obj;return s.Length<=limit?s:s.Substring(0,limit);}
    static bool ArcDouble(Args a,string name,out double n){object obj;n=0;if(!a.TryGetValue(name,out obj)||obj==null||obj is string||obj is bool)return false;try{n=Convert.ToDouble(obj,CultureInfo.InvariantCulture);return !Double.IsNaN(n)&&!Double.IsInfinity(n);}catch{return false;}}
    static bool ArcCity(string city){return System.Text.RegularExpressions.Regex.IsMatch(city,@"\A[\p{L}\p{M}][\p{L}\p{M} .'\-]{1,79}\z");}
    bool ArcToolsAction(string action,Args args){
        switch(action){
            case "arcWeatherSearch":if(!incognito)ArcWeatherSearch(args);return true;
            case "arcWeatherCurrent":if(!incognito)ArcWeatherCurrent(args);return true;
            case "arcCurrencyRates":if(!incognito)ArcCurrencyRates(args);return true;
            default:return false;
        }
    }
    sealed class ArcHttpError:Exception {public readonly int Status;public ArcHttpError(int status){Status=status;}}
    static DateTime ArcMoscowDate(){try{return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time")).Date;}catch{return DateTime.UtcNow.AddHours(3).Date;}}
    static string ArcDataError(Exception ex,string fallback){
        var http=ex as ArcHttpError;
        if(http!=null){
            if(http.Status==429)return "Лимит запросов источника. Попробуйте позже.";
            if(http.Status==403||http.Status==451)return "Источник ограничил доступ.";
            return fallback;
        }
        if(ex is OperationCanceledException)return "Истекло время ожидания. Повторите позже.";
        return fallback;
    }
    async Task<byte[]> ArcGet(string uri,CancellationToken cancel){
        using(var response=await arcToolsClient.GetAsync(uri,cancel)){
            if(!response.IsSuccessStatusCode)throw new ArcHttpError((int)response.StatusCode);return await response.Content.ReadAsByteArrayAsync();
        }
    }
    async void ArcWeatherSearch(Args a){
        int token=Number(a,"token");string city=ArcStr(a,"city",81);
        if(!ArcCity(city)){Send("arcWeatherPlaces",new {token,error="Недопустимое название города",places=new object[0]});return;}
        if(arcWeatherRequest!=null)arcWeatherRequest.Cancel();var cancel=arcWeatherRequest=new CancellationTokenSource(30000);
        try{
            var b=await ArcGet("https://geocoding-api.open-meteo.com/v1/search?count=8&language=ru&format=json&name="+Uri.EscapeDataString(city),cancel.Token);
            var parsed=json.Deserialize<Args>(Encoding.UTF8.GetString(b));object values;
            var places=new List<object>();
            if(parsed!=null&&parsed.TryGetValue("results",out values)&&values is IEnumerable){
                foreach(object obj in (IEnumerable)values){
                    var row=obj as Args;if(row==null)continue;double lat,lon;string name=ArcStr(row,"name",80),country=ArcStr(row,"country",60),region=ArcStr(row,"admin1",60);
                    if(name.Length==0||!ArcDouble(row,"latitude",out lat)||!ArcDouble(row,"longitude",out lon)||Math.Abs(lat)>90||Math.Abs(lon)>180)continue;
                    places.Add(new{name,lat,lon,region=(region!=""?region+(country!=""?", ":""):"")+country});
                    if(places.Count>=8)break;
                }
            }
            if(!cancel.IsCancellationRequested)Send("arcWeatherPlaces",new{token,places=places.ToArray(),error=""});
        }catch(Exception ex){if(arcWeatherRequest==cancel)Send("arcWeatherPlaces",new{token,places=new object[0],error=ArcDataError(ex,"Источник погоды недоступен")});}
        finally{if(arcWeatherRequest==cancel)arcWeatherRequest=null;cancel.Dispose();}
    }
    static object[] ArcWeatherWeek(Args parsed,DateTime start){
        object raw;if(!parsed.TryGetValue("daily",out raw)||!(raw is Args))return new object[0];
        var daily=(Args)raw;var keys=new[]{"time","temperature_2m_min","temperature_2m_max","weather_code"};var columns=new List<object[]>();
        foreach(var key in keys){
            object v;if(!daily.TryGetValue(key,out v)||v is string||!(v is IEnumerable))return new object[0];
            var col=new List<object>();foreach(object e in (IEnumerable)v){if(col.Count>=7)return new object[0];col.Add(e);}
            if(col.Count!=7)return new object[0];columns.Add(col.ToArray());
        }
        var result=new List<object>();
        for(int i=0;i<7;i++){
            string date=columns[0][i] as string;double min,max,code;
            if(date!=start.AddDays(i).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))return new object[0];
            var vals=new Args{{"min",columns[1][i]},{"max",columns[2][i]},{"code",columns[3][i]}};
            if(!ArcDouble(vals,"min",out min)||!ArcDouble(vals,"max",out max)||!ArcDouble(vals,"code",out code)||min < -120||max > 90||min>max||code<0||code>99||code!=Math.Floor(code))return new object[0];
            result.Add(new{date,min,max,code=(int)code});
        }
        return result.ToArray();
    }
    static double? ArcWeatherMetric(Args data,string key,double min,double max){double v;return ArcDouble(data,key,out v)&&v>=min&&v<=max?(double?)v:null;}
    async void ArcWeatherCurrent(Args a){
        int token=Number(a,"token");double lat,lon;
        if(!ArcDouble(a,"lat",out lat)||!ArcDouble(a,"lon",out lon)||Math.Abs(lat)>90||Math.Abs(lon)>180){Send("arcWeatherData",new{token,error="Недопустимые координаты"});return;}
        if(arcWeatherRequest!=null)arcWeatherRequest.Cancel();var cancel=arcWeatherRequest=new CancellationTokenSource(30000);
        try{
            var uri="https://api.open-meteo.com/v1/forecast?latitude="+lat.ToString("0.####",CultureInfo.InvariantCulture)+"&longitude="+lon.ToString("0.####",CultureInfo.InvariantCulture)+"&current=temperature_2m,weather_code,apparent_temperature,relative_humidity_2m,wind_speed_10m&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=7&temperature_unit=celsius&wind_speed_unit=kmh&timezone=auto";
            var b=await ArcGet(uri,cancel.Token);var parsed=json.Deserialize<Args>(Encoding.UTF8.GetString(b));object obj;double temp,code;
            if(parsed==null||!parsed.TryGetValue("current",out obj)||!(obj is Args)||!ArcDouble((Args)obj,"temperature_2m",out temp)||!ArcDouble((Args)obj,"weather_code",out code)||temp < -120||temp > 90||code<0||code>99)throw new FormatException();
            var current=(Args)obj;var time=ArcStr(current,"time",50);DateTime timeDate;
            if(!DateTime.TryParseExact(time,"yyyy-MM-ddTHH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out timeDate))throw new FormatException();
            var days=ArcWeatherWeek(parsed,timeDate.Date);
            if(!cancel.IsCancellationRequested)Send("arcWeatherData",new{token,temp,code,time,days,feels=ArcWeatherMetric(current,"apparent_temperature",-120,90),humidity=ArcWeatherMetric(current,"relative_humidity_2m",0,100),wind=ArcWeatherMetric(current,"wind_speed_10m",0,400),error=""});
        }catch(Exception ex){if(arcWeatherRequest==cancel)Send("arcWeatherData",new{token,error=ArcDataError(ex,"Источник погоды недоступен")});}
        finally{if(arcWeatherRequest==cancel)arcWeatherRequest=null;cancel.Dispose();}
    }
    static Dictionary<string,double> ArcParseRates(byte[] data,out string date){
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=262144};
        var xml=new XmlDocument{XmlResolver=null};
        using(var mem=new MemoryStream(data))using(var reader=XmlReader.Create(mem,settings))xml.Load(reader);
        var root=xml.DocumentElement;if(root==null||root.Name!="ValCurs")throw new FormatException();
        date=root.GetAttribute("Date");DateTime day,moscow=ArcMoscowDate();
        if(!DateTime.TryParseExact(date,"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out day)||day.Date>moscow||day.Date<moscow.AddDays(-14))throw new FormatException();
        var result=new Dictionary<string,double>{{"RUB",1}};
        foreach(XmlNode n in root.SelectNodes("Valute")){
            var code=n.SelectSingleNode("CharCode");var nominal=n.SelectSingleNode("Nominal");var value=n.SelectSingleNode("Value");double v,k;
            if(code==null||nominal==null||value==null||!System.Text.RegularExpressions.Regex.IsMatch(code.InnerText,@"\A[A-Z]{3}\z")||code.InnerText=="RUB")continue;
            if(!Double.TryParse(nominal.InnerText.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out k)||!Double.TryParse(value.InnerText.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out v)||k<=0||v<=0||Double.IsInfinity(v)||Double.IsInfinity(k))continue;
            result[code.InnerText]=v/k;
        }
        if(result.Count<4||!result.ContainsKey("USD")||!result.ContainsKey("EUR"))throw new FormatException();
        return result;
    }
    async void ArcCurrencyRates(Args a){
        int token=Number(a,"token");if(arcCurrencyRequest!=null)arcCurrencyRequest.Cancel();var cancel=arcCurrencyRequest=new CancellationTokenSource(30000);
        try{
            // Undated feed may already expose next-day published rates; request today in Moscow explicitly.
            string requested=ArcMoscowDate().ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
            var b=await ArcGet("https://www.cbr.ru/scripts/XML_daily.asp?date_req="+Uri.EscapeDataString(requested),cancel.Token);string date;var rates=ArcParseRates(b,out date);
            if(!cancel.IsCancellationRequested)Send("arcCurrencyData",new{token,rates,date,error=""});
        }catch(Exception ex){if(arcCurrencyRequest==cancel)Send("arcCurrencyData",new{token,error=ArcDataError(ex,"Официальный источник курсов недоступен")});}
        finally{if(arcCurrencyRequest==cancel)arcCurrencyRequest=null;cancel.Dispose();}
    }
}
