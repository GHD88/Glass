using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    readonly HashSet<string> installedStoreIds=new HashSet<string>();
    const string StorePageScript=@"(()=>{
    const req=__REQUEST__,id=__ID__,busy=__BUSY__,installed=__INSTALLED__;
    const match=()=>location.origin==='https://chromewebstore.google.com'&&
        location.pathname.match(/^\/detail\/(?:[^/?#]+\/)?([a-p]{32})\/?$/)?.[1]===id;
    if(window!==window.top||!match())return false;
    const prev=window.__glassStorePage;
    if(prev&&prev.id===id&&typeof prev.matches==='function'&&prev.matches(req)){
        prev.state(busy,installed);return prev.bind();
    }
    if(prev)prev.dispose();
    const labels=new Set(['установить','добавить в chrome','добавить в хром','add to chrome','install','add extension']);
    let activeButton=null,isBusy=busy,isInstalled=installed,observer=null,clickedAt=null;
    const normalize=s=>String(s||'').trim().replace(/\s+/g,' ').toLowerCase();
    const update=()=>{
        if(!activeButton?.isConnected)return;
        const blocked=isBusy||isInstalled;
        if(activeButton.disabled!==blocked)activeButton.disabled=blocked;
        const aria=blocked?'true':'false';
        if(activeButton.getAttribute('aria-disabled')!==aria)activeButton.setAttribute('aria-disabled',aria);
        if(activeButton.style.pointerEvents!==(blocked?'none':'auto'))activeButton.style.pointerEvents=blocked?'none':'auto';
        const title=isInstalled?'Installed in Glass':isBusy?'Glass: checking package':'Glass: install after reviewing permissions';
        if(activeButton.title!==title)activeButton.title=title;
        if(activeButton.style.backgroundColor!=='rgb(101, 64, 202)')activeButton.style.backgroundColor='#6540ca';
        if(activeButton.style.color!=='white')activeButton.style.color='white';
    };
    const state=(b,i)=>{isBusy=b;isInstalled=i;update();};
    const bind=()=>{
        if(!match())return false;
        if(activeButton?.isConnected&&activeButton.getBoundingClientRect().width>0&&activeButton.getBoundingClientRect().height>0){update();return true;}
        const candidates=[...document.querySelectorAll('button,[role=""button""]')].filter(el=>{
            if(el.hasAttribute('data-glass-store-action'))return true;
            const text=normalize(el.innerText),aria=normalize(el.getAttribute('aria-label'));
            const rect=el.getBoundingClientRect();
            return rect.width>0&&rect.height>0&&(labels.has(text)||labels.has(aria));
        });
        if(candidates.length!==1)return false;
        activeButton=candidates[0];
        activeButton.dataset.glassStoreAction='true';
        update();
        return true;
    };
    const click=e=>{
        if(!match()||!activeButton||!e.composedPath().includes(activeButton))return;
        e.preventDefault();e.stopImmediatePropagation();
        if(!e.isTrusted||isBusy||isInstalled)return;
        clickedAt=performance.now();
        location.assign(req);
    };
    const consumeClick=()=>{
        const at=clickedAt;clickedAt=null;
        return at!==null&&performance.now()-at<3000&&match()&&!isBusy&&!isInstalled;
    };
    window.addEventListener('click',click,true);
    observer=new MutationObserver(bind);
    observer.observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:['disabled','aria-disabled']});
    window.__glassStorePage=Object.freeze({id,matches:value=>value===req,bind,state,consumeClick,target:()=>activeButton?.isConnected?activeButton:null,dispose:()=>{observer.disconnect();window.removeEventListener('click',click,true)}});
    return bind();
})()";
    const string StoreRequestPrefix="https://glass.invalid/__store_install/";
    bool HandleStoreRequest(Page site,CoreWebView2 core,CoreWebView2NavigationStartingEventArgs e){
        if(!e.Uri.StartsWith(StoreRequestPrefix,StringComparison.Ordinal))return false;
        e.Cancel=true;
        var id=storePage.Match(core.Source??"").Groups[1].Value;
        if(!e.IsUserInitiated||incognito||storeBusy||changingExtensions||id==""||id!=site.storeBridgeId||site.storeNonce==null||
            e.Uri!=StoreRequestPrefix+site.storeNonce||site.loading||!site.loaded||!site.view.Visible||!ModeActive)return true;
        var nonce=site.storeNonce;
#if TEST
        Log("Store bridge request from user navigation="+e.IsUserInitiated);
#endif
        // Navigation is cancelled before network access. No web-message or host-object bridge
        // is exposed to content. The package ID comes from the current store URL, and
        // installing still requires native review of the signed package and permissions.
        BeginInvoke(new Action(async ()=>{
            // Some WebView2 builds also mark delayed navigations as user initiated.
            if(IsDisposed||Disposing||site.view.IsDisposed||site.storeNonce!=nonce)return;
            try{
                if(await core.ExecuteScriptAsync("window.__glassStorePage?.consumeClick?.()===true")!="true")return;
                if(!IsDisposed&&!Disposing&&!site.view.IsDisposed&&site.storeNonce==nonce&&
                    site.view.Visible&&ModeActive&&!storeBusy&&!changingExtensions&&!site.loading&&
                    storePage.Match(core.Source??"").Groups[1].Value==id)StoreInstall(site);
            }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        }));
        return true;
    }
    void ResetStoreBridge(Page site){
        site.storeEpoch++;site.storeNonce=null;site.storeBridgeId=null;
        Send("storeDirect",new{tabId=site.id,ready=true});
    }
    async void UpdateStoreOffer(Page site){
        if(incognito||site==null||site.view==null||site.view.IsDisposed||site.view.CoreWebView2==null)return;
        var core=site.view.CoreWebView2;
        var id=storePage.Match(core.Source??"").Groups[1].Value;
        if(id==""||site.loading){ResetStoreBridge(site);return;}
        if(site.storeBridgeId!=id||site.storeNonce==null){
            site.storeBridgeId=id;site.storeNonce=Guid.NewGuid().ToString("N");
        }
        var nonce=site.storeNonce;
        int epoch=++site.storeEpoch;
        try{
            var installed=installedStoreIds.Contains(id);
            if(!installed&&!storeBusy){
                var list=await core.Profile.GetBrowserExtensionsAsync();
                foreach(var addon in list)if(StoreKey(core.Profile,addon.Id)==id){installedStoreIds.Add(id);installed=true;break;}
            }
            if(site.view.IsDisposed||site.storeEpoch!=epoch||site.storeNonce!=nonce||storePage.Match(core.Source??"").Groups[1].Value!=id)return;
            string script=StorePageScript.Replace("__REQUEST__",json.Serialize(StoreRequestPrefix+nonce))
                .Replace("__ID__",json.Serialize(id)).Replace("__BUSY__",storeBusy?"true":"false")
                .Replace("__INSTALLED__",installed?"true":"false");
            for(int i=0;i<4;i++){
                if(i>0)await System.Threading.Tasks.Task.Delay(i==1?250:700);
                if(site.view.IsDisposed||site.storeEpoch!=epoch||site.storeNonce!=nonce||storePage.Match(core.Source??"").Groups[1].Value!=id)return;
                string result=await core.ExecuteScriptAsync(script);
                if(result=="true"){Send("storeDirect",new{tabId=site.id,ready=true});return;}
            }
            Send("storeDirect",new{tabId=site.id,ready=false});
        }catch(Exception error){
            System.Diagnostics.Debug.WriteLine(error);
            if(!site.view.IsDisposed&&site.storeEpoch==epoch)Send("storeDirect",new{tabId=site.id,ready=false});
        }
    }

    Form addonWindow;
    async void FitAddon(Form window,WebView2 view){
        try{
            for(int i=0;i<3;i++){
                await System.Threading.Tasks.Task.Delay(i==0?80:420);
                if(window.IsDisposed||view.IsDisposed||window!=addonWindow)return;
                var core=view.CoreWebView2;
                if(!core.Source.StartsWith("chrome-extension://",StringComparison.Ordinal))return;
                var result=await core.ExecuteScriptAsync(@"(()=>{
                    const body=document.body, rects=[...body.children].map(c=>c.getBoundingClientRect()).filter(r=>r.height>0);
                    const bottom=rects.reduce((n,r)=>Math.max(n,r.bottom),0);
                    return [Math.ceil(Math.max(body.scrollWidth,document.documentElement.scrollWidth)),
                        Math.ceil(Math.max(bottom,body.getBoundingClientRect().height,body.scrollHeight))];
                })()");
                if(window.IsDisposed||view.IsDisposed||window!=addonWindow)return;
                int[] size=json.Deserialize<int[]>(result);
                if(size==null||size.Length!=2)continue;
                var area=Screen.FromControl(Frame).WorkingArea;
                double scale;
                using(var graphics=view.CreateGraphics())scale=graphics.DpiX/96.0*view.ZoomFactor;
                int right=window.Right;
                int width=Math.Min(area.Width-40,(int)(Math.Min(800,Math.Max(320,size[0]))*scale));
                int height=Math.Min(area.Height-70,(int)(Math.Min(650,Math.Max(150,size[1]+4))*scale));
                window.ClientSize=new Size(width,height);
                window.Location=new Point(Math.Max(area.Left,Math.Min(right,area.Right)-window.Width),
                    Math.Max(area.Top,Math.Min(window.Top,area.Bottom-window.Height)));
            }
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
    }
    async void LaunchAddon(string id){
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-p]{32}$"))return;
        if(addonWindow!=null&&!addonWindow.IsDisposed){
            bool same=Equals(addonWindow.Tag,id);
            addonWindow.Close();if(same)return;
        }
        var win=new Form{StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Text="Glass",Tag=id,
            FormBorderStyle=FormBorderStyle.SizableToolWindow,ClientSize=new Size(398,160)};
        addonWindow=win;
        var v=new WebView2{Dock=DockStyle.Fill};
        win.Controls.Add(v);
        var bounds=Screen.FromControl(Frame).WorkingArea;
        win.Location=new Point(Math.Max(bounds.Left,Math.Min(Frame.Right-445,bounds.Right-win.Width)),Math.Max(bounds.Top,Math.Min(Frame.Top+86,bounds.Bottom-win.Height)));
        win.Show(Frame);
        try{
            await InitializeView(v,await content);
            if(win.IsDisposed)return;
            var c=v.CoreWebView2;
            var ext=(await c.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x=>x.Id==id&&x.IsEnabled);
            if(win.IsDisposed)return;
            if(ext==null||!File.Exists(Marker(c.Profile,id)))throw new InvalidDataException();
            win.Text=ext.Name;
            var key=StoreKey(c.Profile,id);
            var folder=key==""?File.ReadAllText(Marker(c.Profile,id)):Path.Combine(StoreRoot(c.Profile),key);
            if(!Path.IsPathRooted(folder))throw new InvalidDataException();
            var manifest=json.Deserialize<Args>(File.ReadAllText(Path.Combine(folder,"manifest.json")));
            string path="";
            foreach(var pair in new[]{"action/default_popup","browser_action/default_popup","options_ui/page"}){
                string[] parts=pair.Split('/');
                if(!manifest.ContainsKey(parts[0]))continue;
                var section=manifest[parts[0]] as Args;
                if(section!=null&&section.ContainsKey(parts[1]))path=Convert.ToString(section[parts[1]]);
                if(path!="")break;
            }
            if(path==""&&manifest.ContainsKey("options_page"))path=Convert.ToString(manifest["options_page"]);
            if(String.IsNullOrWhiteSpace(path))throw new InvalidDataException();
            string origin="chrome-extension://"+id+"/";
            c.Settings.IsWebMessageEnabled=false;
            c.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(origin,StringComparison.Ordinal)){e.Cancel=true;if(IsWeb(e.Uri))Send("popup",new{uri=e.Uri});}};
            string backgroundMarker=await AttachBackgroundLinks(c);
            if(win.IsDisposed)return;
            c.NewWindowRequested+=(s,e)=>HandleLinkPopup(e,backgroundMarker,c);
            c.PermissionRequested+=(s,e)=>e.State=Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
            c.NavigationCompleted+=(s,e)=>{if(!win.IsDisposed&&!e.IsSuccess&&e.WebErrorStatus!=Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.OperationCanceled){win.Close();Note("WebView2 не открыл окно расширения.");}};
            c.NavigationCompleted+=(s,e)=>{if(e.IsSuccess&&!win.IsDisposed)FitAddon(win,v);};
            c.Navigate(origin+path.TrimStart('/'));
            win.Deactivate+=delegate{if(!win.IsDisposed)win.Close();};
        }catch(Exception){if(!win.IsDisposed){win.Close();Note("У расширения нет доступного окна или страницы настроек.");}}
    }
}
