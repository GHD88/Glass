#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task ClayFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message));act('configPage','Внешний вид');");
        await AssertUI("Appearance panel opens","!!document.querySelector('[data-act=preset][data-arg=Clay]')&&!!document.querySelector('[data-key=font]')");
        await Eval("document.querySelector('[data-act=preset][data-arg=Clay]').click()");
        await AssertUI("Clay dark palette and Georgia default","pref.theme.name==='Clay'&&pref.theme.bg==='Clay'&&!document.documentElement.classList.contains('daylight')&&document.body.dataset.interfaceFont==='book'&&getComputedStyle(document.body).fontFamily.includes('Georgia')");
        await AssertUI("Wallpaper points to bundled vector","getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDark.svg')");
        await Task.Delay(350);
        await Snapshot("ClaySettings",ui.CoreWebView2);
        foreach(var font in new[]{"caveat","marck","book","anthropic","comfort","lora","theme"}){
            await Eval("(()=>{const el=document.querySelector('[data-key=font]');el.value='"+font+"';el.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await AssertUI("Font selection persists "+font,"pref.theme.font==='"+font+"'&&JSON.parse(localStorage.getItem('glass.v1')).theme.font==='"+font+"'&&document.body.dataset.interfaceFont==='"+(font=="theme"?"book":font)+"'");
        }
        await AssertUI("Invalid font falls back to theme","validFont('__proto__')==='theme'&&validFont({})==='theme'&&validFont('url(test)')==='theme'");
        await Eval("(()=>{const s=document.querySelector('[data-key=mode]');s.value='dark';s.dispatchEvent(new Event('input',{bubbles:true}))})()");
        await AssertUI("Clay dark mode selectable","!document.documentElement.classList.contains('daylight')&&document.body.dataset.theme==='Clay'");
        await AssertUI("Dark Clay uses dedicated warm vector rather than dimming the paper","document.body.classList.contains('darkClayWall')&&getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDark.svg')&&getComputedStyle(document.body,'::before').backgroundImage.includes('ClayDark.svg')");
        await Eval("act('home');pref.widgets={clock:true,weather:true,calendar:true,board:true,quick:true,groups:true};renderWidgets()");
        await AssertUI("Date and tooltip match warm theme instead of hardcoded violet","getComputedStyle($('today')).color===getComputedStyle(document.body).color&&$('glassHoverTip')&&getComputedStyle($('glassHoverTip')).color===getComputedStyle(document.body).color&&getComputedStyle($('glassHoverTip')).backgroundColor!=='rgba(33, 24, 49, 0.97)'");
        await Task.Delay(350);await Snapshot("ClayDarkClassic",ui.CoreWebView2);
        foreach(var style in new[]{"arc","arctic","compact","classic"}){
            await Eval("glassArc.chooseStyle('"+style+"')");await Task.Delay(350);
            await AssertUI("Warm night wallpaper follows layout "+style,"!document.documentElement.classList.contains('daylight')&&document.body.classList.contains('darkClayWall')&&getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDark.svg')&&('"+style+"'==='classic'?getComputedStyle(document.body,'::before').backgroundImage.includes('ClayDark.svg'):getComputedStyle($('arcWallpaper')).backgroundImage.includes('ClayDark.svg'))");
            if(style!="classic")await Snapshot("ClayDark-"+style,ui.CoreWebView2);
        }
        await Eval("window.qaClayTheme={...pref.theme};window.qaClayImage='data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAACklEQVR42mNkAAAAAgAB4iG8MwAAAABJRU5ErkJggg==';apply({...pref.theme,image:qaClayImage})");
        await AssertUI("Custom wallpaper is not replaced","!document.body.classList.contains('darkClayWall')&&getComputedStyle(document.documentElement).getPropertyValue('--wall').includes(qaClayImage)");
        await Eval("apply(qaClayTheme);window.qaAuto1={...qaClayTheme,mode:'auto',day:'00:00',night:'23:59'};apply(qaAuto1)");
        await AssertUI("Scheduled mode chooses matching Clay wallpaper","document.documentElement.classList.contains('daylight')?getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDay.svg'):getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDark.svg')");
        await Eval("apply({...qaAuto1,day:'23:59',night:'00:00'})");
        await AssertUI("Scheduled reverse mode updates wallpaper","document.documentElement.classList.contains('daylight')?getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDay.svg'):getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDark.svg')");
        await Eval("apply(qaClayTheme);act('configPage','Внешний вид')");
        await Eval("(()=>{const s=document.querySelector('[data-key=mode]');s.value='light';s.dispatchEvent(new Event('input',{bubbles:true}))})()");
        await Eval("act('home');");
        await Task.Delay(650);await Snapshot("ClayHome",ui.CoreWebView2);
        await AssertUI("Home retains theme and font","active().home&&document.body.dataset.interfaceFont==='book'&&document.body.dataset.theme==='Clay'");
        await AssertUI("Day mode uses warm Clay daylight palette","document.documentElement.classList.contains('daylight')&&!document.body.classList.contains('darkClayWall')&&getComputedStyle(document.documentElement).getPropertyValue('--wall').includes('ClayDay.svg')");
        await AssertUI("Classic daytime paper is not shaded with the dark blue overlay","!getComputedStyle($('home')).backgroundImage.includes('rgba(8, 5, 25')");
        await AssertUI("No JavaScript errors","qaErrors.length===0");
        await Eval("act('configPage','Внешний вид');document.querySelector('[data-act=resetTheme]').click()");
        await AssertUI("Reset restores default theme and font","pref.theme.name==='Violet'&&pref.theme.font==='theme'&&document.body.dataset.interfaceFont==='system'");
        Log("CLAY FIXTURE PASS");Close();
    }
}
#endif
