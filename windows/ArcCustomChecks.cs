#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task ArcCustomFixture(){
        Check("Isolated custom profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();act('home');window.arcFixtureErrors=[];addEventListener('error',e=>arcFixtureErrors.push(e.message));pref.widgets={...pref.widgets,todo:true,timer:true,weather:true,calendar:true,board:true};renderWidgets()");
        await AssertUI("Five draggable home widget cards","$$('#widgets section[data-arc-widget]').length===5&&$$('#widgets .arcGrip').length===5");
        Size=new Size(1440,920);await Task.Delay(350);
        await AssertUI("Home is one unscrolling desktop screen","(()=>{const h=$('home'),b=h.getBoundingClientRect(),w=$('homeSideWidgets').getBoundingClientRect(),a=$('homeAuxWidgets').getBoundingClientRect(),n=document.querySelector('[data-arc-widget=board]').getBoundingClientRect(),f=h.querySelector('footer').getBoundingClientRect(),q=$('search').getBoundingClientRect(),t=$('today').getBoundingClientRect();return h.scrollHeight<=h.clientHeight+1&&getComputedStyle(h).overflowY==='hidden'&&w.left<q.left&&w.top>=t.bottom-1&&f.bottom<=b.bottom&&q.width>250&&a.top>q.bottom&&n.top>=a.top-1&&n.bottom<=a.bottom+1&&n.right<=a.right+1})()");
        await AssertUI("Calendar is a complete compact month, highlights today","(()=>{const d=new Date(),days=new Date(d.getFullYear(),d.getMonth()+1,0).getDate(),g=document.querySelector('.homeMiniCalendar');return g.children.length===49&&g.querySelectorAll('button').length===days&&g.querySelector('[aria-current=date]').textContent.trim()===String(d.getDate())})()");
        await Eval("$$('[data-act=arcCalendarShift]').find(b=>b.dataset.arg==='1').click();window.qaCalendarDate=document.querySelector('.homeMiniCalendar button').dataset.arg;document.querySelector('.homeMiniCalendar button').click()");
        await AssertUI("Inline month navigation and date open calendar form","modal==='arcCalendar'&&$('arcEventDate').value===qaCalendarDate");
        await Eval("dismiss();$$('[data-act=arcCalendarShift]').find(b=>b.dataset.arg==='-1').click()");
        await Snapshot("HomeDashboard",ui.CoreWebView2);
        Size=new Size(760,620);await Task.Delay(350);
        await AssertUI("Narrow home uses horizontal widget shelf without document scroll","(()=>{const h=$('home'),w=$('widgets'),b=h.getBoundingClientRect(),f=h.querySelector('footer').getBoundingClientRect(),q=$('search').getBoundingClientRect();return h.scrollHeight<=h.clientHeight+1&&w.scrollWidth>w.clientWidth&&getComputedStyle(w).flexDirection==='row'&&q.height>=40&&f.bottom<=b.bottom&&q.top>=b.top})()");
        await AssertUI("Short viewport shows explicit full-month fallback instead of clipping days","getComputedStyle(document.querySelector('.homeMiniCalendar')).display==='none'&&getComputedStyle(document.querySelector('.homeMiniFallback')).display!=='none'&&document.querySelector('[data-act=arcCalendarMonth]').getBoundingClientRect().height>15");
        await Snapshot("HomeDashboardNarrow",ui.CoreWebView2);
        await Eval("document.querySelector('[data-act=arcCalendarMonth]').click()");
        await AssertUI("Short viewport month button opens complete calendar","modal==='arcCalendar'&&$('arcCalendarGrid').querySelectorAll('button').length>=28");
        await Eval("dismiss()");

        Size=new Size(1440,920);await Task.Delay(350);

        await Eval("window.arcStartOrder=$('homeSideWidgets').firstElementChild.dataset.arcWidget;$('homeSideWidgets').firstElementChild.querySelector('.arcGrip').click()");
        await AssertUI("Widget order persisted","$('homeSideWidgets').firstElementChild.dataset.arcWidget!==arcStartOrder&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).order[0]===$('homeSideWidgets').firstElementChild.dataset.arcWidget");
        await Eval("act('arcBoard');$('arcBoardText').value='<img src=x onerror=alert(1)> fixture';$('arcBoardColor').value='#799874';$('arcBoardForm').requestSubmit();window.arcBoardEscaped=modal==='arcBoard'&&$('dialog').textContent.includes('<img src=x onerror=alert(1)> fixture')&&!$('dialog').querySelector('.arcNotesGrid img')");
        await AssertUI("Board card stored and escaped","arcBoardEscaped&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.some(x=>x.text==='<img src=x onerror=alert(1)> fixture'&&x.color==='#799874')");
        await AssertUI("Home notes show a bounded recent preview and count","document.querySelector('.homeNoteCount').textContent==='1'&&document.querySelectorAll('.homeNotePreview').length===1&&getComputedStyle(document.querySelector('.arcBoardPreview')).overflowY==='hidden'");
        await Eval("dismiss();document.querySelector('[data-act=arcBoardAdd]').click()");
        await AssertUI("Quick add opens same board and focuses textarea","modal==='arcBoard'&&document.activeElement===$('arcBoardText')");
        await Eval("$('arcBoardText').value='Second card';$('arcBoardForm').requestSubmit();$('arcBoardSearch').value='Second';$('arcBoardSearch').dispatchEvent(new Event('input'))");
        await AssertUI("Board searches cards without altering stored notes","$$('.arcNotesGrid article').length===1&&$('arcBoardCount').textContent.includes('1 из 2')&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.length===2");
        await Eval("document.querySelector('[data-arc-note]').click();$('arcBoardText').value='Updated card';$('arcBoardForm').requestSubmit()");
        await AssertUI("Editing updates same card and home preview","JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.length===2&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.some(x=>x.text==='Updated card')&&document.querySelector('.homeNotePreview').textContent.includes('Updated card')");
        await Eval("document.querySelector('[data-arc-note-remove]').click()");
        await AssertUI("Delete asks confirmation before changing data","!!document.querySelector('[data-arc-note-confirm]')&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.length===2");
        await Eval("document.querySelector('[data-arc-note-cancel]').click();document.querySelector('[data-arc-note-remove]').click();document.querySelector('[data-arc-note-confirm]').click()");
        await AssertUI("Confirmed deletion refreshes count and previous preview","JSON.parse(localStorage.getItem('glass.personal-tools.1')).notes.length===1&&document.querySelector('.homeNoteCount').textContent==='1'&&document.querySelector('.homeNotePreview').textContent.includes('fixture')&&$$('.arcNotesGrid article').length===1");
        await Snapshot("NotesBoard",ui.CoreWebView2);
        await Eval("act('arcCalendar');$('arcEventTitle').value='Fixture event';$('arcEventTime').value='12:30';$('arcEventForm').requestSubmit()");
        await AssertUI("Calendar event saved","$('arcSchedule').textContent.includes('Fixture event')&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).events.some(x=>x.title==='Fixture event'&&x.time==='12:30')&&!!$('arcCalendarGrid').querySelector('button i')");
        await Eval("window.arcOriginalTheme=pref.theme.name;act('arcThemes');$('arcThemeName').value='Fixture Clay';$('arcBase').value='Clay';$('arcBase').dispatchEvent(new Event('change'));$('arcMode').value='light';$('arcThemeForm').requestSubmit();$('arcThemeRoom').click()");
        await AssertUI("Named theme and workspace override","pref.theme.name===arcOriginalTheme&&space().arcTheme.name==='Clay'&&document.body.dataset.theme==='Clay'&&document.documentElement.classList.contains('daylight')&&JSON.parse(localStorage.getItem('glass.personal-tools.1')).themes.some(x=>x.title==='Fixture Clay')");
        await Eval("$('arcThemeInherit').click()");
        await AssertUI("Global workspace theme restored","!space().arcTheme&&document.body.dataset.theme===pref.theme.name");
        await Eval("act('arcQr');$('arcQrLink').value='https://example.invalid/fixture';$('arcQrForm').requestSubmit()");
        await AssertUI("Local QR generated","!!$('arcQrOutput').querySelector('svg')&&$('arcQrOutput').textContent.includes('example.invalid')");
        await Eval("act('arcConvert');$('arcConvertFrom').value='км';$('arcConvertTo').value='м';$('arcConvertValue').value='2';$('arcConvertValue').dispatchEvent(new Event('input'))");
        await AssertUI("Unit conversion in UI","$('arcValueOut').textContent.replace(/\\s/g,'')==='2000'");
        await Eval("window.arcSavedHost=host;window.arcFixtureCalls=[];host=(m,a={})=>{if(['arcWeatherSearch','arcWeatherCurrent','arcCurrencyRates'].includes(m)){arcFixtureCalls.push({m,a});return}arcSavedHost(m,a)};act('arcWeather')");
        await AssertUI("Weather no automatic network request","arcFixtureCalls.length===0");
        await Eval("$('arcWeatherCity').value='Казань';$('arcWeatherSearch').requestSubmit()");
        await AssertUI("Explicit search only sends city","arcFixtureCalls.length===1&&arcFixtureCalls[0].m==='arcWeatherSearch'&&arcFixtureCalls[0].a.city==='Казань'");
        await Eval("receive({message:'arcWeatherPlaces',args:{token:arcFixtureCalls[0].a.token,places:[{name:'Казань',region:'Fixture',lat:55.8,lon:49.1}]}});document.querySelector('[data-arc-city]').click()");
        await AssertUI("Chosen city request","arcFixtureCalls.length===2&&arcFixtureCalls[1].m==='arcWeatherCurrent'&&arcFixtureCalls[1].a.lat===55.8");
        await Eval("receive({message:'arcWeatherData',args:{token:arcFixtureCalls[1].a.token,temp:-5,code:71,time:'2026-12-25T10:00',humidity:68,feels:-8,wind:12,days:Array.from({length:7},(_,i)=>({date:new Date(Date.UTC(2026,11,25+i)).toISOString().slice(0,10),min:-9+i,max:1+i,code:71}))}})");
        await AssertUI("Weather result is displayed","$('arcWeatherResult').textContent.includes('-5 °C')&&$('arcWeatherResult').textContent.includes('Open-Meteo')");
        await AssertUI("Seven-day weather range and current metrics displayed","$$('.homeForecastDay').length===7&&$('arcWeatherResult').textContent.includes('Влажность 68%')&&$('arcWeatherResult').textContent.includes('Ветер 12 км/ч')");
        await Eval("dismiss();document.querySelector('#widgets [data-act=arcWeatherWeek]').click()");
        await AssertUI("Weather card expands to week, reuses loaded forecast","modal==='arcWeather'&&$$('.homeForecastDay').length===7&&arcFixtureCalls.length===2");
        var badWeek=new System.Collections.Generic.Dictionary<string,object>{{"daily",new System.Collections.Generic.Dictionary<string,object>{{"time",new[]{"invalid"}}}}};
        Check("Malformed native weather dates rejected",ArcWeatherWeek(badWeek,DateTime.Today).Length==0);

        await Eval("$('arcWeatherForget').click();act('arcConvert');$('arcConvertType').value='currency';$('arcConvertType').dispatchEvent(new Event('change'));$('arcRatesLoad').click()");
        await AssertUI("Currency explicit request","arcFixtureCalls.length===3&&arcFixtureCalls[2].m==='arcCurrencyRates'&&Object.keys(arcFixtureCalls[2].a).every(k=>k==='token')");
        await Eval("receive({message:'arcCurrencyData',args:{token:arcFixtureCalls[2].a.token,rates:{RUB:1,USD:80,EUR:100},date:'fixture'}});$('arcConvertFrom').value='USD';$('arcConvertTo').value='RUB';$('arcConvertValue').value='2';$('arcConvertValue').dispatchEvent(new Event('input'));host=arcSavedHost");
        await AssertUI("Currency result fixture shown","$('arcValueOut').textContent==='160'");
        await Eval("arcCustom.observe('transfers',{items:[]});arcCustom.observe('transfers',{items:[{id:2345,name:'fixture.bin',active:true}]});arcCustom.observe('transfers',{items:[{id:2345,name:'fixture.bin',complete:true}]});act('arcNotifications')");
        await AssertUI("Actual event transition notification","$('arcNoticeList').textContent.includes('fixture.bin')&&$('arcNoticeList').textContent.includes('Скачано')");
        await Eval("$('arcNoticesRead').click()");
        await AssertUI("Read notification count","!$('arcNoticeList').querySelector('.unread')&&!document.querySelector('[data-act=arcNotifications]').dataset.arcCount");
        await AssertUI("No custom UI JS errors","arcFixtureErrors.length===0");
        Log("ARC CUSTOM PASS");Close();
    }
}
#endif
