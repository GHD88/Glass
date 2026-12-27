#if TEST
using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task WaitArcLive(string expr,string label){
        for(int i=0;i<145;i++){if(await Eval(expr)=="true")return;await Task.Delay(250);}
        Log(label+" observed UI "+await Eval("({modal,weather:$('arcWeatherMatches')?.textContent?.slice(0,200),forecast:$('arcWeatherResult')?.textContent?.slice(0,350),rates:$('arcRatesStatus')?.textContent?.slice(0,200),packets:arcLivePackets.map(x=>({message:x.message,error:x.args.error}))})"));
        throw new Exception(label+" timed out");
    }
    async Task ArcLiveWidgetsFixture(){
        Check("Isolated live widgets profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();act('home');window.arcLiveCalls=[];window.arcLivePackets=[];window.arcLiveBlock=false;window.arcLiveNativeHost=host;window.arcLiveObserve=arcCustom.observe;host=(m,a={})=>{if(['arcWeatherSearch','arcWeatherCurrent','arcCurrencyRates'].includes(m)){arcLiveCalls.push({m,a});if(arcLiveBlock)return;}arcLiveNativeHost(m,a)};arcCustom.observe=(message,args)=>{if(['arcWeatherPlaces','arcWeatherData','arcCurrencyData'].includes(message))arcLivePackets.push({message,args});return arcLiveObserve(message,args)};act('arcWeather')");
        await AssertUI("No automatic weather request","arcLiveCalls.length===0");
        await Eval("$('arcWeatherCity').value='Zurich';$('arcWeatherSearch').requestSubmit()");
        await AssertUI("Geocode request uses public test city only","arcLiveCalls.length===1&&arcLiveCalls[0].a.city==='Zurich'&&Object.keys(arcLiveCalls[0].a).every(k=>['city','token'].includes(k))");
        await WaitArcLive("arcLivePackets.some(x=>x.message==='arcWeatherPlaces')","Live geocode");
        await AssertUI("Live geocode Swiss result and proper links","!arcLivePackets.find(x=>x.message==='arcWeatherPlaces').args.error&&$$('[data-arc-city]').some(x=>/Швейцария|Switzerland/.test(x.textContent))&&!!document.querySelector('#arcWeatherMatches a[href=\"https://www.geonames.org/\"]')");
        await Eval("$$('[data-arc-city]').find(x=>/Швейцария|Switzerland/.test(x.textContent)).click()");
        await AssertUI("Weather current request uses selected public coordinates","arcLiveCalls.length===2&&arcLiveCalls[1].m==='arcWeatherCurrent'&&Object.keys(arcLiveCalls[1].a).every(k=>['lat','lon','token'].includes(k))&&Math.abs(arcLiveCalls[1].a.lat-47.37)<.15&&Math.abs(arcLiveCalls[1].a.lon-8.55)<.15");
        await WaitArcLive("arcLivePackets.some(x=>x.message==='arcWeatherData')","Live forecast");
        await AssertUI("Live forecast displays value, local time and attribution","!arcLivePackets.find(x=>x.message==='arcWeatherData').args.error&&Number.isFinite(arcLivePackets.find(x=>x.message==='arcWeatherData').args.temp)&&!!$('arcWeatherResult').querySelector('.arcWeatherTemp')&&!!$('arcWeatherResult').querySelector('a[href=\"https://open-meteo.com/\"]')&&!!$('arcWeatherResult').querySelector('a[href=\"https://creativecommons.org/licenses/by/4.0/\"]')&&$('arcWeatherResult').textContent.includes('местное время')");
        await AssertUI("Live weekly weather forecast is seven ordered days and ranges","(()=>{const a=arcLivePackets.find(x=>x.message==='arcWeatherData').args;return Array.isArray(a.days)&&a.days.length===7&&a.days.every((d,i)=>d.date===new Date(+new Date(a.time.slice(0,10)+'T12:00:00Z')+86400000*i).toISOString().slice(0,10)&&Number.isFinite(d.min)&&Number.isFinite(d.max)&&d.min<=d.max)&&$$('.homeForecastDay').length===7})()");
        Log("LIVE WEATHER "+await Eval("({city:'Zurich',temp:arcLivePackets.find(x=>x.message==='arcWeatherData').args.temp,code:arcLivePackets.find(x=>x.message==='arcWeatherData').args.code,time:arcLivePackets.find(x=>x.message==='arcWeatherData').args.time})"));
        await Eval("window.arcLiveBlock=true;$('arcWeatherRefresh').click();$('arcWeatherRefresh').click()");
        await AssertUI("Single refresh while request is pending","arcLiveCalls.length===3&&$('arcWeatherRefresh').disabled&&$('arcWeatherResult').textContent.includes('Обновление')");
        await Eval("receive({message:'arcWeatherData',args:{token:arcLiveCalls[2].a.token,error:'Тест: источник недоступен'}})");
        await AssertUI("Failed refresh retains real weather with explicit failure","!!$('arcWeatherResult').querySelector('.arcWeatherTemp')&&$('arcWeatherResult').textContent.includes('Тест: источник недоступен')&&!$('arcWeatherRefresh').disabled");
        await Eval("$('arcWeatherForget').click();receive({message:'arcWeatherData',args:{token:arcLiveCalls[2].a.token,temp:999,code:0,time:'invalid'}});window.arcLiveBlock=false;act('arcConvert');$('arcConvertType').value='currency';$('arcConvertType').dispatchEvent(new Event('change'))");
        await AssertUI("No automatic currency request","arcLiveCalls.length===3&&!!$('arcRatesLoad')");
        await Eval("$('arcRatesLoad').click();$('arcRatesLoad').click()");
        await AssertUI("One manual currency request, no amount or selected currency sent","arcLiveCalls.length===4&&arcLiveCalls[3].m==='arcCurrencyRates'&&Object.keys(arcLiveCalls[3].a).every(k=>k==='token')&&$('arcRatesLoad').disabled");
        await WaitArcLive("arcLivePackets.some(x=>x.message==='arcCurrencyData')","Live official currency feed");
        await AssertUI("Live official rates, source/date exposed","!arcLivePackets.find(x=>x.message==='arcCurrencyData').args.error&&Object.keys(arcLivePackets.find(x=>x.message==='arcCurrencyData').args.rates).length>20&&!!$('arcConvertFrom')&&!!$('arcConvertBody').querySelector('a[href=\"https://www.cbr.ru/currency_base/daily/\"]')&&$('arcConvertBody').textContent.includes(arcLivePackets.find(x=>x.message==='arcCurrencyData').args.date)");
        string receivedDate=json.Deserialize<string>(await Eval("arcLivePackets.find(x=>x.message==='arcCurrencyData').args.date"));DateTime effective;
        Check("Rates effective no later than current Moscow date",DateTime.TryParseExact(receivedDate,"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out effective)&&effective.Date<=ArcMoscowDate()&&effective.Date>=ArcMoscowDate().AddDays(-14));
        Log("LIVE RATES "+await Eval("(()=>{const a=arcLivePackets.find(x=>x.message==='arcCurrencyData').args;return {date:a.date,count:Object.keys(a.rates).length,USD:a.rates.USD,EUR:a.rates.EUR,JPY:a.rates.JPY}})()"));
        await Eval("$('arcConvertFrom').value='USD';$('arcConvertTo').value='RUB';$('arcConvertValue').value='2';$('arcConvertValue').dispatchEvent(new Event('input'))");
        await AssertUI("Live converted result equals official nominal-normalized rate","Math.abs(parseFloat($('arcValueOut').textContent.replace(/\\s/g,'').replace(',','.'))-2*arcLivePackets.find(x=>x.message==='arcCurrencyData').args.rates.USD)<0.00001");
        await Eval("window.arcLiveBlock=true;$('arcRatesRefresh').click();$('arcRatesRefresh').click()");
        await AssertUI("Refresh starts actual request immediately and blocks duplicates","arcLiveCalls.length===5&&$('arcRatesRefresh').disabled");
        await Eval("receive({message:'arcCurrencyData',args:{token:arcLiveCalls[4].a.token,error:'Тест: официальный источник недоступен'}});host=arcLiveNativeHost;arcCustom.observe=arcLiveObserve");
        await AssertUI("Failed refresh preserves prior currency, amount, and clearly marks stale publication","$('arcRatesStatus').textContent.includes('Показана предыдущая публикация')&&!$('arcRatesRefresh').disabled&&$('arcConvertValue').value==='2'&&$('arcConvertFrom').value==='USD'&&$('arcConvertTo').value==='RUB'");
        Check("HTTP 429 failure mapped safely",ArcDataError(new ArcHttpError(429),"fallback").Contains("Лимит"));
        Check("HTTP restricted failure mapped safely",ArcDataError(new ArcHttpError(403),"fallback").Contains("доступ"));
        Check("Timeout failure mapped safely",ArcDataError(new OperationCanceledException(),"fallback").Contains("время ожидания"));
        bool futureRejected=false;try{string testDate;ArcParseRates(Encoding.UTF8.GetBytes("<ValCurs Date='"+ArcMoscowDate().AddDays(1).ToString("dd.MM.yyyy",CultureInfo.InvariantCulture)+"'><Valute><CharCode>USD</CharCode><Nominal>1</Nominal><Value>1</Value></Valute><Valute><CharCode>EUR</CharCode><Nominal>1</Nominal><Value>1</Value></Valute><Valute><CharCode>JPY</CharCode><Nominal>1</Nominal><Value>1</Value></Valute></ValCurs>"),out testDate);}catch(FormatException){futureRejected=true;}
        Check("Future effective rates rejected",futureRejected);
        Log("ARC LIVE WIDGETS PASS");Close();
    }
}
#endif
