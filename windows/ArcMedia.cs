using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    // A media tab is not necessarily a single top-level <video>. Prefer
    // currently playing, audible media; also inspect same-origin frames and
    // open shadow roots. Cross-origin frames/WebAudio remain native-audio-only.
    const string MediaSelection=@"(()=>{const roots=[document],seen=new Set(),items=[];let budget=1400;
        for(let i=0;i<roots.length&&i<20&&items.length<64;i++){
            const root=roots[i];if(!root||seen.has(root))continue;seen.add(root);
            try{for(const media of root.querySelectorAll('audio,video')){if(items.length>=64)break;if(media.readyState>0)items.push(media)}
                for(const frame of root.querySelectorAll('iframe')){if(roots.length>=20)break;try{if(frame.contentDocument)roots.push(frame.contentDocument)}catch{}}
                const d=root.ownerDocument||root,w=d.createTreeWalker(root,1);let n;
                while(budget>0&&roots.length<20&&(n=w.nextNode())){budget--;if(n.shadowRoot)roots.push(n.shadowRoot)}
            }catch{}
        }
        const rank=v=>{const running=!v.paused&&!v.ended;let r=running?1000:0;
            if(running&&!v.muted&&v.volume>0)r+=500;if(v.readyState>=2)r+=100;
            if(v.tagName==='VIDEO')r+=Math.min(80,v.videoWidth*v.videoHeight/10000);
            if(Number.isFinite(v.duration)&&v.duration>=30)r+=50;
            if(v.currentTime>0&&!v.ended)r+=20;return r};
        items.sort((a,b)=>rank(b)-rank(a));
        const v=items[0],doc=v?.ownerDocument||document;
        return {items,v,doc}})()";
    const string MediaProbe=@"(async()=>{const {items,v,doc}="+MediaSelection+@";
        let m=null;try{m=doc.defaultView.navigator.mediaSession?.metadata||navigator.mediaSession?.metadata}catch{}
        const running=!!v&&!v.paused&&!v.ended,available=!!v;
        const clean=(x,max)=>String(x||'').replace(/[\u0000-\u001f\u007f]/g,' ').trim().slice(0,max);
        const explicitArt=[],normal=[];
        try{for(const item of Array.from(m?.artwork||[]).slice(-8).reverse())if(item?.src)explicitArt.push(item.src);
            if(v?.poster)explicitArt.push(v.poster);if(m||v){const og=doc.querySelector('meta[property=og:image]')?.content;if(og)explicitArt.push(og)}}catch{}
        let cover='';
        function bitmap(image){try{
            const iw=image.naturalWidth,ih=image.naturalHeight;if(!iw||!ih||iw>4096||ih>4096||iw*ih>9000000)return '';
            const canvas=doc.createElement('canvas');canvas.width=canvas.height=144;
            const ctx=canvas.getContext('2d',{alpha:false}),crop=Math.min(iw,ih);
            ctx.drawImage(image,(iw-crop)/2,(ih-crop)/2,crop,crop,0,0,144,144);
            const data=canvas.toDataURL('image/jpeg',.8);return /^data:image\/jpeg;base64,/.test(data)&&data.length<=100000?data:''
        }catch{return ''}}
        for(const raw of explicitArt.slice(0,8)){
            try{
                if(typeof raw!=='string'||raw.length>450000)continue;
                const u=new URL(raw,doc.baseURI);if(u.username||u.password)continue;
                const network=(u.protocol==='https:'||u.protocol==='http:')&&u.href.length<=2048;
                if(network&&normal.length<5&&!normal.includes(u.href))normal.push(u.href);
                // Never fetch a remote URL or read a video frame. Take a matching
                // already-rendered image or a bounded local raster data URI.
                const images=doc.images;let image=null;for(let i=0;i<images.length&&i<1200;i++){const x=images[i];if(x.complete&&x.naturalWidth&&(x.currentSrc===u.href||(!x.currentSrc&&x.src===u.href))){image=x;break}}
                if(image)cover=bitmap(image);
                if(!cover&&u.protocol==='data:'&&/^data:image\/(?:jpeg|png|webp);base64,[A-Za-z0-9+/=]+$/i.test(u.href)&&u.href.length<=450000){
                    const img=doc.createElement('img');img.src=u.href;try{await img.decode()}catch{}cover=bitmap(img);
                }
                if(cover){if(network&&normal[normal.length-1]===u.href)normal.pop();break}
            }catch{}
        }
        const seek=!!v&&Number.isFinite(v.duration)&&v.duration>0&&v.seekable.length>0;
        return {cover,art:normal,track:clean(m?.title||doc.title||document.title,160),
            artist:clean(m?.artist||m?.album||doc.location.hostname||location.hostname,110),
            available,playing:running,canPause:running,canPlay:available&&!running&&(!v.ended||seek),
            canSeek:seek,video:items.some(v=>v.tagName==='VIDEO'&&v.videoWidth>0&&!v.disablePictureInPicture),pip:!!doc.pictureInPictureElement}
        })()";
    sealed class MediaImageResponse{
        internal Page Page;
        internal ulong Nav;
        internal string Source,Uri;
        internal CoreWebView2WebResourceResponseView Response;
        internal string Cover;
        internal System.Threading.Tasks.Task<string> Reading;
    }
    const int MediaArtworkMax=1024*1024;
    // Keep references only to already received, small raster HTTP image
    // responses. Global bound 64; maximum 12 per foreground/audible tab.
    // No bytes are read unless the active site's declared artwork matches.
    readonly List<MediaImageResponse> mediaImageResponses=new List<MediaImageResponse>();
    void ForgetMediaArtwork(Page p){mediaImageResponses.RemoveAll(x=>x.Page==p);}
    void AttachMediaArtwork(Page p,CoreWebView2 c){
        if(p.id<=0||incognito)return;
        c.NavigationStarting+=delegate{ForgetMediaArtwork(p);};
        c.SourceChanged+=(s,e)=>{if(e.IsNewDocument)mediaImageResponses.RemoveAll(x=>x.Page==p&&x.Source!=c.Source);};
        p.view.Disposed+=delegate{ForgetMediaArtwork(p);};
        c.WebResourceResponseReceived+=(s,e)=>{
            try{
                if(!foreground.Contains(p.id)&&!c.IsDocumentPlayingAudio)return;
                string uri=e.Request.Uri;
                if(e.Request.Method!="GET"||uri.Length>2048||!IsWeb(uri)||!IsWeb(c.Source)||e.Response.StatusCode!=200)return;
                var h=e.Response.Headers;if(!h.Contains("Content-Type")||!h.Contains("Content-Length"))return;
                string type=h.GetHeader("Content-Type").Split(';')[0].Trim();
                int n;
                if(!(type.Equals("image/png",StringComparison.OrdinalIgnoreCase)||type.Equals("image/jpeg",StringComparison.OrdinalIgnoreCase))
                    ||!Int32.TryParse(h.GetHeader("Content-Length"),out n)||n<16||n>MediaArtworkMax)return;
                mediaImageResponses.RemoveAll(x=>x.Page==p&&(x.Nav!=p.navigation||x.Source!=c.Source||x.Uri==uri));
                while(mediaImageResponses.Count(x=>x.Page==p)>=12)mediaImageResponses.RemoveAt(mediaImageResponses.FindIndex(x=>x.Page==p));
                if(mediaImageResponses.Count>=64)mediaImageResponses.RemoveAt(0);
                mediaImageResponses.Add(new MediaImageResponse{Page=p,Nav=p.navigation,Source=c.Source,Uri=uri,Response=e.Response});
            }catch{}
        };
    }
    static bool MediaRasterBounds(byte[] b){
        if(b==null||b.Length<24||b.Length>MediaArtworkMax)return false;
        int w=0,h=0;
        if(b[0]==137&&b[1]==80&&b[2]==78&&b[3]==71&&b[4]==13&&b[5]==10&&b[6]==26&&b[7]==10&&
            b[12]==73&&b[13]==72&&b[14]==68&&b[15]==82){
            w=b[16]<<24|b[17]<<16|b[18]<<8|b[19];h=b[20]<<24|b[21]<<16|b[22]<<8|b[23];
        }else if(b[0]==255&&b[1]==216&&b[2]==255){
            int pos=2;
            while(pos+8<b.Length){
                if(b[pos++]!=255)return false;
                while(pos<b.Length&&b[pos]==255)pos++;
                if(pos>=b.Length)break;
                int marker=b[pos++];if(marker==217||marker==218)break;
                if(marker==1||(marker>=208&&marker<=215))continue;
                if(pos+1>=b.Length)break;
                int len=b[pos]<<8|b[pos+1];if(len<2||pos+len>b.Length)break;
                if((marker>=192&&marker<=195)||(marker>=197&&marker<=199)||(marker>=201&&marker<=203)||(marker>=205&&marker<=207)){
                    if(len<7)return false;h=b[pos+3]<<8|b[pos+4];w=b[pos+5]<<8|b[pos+6];break;
                }
                pos+=len;
            }
        }
        return w>0&&h>0&&w<=2048&&h<=2048&&(long)w*h<=4000000;
    }
    static string MediaResponseCover(byte[] bytes){
        if(!MediaRasterBounds(bytes))return "";
        using(var input=new MemoryStream(bytes,false))
        using(var image=Image.FromStream(input,false,true))
        using(var thumb=new Bitmap(144,144,System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        using(var g=Graphics.FromImage(thumb))
        using(var output=new MemoryStream()){
            int crop=Math.Min(image.Width,image.Height);g.Clear(Color.Black);
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(image,new Rectangle(0,0,144,144),new Rectangle((image.Width-crop)/2,(image.Height-crop)/2,crop,crop),GraphicsUnit.Pixel);
            thumb.Save(output,System.Drawing.Imaging.ImageFormat.Jpeg);
            return "data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
        }
    }
    async System.Threading.Tasks.Task<string> ReadReceivedMediaCover(MediaImageResponse hit){
        var response=hit.Response;hit.Response=null;
        if(response==null)return "";
        string cover="";
        try{
            var task=response.GetContentAsync();
            if(await System.Threading.Tasks.Task.WhenAny(task,System.Threading.Tasks.Task.Delay(700))!=task){
                // Dispose a late response stream without retaining its bytes.
                var ignored=task.ContinueWith(done=>{if(done.Status==System.Threading.Tasks.TaskStatus.RanToCompletion&&done.Result!=null)done.Result.Dispose();});
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-media-fixture")>=0)Log("Received artwork response timed out");
#endif
                return "";
            }
            using(var stream=await task){
                if(stream==null||!stream.CanRead){
#if TEST
                    if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-media-fixture")>=0)Log("Received artwork response stream unavailable");
#endif
                    return "";
                }
                using(var buffer=new MemoryStream()){
                    byte[] chunk=new byte[16384];int n;
                    while((n=stream.Read(chunk,0,chunk.Length))>0){if(buffer.Length+n>MediaArtworkMax)break;buffer.Write(chunk,0,n);}
                    if(n!=0)return "";
                    cover=MediaResponseCover(buffer.ToArray());
#if TEST
                    if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-media-fixture")>=0)Log("Received artwork bytes "+buffer.Length+" JPEG="+(cover.Length>0));
#endif
                }
            }
        }catch(Exception e){
#if TEST
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--arc-media-fixture")>=0)Log("Received artwork response inaccessible: "+e.GetType().Name);
#endif
        }
        finally{hit.Cover=cover;}
        return cover;
    }
    async System.Threading.Tasks.Task<string> ReceivedMediaCover(Page p,ulong nav,string source,object raw){
        if(incognito||raw==null)return "";
        var urls=raw as System.Collections.IEnumerable;if(urls==null||raw is string)return "";
        int tried=0;
        foreach(var value in urls){
            if(++tried>5)break;
            string uri=value as string;
            if(String.IsNullOrEmpty(uri)||uri.Length>2048)continue;
            var hit=mediaImageResponses.LastOrDefault(x=>x.Page==p&&x.Nav==nav&&x.Source==source&&x.Uri==uri);
            if(hit==null)continue;
            if(hit.Cover!=null){if(hit.Cover.Length!=0)return hit.Cover;continue;}
            if(hit.Reading==null){
                if(hit.Response==null)continue;
                hit.Reading=ReadReceivedMediaCover(hit);
            }
            // Share the single local response read between scans rather than
            // racing an in-progress read and reporting an empty cover.
            string cover=await hit.Reading;
            if(cover.Length>0)return cover;
        }
        return "";
    }
    bool centerScanning;
    bool MediaPage(Page p){
        return p!=null&&ModeActive&&!resetting&&p.id>0&&p.loaded&&!p.loading&&!p.view.IsDisposed&&p.view.CoreWebView2!=null&&!p.view.CoreWebView2.IsSuspended&&IsWeb(p.view.CoreWebView2.Source);
    }
    static bool MediaFlag(Args data,string key){return data!=null&&data.ContainsKey(key)&&data[key] is bool&&(bool)data[key];}
    async System.Threading.Tasks.Task<Args> ReadMediaProbe(CoreWebView2 c){
        var task=c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=MediaProbe,awaitPromise=true,returnByValue=true}));
        if(await System.Threading.Tasks.Task.WhenAny(task,System.Threading.Tasks.Task.Delay(500))!=task)return null;
        var response=json.Deserialize<Args>(await task);
        var result=response.ContainsKey("result")?response["result"] as Args:null;
        return result!=null&&result.ContainsKey("value")?result["value"] as Args:null;
    }
    static string MediaText(Args data,string key,int max){
        if(data==null||!data.ContainsKey(key))return "";
        string text=data[key] as string??"";
        if(text.Length>max)text=text.Substring(0,max);
        return new String(text.Select(ch=>Char.IsControl(ch)?' ':ch).ToArray()).Trim();
    }
    async void ScanMedia(int request){
        if(centerScanning||request<1)return;
        centerScanning=true;var rows=new List<object>();
        try{
            var candidates=pages.Values.Where(MediaPage).OrderByDescending(p=>(p.view.CoreWebView2.IsDocumentPlayingAudio?4:0)+(foreground.Contains(p.id)?2:0)).Take(24).ToArray();
            foreach(var p in candidates){
                if(!MediaPage(p))continue;
                var c=p.view.CoreWebView2;var nav=p.navigation;var uri=c.Source;
                Args data=null;try{data=await ReadMediaProbe(c);}catch{}
                if(!MediaPage(p)||p.navigation!=nav||c.Source!=uri)continue;
                string cover=MediaText(data,"cover",100000);
                if(!cover.StartsWith("data:image/jpeg;base64,",StringComparison.Ordinal))cover="";
                bool available=MediaFlag(data,"available"),playing=MediaFlag(data,"playing"),video=MediaFlag(data,"video"),pip=MediaFlag(data,"pip");
                bool audio=c.IsDocumentPlayingAudio,muted=c.IsMuted;
                if(!audio&&!available&&!pip&&!muted)continue;
                if(data!=null&&data.ContainsKey("art")){string declared=await ReceivedMediaCover(p,nav,uri,data["art"]);if(declared.Length>0)cover=declared;}
                if(!MediaPage(p)||p.navigation!=nav||c.Source!=uri)continue;
                string track=MediaText(data,"track",160),artist=MediaText(data,"artist",110);
                if(String.IsNullOrEmpty(track)){track=c.DocumentTitle??"";if(track.Length>160)track=track.Substring(0,160);track=new String(track.Select(ch=>Char.IsControl(ch)?' ':ch).ToArray()).Trim();}
                if(String.IsNullOrEmpty(artist))artist=new Uri(uri).Host;
                rows.Add(new{id=p.id,uri,cover,track,artist,available,playing=playing||audio,video,pip,audio,muted,
                    canPlay=MediaFlag(data,"canPlay")&&!audio,canPause=MediaFlag(data,"canPause"),canSeek=MediaFlag(data,"canSeek")});
            }
            Send("mediaCenterState",new{request,rows=rows.ToArray()});
        }catch{Send("mediaCenterState",new{request,rows=rows.ToArray()});}finally{centerScanning=false;}
    }
    async void MediaControl(Page p,string cmd,string uri){
        if(!MediaPage(p)||!String.Equals(uri,p.view.CoreWebView2.Source,StringComparison.Ordinal))return;
        if(cmd=="pip"){if(foreground.Contains(p.id))FloatVideo(p);return;}
        if(cmd=="mute"){p.view.CoreWebView2.IsMuted=!p.view.CoreWebView2.IsMuted;return;}
        string command;
        if(cmd=="rewind"||cmd=="forward"){
            command="(()=>{const {v}="+MediaSelection+";if(!v||!Number.isFinite(v.duration)||v.duration<=0||!v.seekable.length)return 'none';const lo=v.seekable.start(0),hi=v.seekable.end(v.seekable.length-1);v.currentTime=Math.max(lo,Math.min(hi,v.currentTime+"+(cmd=="rewind"?"(-10)":"10")+"));return 'ok'})()";
        }else if(cmd=="pause"){
            command="(()=>{const {v}="+MediaSelection+";if(!v||v.paused||v.ended)return 'none';v.pause();return 'ok'})()";
        }else if(cmd=="play"){
            command="(async()=>{const {v}="+MediaSelection+";if(!v||(!v.paused&&!v.ended))return 'none';try{await v.play();return 'ok'}catch{return 'blocked'}})()";
        }else return;
        try{
            var c=p.view.CoreWebView2;var nav=p.navigation;
            var result=await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=command,awaitPromise=true,returnByValue=true,userGesture=true}));
            if(!MediaPage(p)||p.navigation!=nav||c.Source!=uri)return;
            var response=json.Deserialize<Args>(result);
            var obj=response.ContainsKey("result")?response["result"] as Args:null;
            if(obj==null||!obj.ContainsKey("value")||Convert.ToString(obj["value"])!="ok")Note("Управление недоступно. Откройте вкладку.");
        }catch{Note("Управление сейчас недоступно.");}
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
