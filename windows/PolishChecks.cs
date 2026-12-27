#if TEST
using System;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task PolishFixture(){
        await Eval("dismiss();window.uiIssues=[];addEventListener('error',e=>uiIssues.push(e.message));act('spaces')");
        await AssertUI("Workspace-only popup","modal==='spaces'&&!document.querySelector('#dialog [data-act=glassAccount]')&&!!document.querySelector('#dialog [data-act=space]')");
        await Eval("dismiss();glassArc.chooseStyle('arc')");
        await Task.Delay(750);
        Log("Toolbar width "+await Eval("[innerWidth,$('address').offsetWidth,$('address').getBoundingClientRect().left,$('left').getBoundingClientRect().left,$('arcDragLeft').offsetWidth,uiIssues]"));
        await AssertUI("Long search field","$('address').offsetWidth>innerWidth*.4&&Math.abs($('address').getBoundingClientRect().left-$('left').getBoundingClientRect().left)<2&&$('addonButton').getBoundingClientRect().left>=$('address').getBoundingClientRect().right");
        await Eval("window.fresh=createNewTab();window.fresher=createNewTab()");
        await Task.Delay(420);
        await AssertUI("Two newest tabs first and a wide new tab button","$$('#railTabs .tab').slice(0,2).map(n=>n.id).join(',')==='tab-'+fresher+',tab-'+fresh&&document.querySelector('.railHead [data-act=new]').offsetWidth>160");
        await WaitBackground("[fresh,fresher].every(id=>!$('tab-'+id).getAnimations().some(a=>a.playState==='running'))");
        await Task.Delay(250);
        await WindowPreview("WideAddress");
        foreach(int width in new[]{210,280,244}){
            await Eval("(()=>{const handle=$('arcRailResize'),goal="+width+";for(let i=0;i<8;i++){const value=Number(handle.getAttribute('aria-valuenow'));if(value===goal)break;handle.dispatchEvent(new KeyboardEvent('keydown',{key:value<goal?'ArrowRight':'ArrowLeft',bubbles:true}))}})()");
            await Task.Delay(350);
            await AssertUI("Address follows resized rail "+width,"$('rail').offsetWidth==="+width+"&&Math.abs($('address').getBoundingClientRect().left-$('left').getBoundingClientRect().left)<2&&$('arcDragLeft').offsetWidth===$('drag').offsetWidth");
        }
        await Eval("act('ask');$('homeAsk').querySelector('textarea').value='Как организовать поездку?'");
        await Task.Delay(330);
        await AssertUI("Inline composer above search","!!$('homeAsk')&&$('side').hidden&&$('homeAsk').offsetWidth>320");
        await WindowPreview("HomeAsk");
        await Eval("$('homeAsk').requestSubmit()");
        await Task.Delay(450);
        await AssertUI("Question appears in chat","!$('homeAsk')&&$('bumperLog').textContent.includes('организовать поездку')&&$('bumperMore').closest('.bumperTools')!==null");
        await Eval("hideAssistant();$('privateNew').click()");
        var priv=await WaitPrivate();
        await Task.Delay(400);
        await priv.AssertUI("Same private layout without identity","incognito&&glassArc.currentStyle()==='arc'&&!$('rail').hidden&&!glassLogin&&!aiPageAccess");
        await priv.WindowPreview("PrivateSpace");
        await priv.Eval("$('privateFlag').click()");await Task.Delay(450);
        await Eval("glassArc.chooseStyle('classic')");await Task.Delay(600);
        await Eval("$('privateNew').click()");await Task.Delay(400);
        await priv.AssertUI("Existing private window follows classic","glassArc.currentStyle()==='classic'&&$('rail').hidden");
        await priv.Eval("$('privateFlag').click()");await Task.Delay(520);
        foreach(string theme in new[]{"Violet","Ocean","Rose","Emerald","Clay","Orange","Lagoon","Ruby"}){
            foreach(string scheme in new[]{"dark","light"}){
                await Eval("chooseTheme(pref.theme,'"+theme+"');pref.theme.mode='"+scheme+"';apply(pref.theme)");
                await Task.Delay(200);
                await AssertUI(theme+" "+scheme,"document.body.dataset.theme==='"+theme+"'&&document.documentElement.classList.contains('daylight')===('"+scheme+"'==='light')&&$('profileButton').offsetWidth>0&&$('query').offsetWidth>150&&$('home').scrollWidth<=$('home').clientWidth+1&&$('strip').scrollWidth<=$('strip').clientWidth+1");
                await Snapshot(theme+"-"+scheme,ui.CoreWebView2);
            }
        }
        await Eval("dismiss();act('themes');document.querySelector('[data-act=scheme][data-arg=light]').click()");
        await Task.Delay(310);
        await AssertUI("Immediate daylight switch","pref.theme.mode==='light'&&document.documentElement.classList.contains('daylight')&&document.querySelector('.presets button div').style.backgroundImage.includes('Day.svg')");
        await Snapshot("Palette",ui.CoreWebView2);
        await Eval("document.querySelector('[data-act=scheme][data-arg=dark]').click();dismiss()");
        await Eval("window.fontQA=[];Promise.all(['GlassCaveat','GlassMarck','GlassComfort','GlassLora'].map(name=>document.fonts.load('16px '+name,'Привет').then(v=>{if(v.length)fontQA.push(name)})))");
        await Task.Delay(650);
        Log("Fonts and JS "+await Eval("[fontQA,uiIssues]"));
        await AssertUI("Four included fonts and no JS errors","fontQA.length===4&&!uiIssues.length");
        Log("POLISH PASS");Close();
    }
}
#endif
