using System;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    readonly Timer watchCtrl=new Timer{Interval=25},powerCheck=new Timer{Interval=10000};
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus([System.Runtime.InteropServices.Out] byte[] status);
    bool? frozen;
    void RefreshPower(){
        if(!ready)return;
        var state=new byte[12];
        bool stop=!ModeActive||Frame.WindowState==FormWindowState.Minimized||Form.ActiveForm!=Frame||
            (GetSystemPowerStatus(state)&&state[3]==1);
        if(frozen==stop)return;
        frozen=stop;Send("wallPower",new{stop});
    }
    void StartIdeas(){
        Activated+=delegate{RefreshPower();};
        Deactivate+=delegate{RefreshPower();};
        Resize+=delegate{RefreshPower();};
        powerCheck.Tick+=delegate{RefreshPower();};
        powerCheck.Start();
        watchCtrl.Tick+=delegate{
            if((ModifierKeys&Keys.Control)!=0)return;
            watchCtrl.Stop();Send("chooseRecent",new{});
        };
        FormClosed+=delegate{watchCtrl.Dispose();powerCheck.Dispose();};
    }
    async void CheckPlaying(Page p){
        if(p==null||!p.loaded||p.id<1||p.view.IsDisposed)return;
        try{
            var c=p.view.CoreWebView2;
            var url=c.Source;
            if(c.IsSuspended||!IsWeb(url))return;
            var ok=await c.ExecuteScriptAsync("!!(document.pictureInPictureEnabled&&!document.pictureInPictureElement&&[...document.querySelectorAll('video')].some(v=>!v.paused&&!v.ended&&v.videoWidth&&!v.disablePictureInPicture))");
            #if TEST
            if(ok=="true")Log("Media tab "+p.id);
#endif
            if(ok!="true"||p.view.IsDisposed||url!=c.Source)return;
            const string openVideo=@"(async()=>{
                if(document.fullscreenElement||document.pictureInPictureElement)return 'busy';
                const video=[...document.querySelectorAll('video')].filter(v=>!v.paused&&!v.ended&&v.videoWidth&&!v.disablePictureInPicture).sort((a,b)=>b.clientWidth*b.clientHeight-a.clientWidth*a.clientHeight)[0];
                if(!video)return 'stopped';
                try{await video.requestPictureInPicture();return 'playing'}catch(e){return e.name}
            })()";
            var result=await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=openVideo,awaitPromise=true,returnByValue=true}));
#if TEST
            Log("Auto video response "+result);
#endif
            await System.Threading.Tasks.Task.Delay(420);
            if(p.view.IsDisposed||url!=c.Source||Protected(p))return;
            if(await c.ExecuteScriptAsync("!!document.pictureInPictureElement")=="true"){
                p.checkVideo=true;Note("Видео поверх окон");
            }else Send("pipOffer",new{tabId=p.id,uri=url});
        }catch(Exception){}
    }
    async void AccessCard(Page p,Args a){
        if(p==null||!p.loaded||p.id<1||p.view.IsDisposed)return;
        try{
            var c=p.view.CoreWebView2;
            var uri=c.Source;
            if(!IsWeb(uri)||uri!=Convert.ToString(a["uri"]))return;
            var origin=new Uri(uri).GetLeftPart(UriPartial.Authority);
            var profile=c.Profile;
            var settings=await profile.GetNonDefaultPermissionSettingsAsync();
            if(p.view.IsDisposed||c.Source!=uri)return;
            var list=settings.Where(x=>String.Equals(x.PermissionOrigin.TrimEnd('/'),origin,StringComparison.OrdinalIgnoreCase)).ToList();
            if(a.ContainsKey("kind")){
                var item=list.FirstOrDefault(x=>x.PermissionKind.ToString()==Convert.ToString(a["kind"]));
                if(item==null)return;
                await profile.SetPermissionStateAsync(item.PermissionKind,item.PermissionOrigin,CoreWebView2PermissionState.Default);
                a.Remove("kind");AccessCard(p,a);return;
            }
            Send("accessData",new{tabId=p.id,uri,items=list.Select(x=>new{kind=x.PermissionKind.ToString(),allowed=x.PermissionState==CoreWebView2PermissionState.Allow}).ToArray()});
        }catch(Exception){Send("accessData",new{tabId=p.id,failed=true});}
    }
}
