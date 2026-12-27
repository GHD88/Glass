using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    const string MediaProbe=@"(()=>{const a=[...document.querySelectorAll('audio,video')].filter(v=>v.readyState>0);const v=a.find(v=>!v.paused&&!v.ended)||a[0];const m=navigator.mediaSession?.metadata;
        let cover='';
        try{
            const art=m?.artwork?.slice(-1)[0]?.src||v?.poster||document.querySelector('meta[property=og:image]')?.content;
            if(art){const u=new URL(art,location.href);const img=[...document.images].find(i=>i.complete&&i.naturalWidth&&i.currentSrc===u.href);
            const canvas=document.createElement('canvas');canvas.width=canvas.height=144;
            const ctx=canvas.getContext('2d');
            if(img||v?.videoWidth){ctx.drawImage(img||v,0,0,144,144);cover=canvas.toDataURL('image/jpeg',.78)}}
        }catch{}
        return {cover,track:String(m?.title||document.title).slice(0,160),artist:String(m?.artist||location.hostname).slice(0,110),available:!!v,playing:!!v&&!v.paused&&!v.ended,video:a.some(v=>v.tagName==='VIDEO'&&v.videoWidth>0&&!v.disablePictureInPicture),pip:!!document.pictureInPictureElement}})()";
    bool centerScanning;
    bool MediaPage(Page p){
        return p!=null&&ModeActive&&!resetting&&p.id>0&&p.loaded&&!p.loading&&!p.view.IsDisposed&&p.view.CoreWebView2!=null&&!p.view.CoreWebView2.IsSuspended&&IsWeb(p.view.CoreWebView2.Source);
    }
    async void ScanMedia(int request){
        if(centerScanning||request<1)return;
        centerScanning=true;var rows=new List<object>();
        try{
            var candidates=pages.Values.Where(MediaPage).OrderByDescending(p=>foreground.Contains(p.id)||p.view.CoreWebView2.IsDocumentPlayingAudio).Take(24).ToArray();
            foreach(var p in candidates){
                if(!MediaPage(p))continue;
                var c=p.view.CoreWebView2;var nav=p.navigation;var uri=c.Source;
                string cover="",track="",artist="";
                bool available=false,playing=false,video=false,pip=false;
                try{
                    var task=c.ExecuteScriptAsync(MediaProbe);
                    if(await System.Threading.Tasks.Task.WhenAny(task,System.Threading.Tasks.Task.Delay(350))==task){
                        var data=json.Deserialize<Args>(await task);
                        if(data!=null){
                            cover=Convert.ToString(data["cover"]);track=Convert.ToString(data["track"]);artist=Convert.ToString(data["artist"]);
                            available=data.ContainsKey("available")&&Convert.ToBoolean(data["available"]);
                            playing=data.ContainsKey("playing")&&Convert.ToBoolean(data["playing"]);
                            video=data.ContainsKey("video")&&Convert.ToBoolean(data["video"]);
                            pip=data.ContainsKey("pip")&&Convert.ToBoolean(data["pip"]);
                        }
                    }
                }catch{}
                if(!MediaPage(p)||p.navigation!=nav||c.Source!=uri)continue;
                bool audio=c.IsDocumentPlayingAudio,muted=c.IsMuted;
                if(audio||available||pip||muted)rows.Add(new{id=p.id,uri,cover,track,artist,available,playing,video,pip,audio,muted});
            }
            Send("mediaCenterState",new{request,rows=rows.ToArray()});
        }catch{Send("mediaCenterState",new{request,rows=rows.ToArray()});}finally{centerScanning=false;}
    }
    async void MediaControl(Page p,string cmd,string uri){
        if(!MediaPage(p)||!String.Equals(uri,p.view.CoreWebView2.Source,StringComparison.Ordinal))return;
        if(cmd=="pip"){if(foreground.Contains(p.id))FloatVideo(p);return;}
        if(cmd=="mute"){p.view.CoreWebView2.IsMuted=!p.view.CoreWebView2.IsMuted;return;}
        if(cmd=="rewind"||cmd=="forward"){
            try{await p.view.CoreWebView2.ExecuteScriptAsync("(()=>{const list=[...document.querySelectorAll('audio,video')].filter(v=>v.readyState>0);const v=list.find(v=>!v.paused)||list[0];if(v&&Number.isFinite(v.duration))v.currentTime=Math.max(0,Math.min(v.duration,v.currentTime+"+(cmd=="rewind"?"(-10)":"10")+"))})()");}catch{}
            return;
        }
        if(cmd!="pause" &&cmd!="play")return;
        try{
            var c=p.view.CoreWebView2;var nav=p.navigation;
            string command=cmd=="pause"?"(()=>{const v=[...document.querySelectorAll('audio,video')].find(v=>!v.paused&&!v.ended);if(!v)return 'none';v.pause();return 'ok'})()":
              "(async()=>{const v=[...document.querySelectorAll('audio,video')].find(v=>v.readyState>0&&v.paused&&!v.ended);if(!v)return 'none';try{await v.play();return 'ok'}catch{return 'blocked'}})()";
            var result=await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=command,awaitPromise=true,returnByValue=true,userGesture=true}));
            if(!MediaPage(p)||p.navigation!=nav||c.Source!=uri)return;
            var response=json.Deserialize<Args>(result);
            var obj=response.ContainsKey("result")?response["result"] as Args:null;
            if(obj==null||!obj.ContainsKey("value")||Convert.ToString(obj["value"])!="ok")Note("Плеер не выполнил команду. Откройте страницу.");
        }catch{Note("Команда плеера недоступна.");}
    }
    async void CaptureFullShot(Page p,int request){
        if(request<=0)return;
        if(shotBusy||shotExport){Send("screenshotResult",new{request,error="Дождитесь предыдущего снимка."});return;}
        shotRequest=request;ClearQuickShot();
        if(!MediaPage(p)||!layout.ContainsKey(p.id)||!foreground.Contains(p.id)||Frame.WindowState==FormWindowState.Minimized){
            Send("screenshotResult",new{request,error="Откройте сайт и дождитесь загрузки."});return;
        }
        var c=p.view.CoreWebView2;var uri=c.Source;var nav=p.navigation;shotBusy=true;
        try{
            var metrics=json.Deserialize<Args>(await c.CallDevToolsProtocolMethodAsync("Page.getLayoutMetrics","{}"));
            var size=metrics["cssContentSize"] as Args;
            if(size==null)throw new InvalidOperationException();
            double width=Math.Ceiling(Convert.ToDouble(size["width"])),height=Math.Ceiling(Convert.ToDouble(size["height"]));
            if(!FullShotBounds(width,height)){Send("screenshotResult",new{request,error="Страница слишком велика для безопасного снимка (8192 × 16000, до 22 Мп). Сделайте обычный снимок."});return;}
            if(!ShotCurrent(p,nav,uri)||!foreground.Contains(p.id)||shotRequest!=request)return;
            var data=json.Deserialize<Args>(await c.CallDevToolsProtocolMethodAsync("Page.captureScreenshot",json.Serialize(new{format="png",fromSurface=true,captureBeyondViewport=true,clip=new{x=0,y=0,width,height,scale=1}})));
            if(shotRequest!=request||!ShotCurrent(p,nav,uri)||!foreground.Contains(p.id))return;
            string b64=Convert.ToString(data["data"]);if(b64.Length>30000000)throw new InvalidOperationException();
            using(var stream=new MemoryStream(Convert.FromBase64String(b64)))
            using(var bitmap=Image.FromStream(stream,false,true)){
                if(!FullShotBounds(bitmap.Width,bitmap.Height))throw new InvalidOperationException();
                var preview=ScreenshotPreview(bitmap);
                quickShot=new Shot{Request=request,Navigation=nav,Page=p,Uri=uri,Image=new Bitmap(bitmap)};
                shotExpiry=new Timer{Interval=120000};shotExpiry.Tick+=delegate{ClearQuickShot();shotRequest=0;if(ready)Send("screenshotResult",new{request,error="Предпросмотр устарел."});};shotExpiry.Start();
                Send("screenshotResult",new{request,preview,width=bitmap.Width,height=bitmap.Height,full=true});
            }
        }catch{if(shotRequest==request){ClearQuickShot();Send("screenshotResult",new{request,error="Не удалось захватить всю страницу. Используйте обычный снимок."});}}
        finally{shotBusy=false;}
    }
    static bool FullShotBounds(double w,double h){return w>=2&&h>=2&&w<=8192&&h<=16000&&w*h<=22000000;}
    void SavePdfMarks(Args a){
        if(incognito||!ModeActive)return;
        string data=a.ContainsKey("data")?Convert.ToString(a["data"]):"";
        if(data.Length<2||data.Length>500000)return;
        try{
            var parsed=json.Deserialize<Args>(data);
            if(!parsed.ContainsKey("format")||Convert.ToString(parsed["format"])!="glass-pdf-marks-v1")return;
            using(var picker=new SaveFileDialog{FileName="Glass-PDF-marks.json",Filter="Заметки PDF (JSON)|*.json",DefaultExt="json",AddExtension=true,OverwritePrompt=true,CheckPathExists=true,RestoreDirectory=true}){
                if(picker.ShowDialog(Frame)!=DialogResult.OK)return;
                File.WriteAllText(picker.FileName,data,new System.Text.UTF8Encoding(false));
            }
            Note("Заметки и выделения сохранены в отдельный JSON.");
        }catch{Note("Не удалось сохранить заметки PDF.");}
    }
}
