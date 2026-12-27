#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;
sealed partial class Glass {
    async Task DialogFitFixture(){
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}");
        await Eval("pref.theme.motion=false;document.body.classList.add('still');for(let i=0;i<15;i++)for(let j=0;j<3;j++){const id=++tabIdCounter;tabs.set(id,{room:0,title:'Long title '+ 'W'.repeat(85),uri:'https://example.test/long/'+i+'?q='+ 'a'.repeat(120),home:false,isLoading:false,audio:i===14,canGoBack:false,isFavorite:false})}drawTabs();updateNavigationUI();window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message))");
        int[][] sizes={new[]{1366,768},new[]{800,450},new[]{520,360},new[]{360,280}};
        string[] cases={"glassTabTools.duplicates()","glassTabTools.noise()","act('gMenu')","accountPanel(false,false)","accountPanel(true,false)","feedbackDialog()","profileMenu()","glassServicesHub.open()"};
        foreach(var size in sizes){
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=size[0],height=size[1],deviceScaleFactor=1,mobile=false}));
            await Task.Delay(350);
            await Eval("document.body.style.setProperty('--dockInset','32px')");
            foreach(var expr in cases){
                await Eval("if(modal)dismiss();"+expr);
                await Task.Delay(220);
                Check("Bounds "+expr+" "+size[0]+"x"+size[1],await Eval("(()=>{let d=$('dialog'),c=d.querySelector('.content'),r=d.getBoundingClientRect();return !$('overlay').hidden&&r.left>=-1&&r.right<=innerWidth+1&&r.top>=-1&&r.bottom<=innerHeight+1&&c.scrollWidth<=c.clientWidth+2})()")=="true");
                if(expr.StartsWith("glassTabTools.duplicates")){
                    Check("Scrollable and footer visible",await Eval("(()=>{let s=document.querySelector('.gtScroll'),f=$('gtConfirmClose');return s.clientHeight>=40&&s.scrollHeight>s.clientHeight&&f.getBoundingClientRect().bottom<=innerHeight-32+1})()")=="true");
                    await Eval("window.cb=[...$('gtDupGroups').querySelectorAll('input')].pop();cb.scrollIntoView({block:'center'});cb.click()");
                    Check("Last selection accessible",await Eval("cb.checked&&!$('gtConfirmClose').disabled&&document.querySelectorAll('#gtDupGroups input:checked').length===1")=="true");
                    await Eval("cb.click()");
                    Check("Unselect disables confirmation",await Eval("$('gtConfirmClose').disabled")=="true");
                    await Snapshot("DialogFit-"+size[0],ui.CoreWebView2);
                }
            }
        }
        await Eval("if(modal)dismiss();glassTabTools.duplicates();let boxes=[...$('gtDupGroups').querySelectorAll('input')];for(let i=0;i<27;i++)boxes[i].click()");
        Check("Limit 25",await Eval("document.querySelectorAll('#gtDupGroups input:checked').length===25")=="true");
        await Eval("window.qaBefore=[...tabs.keys()];window.qaChosen=Number(document.querySelector('#gtDupGroups input:checked').dataset.gtClose);for(let e of [...document.querySelectorAll('#gtDupGroups input:checked')].slice(1))e.click();$('gtConfirmClose').click()");
        Check("Only selected synthetic duplicate closed",await Eval("JSON.stringify(qaBefore.filter(id=>!tabs.has(id)))===JSON.stringify([qaChosen])")=="true");
        Check("No JS errors",await Eval("qaErrors.length===0")=="true");
        Log("DialogFit done");Close();
    }
}
#endif