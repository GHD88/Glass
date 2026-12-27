#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    async Task<Page> StoreTestPage(string key){
        await Eval("if(modal)dismiss();window.qaStoreTab=createNewTab(true,'https://chromewebstore.google.com/detail/"+(key=="aapbdbdomjkkjkaonfhkkikfgjllcleb"?"google-translate/":"ublock-origin-lite/")+key+"?hl=en')");
        int id=Int32.Parse(await Eval("qaStoreTab"));
        for(int i=0;i<200;i++){
            Page candidate;
            if(i%20==0&&pages.TryGetValue(id,out candidate)&&candidate.view.CoreWebView2!=null){var c=candidate.view.CoreWebView2;Log("Test page "+id+" "+new Uri(c.Source).GetLeftPart(UriPartial.Path)+" loaded="+candidate.loaded+" loading="+candidate.loading+" nonce="+(candidate.storeNonce!=null));if(c.Source.StartsWith("https://chromewebstore.google.com/"))Log(await c.ExecuteScriptAsync("JSON.stringify({title:document.title,ready:document.readyState,buttons:[...document.querySelectorAll('button,[role=button]')].filter(e=>e.getBoundingClientRect().width>0).slice(0,20).map(e=>[e.innerText,e.getAttribute('aria-label')])})"));}
            if(pages.TryGetValue(id,out candidate)&&candidate.loaded&&!candidate.loading&&candidate.view.CoreWebView2!=null){var cc=candidate.view.CoreWebView2; if(cc.Source.StartsWith("https://consent.google.com/")){string rejected=await cc.ExecuteScriptAsync("(()=>{const b=[...document.querySelectorAll('button')].find(x=>/^(reject all|отклонить все|отклонить всё)$/i.test(x.innerText.trim()));if(!b)return false;b.click();return true})()"); if(rejected=="true"){Log("Test profile: optional cookies rejected");await Task.Delay(1500);}}}
            if(pages.TryGetValue(id,out candidate)&&candidate.loaded&&!candidate.loading&&candidate.storeNonce!=null){
                if(await candidate.view.CoreWebView2.ExecuteScriptAsync("!!(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]'))")=="true")return candidate;
            }
            await Task.Delay(150);
        }
        throw new InvalidOperationException("Store page not ready");
    }
    async Task StoreTestClick(Page p){
        var c=p.view.CoreWebView2;
        string raw=null;double[] point=null;
        for(int i=0;i<30;i++){raw=await c.ExecuteScriptAsync("(()=>{const b=(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]'));if(!b)return null;const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"); if(raw!="null"){point=json.Deserialize<double[]>(raw);if(point!=null&&point.Length==2)break;}if(i%10==0){Log("Button state "+raw+" "+await c.ExecuteScriptAsync("JSON.stringify({found:!!(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]')),bridge:typeof window.__glassStorePage,ready:document.readyState,buttons:[...document.querySelectorAll('button')].filter(e=>e.getBoundingClientRect().width>0).slice(0,12).map(e=>[e.innerText,e.disabled])})"));UpdateStoreOffer(p);} await Task.Delay(150);}
        Check("Visible direct button",point!=null&&point.Length==2);
        await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button="left",buttons=1,clickCount=1}));
        await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0],y=point[1],button="left",buttons=0,clickCount=1}));
        bool began=false;
        for(int i=0;i<100;i++){if(storeBusy){began=true;break;}await Task.Delay(100);}
        Check("Click triggers Glass download",began);
        for(int i=0;i<900&&storeBusy;i++)await Task.Delay(200);
        Check("Store action finished",!storeBusy);
    }
    async Task StoreBridgeFixture(){
        string google="aapbdbdomjkkjkaonfhkkikfgjllcleb",lite="ddkjiahejlhfcafbddmgiahcphecmpfh";
        Check("Store URL restricts detail",storePage.IsMatch("https://chromewebstore.google.com/detail/test/"+google+"?hl=ru")&&!storePage.IsMatch("https://chromewebstore.google.com/detail/"+google+"/reviews")&&!storePage.IsMatch("https://chromewebstore.google.com.evil.test/detail/"+google));
        foreach(string key in new[]{google,lite}){
            byte[] data=File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Root),key+".crx"));
            var dir=Path.Combine(Root,"testing","signed-crx-"+key);
            Directory.CreateDirectory(dir);await Task.Run(()=>StorePackage.Extract(data,key,dir));
            Check("Google signed package "+key,File.Exists(Path.Combine(dir,"manifest.json")));
            data[data.Length-1]^=1;bool rejected=false;
            try{StorePackage.Extract(data,key,dir+"-bad");}catch(InvalidDataException){rejected=true;}
            Check("Tampered package rejected "+key,rejected);
        }
        var p=await StoreTestPage(google);
        var c=p.view.CoreWebView2;var source=c.Source;
        Check("No content message or host objects",!c.Settings.IsWebMessageEnabled&&!c.Settings.AreHostObjectsAllowed);
        await Task.Delay(250);
        Check("No extra toolbar button",await Eval("$('installFromStore').hidden")=="true");
        Log("Before synthetic click "+await c.ExecuteScriptAsync("!!(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]'))")); await c.ExecuteScriptAsync("(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]')).click()"); Log("After synthetic click "+await c.ExecuteScriptAsync("!!(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]'))"));
        await Task.Delay(500);Check("Synthetic script click ignored",!storeBusy);
        Check("Request nonce not exposed",await c.ExecuteScriptAsync("typeof window.__glassStorePage.request==='undefined'")=="true"); await c.ExecuteScriptAsync("location.assign('https://glass.invalid/__store_install/00000000000000000000000000000000')");await Task.Delay(500);Check("Wrong nonce rejected",!storeBusy&&c.Source==source); await c.ExecuteScriptAsync("setTimeout(()=>location.assign("+json.Serialize(StoreRequestPrefix+p.storeNonce)+"),6500);true"); await Task.Delay(7300);Check("Delayed script navigation rejected",!storeBusy&&c.Source==source);
        testStoreReview=false;await StoreTestClick(p);
        Check("Cancel no install",!(await c.Profile.GetBrowserExtensionsAsync()).Any(x=>StoreKey(c.Profile,x.Id)==google));
        Check("Original page intact",c.Source==source);
        await Task.Delay(600);
        testStoreReview=true;await StoreTestClick(p);
        var ext=(await c.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x=>StoreKey(c.Profile,x.Id)==google);
        Check("Official Google extension installed",ext!=null&&ext.IsEnabled);
        await Task.Delay(650);
        Check("Page button installed state",await c.ExecuteScriptAsync("(window.__glassStorePage?.target?.()||document.querySelector('[data-glass-store-action]')).disabled")=="true");
        await Snapshot("StorePageInstalled",c);
        await ext.RemoveAsync();
        var second=await StoreTestPage(lite);
        await StoreTestClick(second);
        var ext2=(await second.view.CoreWebView2.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x=>StoreKey(second.view.CoreWebView2.Profile,x.Id)==lite);
        Check("Second official extension installed",ext2!=null&&ext2.IsEnabled);
        await ext2.RemoveAsync();
        Log("Store bridge done");Close();
    }
}
#endif