#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task MotionFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();document.body.classList.remove('still','eco')");
        await Task.Delay(1700);
        await AssertUI("Motion files loaded and unique decoration","[...document.styleSheets].some(x=>x.href?.endsWith('/motion.css'))&&['fx-vignette','fx-grain','motionAmbient'].every(x=>document.querySelectorAll('#'+x).length===1)&&!document.body.classList.contains('qFirst')&&!document.getElementById('hglow')");
        await AssertUI("Decorations cannot intercept click","['fx-vignette','fx-grain','motionAmbient'].every(x=>getComputedStyle(document.getElementById(x)).pointerEvents==='none')");
        await AssertUI("Wordmark content preserved","document.querySelector('.word svg').getAttribute('aria-label')==='GLASS'&&[...document.querySelectorAll('.word path')].map(p=>p.getAttribute('d')).join(' ').includes('M355')");
        await Eval("document.body.classList.add('still')");
        await Task.Delay(120);
        await AssertUI("Still mode stops active motion","document.body.classList.contains('motionInactive')&&getComputedStyle(document.querySelector('.motionHalo')).display==='none'&&getComputedStyle($('search')).animationName==='none'");
        await Eval("document.body.classList.remove('still');document.body.classList.add('eco')");
        await Task.Delay(120);
        await AssertUI("Eco disables expensive decoration","document.body.classList.contains('motionInactive')&&getComputedStyle($('fx-grain')).display==='none'");
        await Eval("document.body.classList.remove('eco');document.body.classList.add('living')");
        await Task.Delay(150);
        await AssertUI("Composable moving ambient layers","getComputedStyle($('motionAmbient')).display!=='none'&&getComputedStyle(document.querySelector('.motionAmbientFirst')).animationName==='glassAmbientA'&&getComputedStyle(document.querySelector('.motionAmbientSecond')).animationName==='glassAmbientB'");
        await AssertUI("Glow and sheen animations preserved","getComputedStyle(document.querySelector('.motionHalo')).animationName==='glassHaloOpacity'&&getComputedStyle(document.querySelector('.motionSheenBeam')).animationName==='glassComposedSheen'");
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia","{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
        await Task.Delay(170);
        await AssertUI("OS reduced motion respected","matchMedia('(prefers-reduced-motion: reduce)').matches&&getComputedStyle(document.querySelector('.motionHalo')).display==='none'&&getComputedStyle($('search')).animationName==='none'");
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia","{\"features\":[]}");
        await Task.Delay(250);
        await AssertUI("Search control is not clipped","getComputedStyle($('search')).overflow!=='hidden'&&getComputedStyle($('tabs')).maskImage==='none'");
        await Eval("act('menu')");
        await AssertUI("Previous compact menu intact","[...document.querySelectorAll('.actionTiles [data-act]')].map(x=>x.dataset.act).join(',')==='history,downloads,favorites,settings'");
        await Eval("dismiss();$('query').focus()");
        await Snapshot("MotionHome",ui.CoreWebView2);
        await Eval("act('menu')");
        await Snapshot("MotionMenu",ui.CoreWebView2);
        Log("MOTION FIXTURE PASS");Close();
    }
}
#endif
