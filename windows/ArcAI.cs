using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using Point=System.Drawing.Point;
using Size=System.Drawing.Size;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Windows.Foundation;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Windows.Graphics.Imaging;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    // All content stays in this process, Windows OCR or explicitly selected
    // loopback Ollama. A remote image search requires a second user click.
    sealed class ArcTarget {
        public Page page; public ulong nav; public string uri,token,kind,src;
        public Rectangle crop; public DateTime until;
    }
    ArcTarget arcTarget;
    byte[] arcImage;
    string arcImageToken="";
    bool arcBusy,arcProbe,arcPageScoped;
    HashSet<string> arcModels=new HashSet<string>();
    CancellationTokenSource arcCancel;
    System.Windows.Forms.Timer arcHoverTimer;
    Panel arcHover;
    ArcTarget arcHoverTarget;
    Point arcLastPoint;
    DateTime arcMoveAt;
    bool arcImageOn=true,arcSearchOn=true,arcOcrOn=true,arcTranslateOn=true;
    HashSet<string> arcExcluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool ArcCurrent(Page p,ulong nav,string uri) {
        return ShotCurrent(p,nav,uri)&&foreground.Contains(p.id);
    }
    bool ArcTargetValid(ArcTarget t){
        return t!=null&&DateTime.UtcNow<t.until&&ArcCurrent(t.page,t.nav,t.uri);
    }
    bool ArcPage(Page p){
        return p!=null&&p.id>0&&p.loaded&&!p.loading&&!p.view.IsDisposed&&p.view.Visible&&foreground.Contains(p.id)&&IsWeb(p.view.CoreWebView2.Source)&&ModeActive&&!FrameIconic();
    }
    static string ArcString(Args a,string key,int max){
        object raw;if(!a.TryGetValue(key,out raw)||!(raw is string))return "";
        var text=(string)raw;return text.Length<=max?text:"";
    }
    bool ArcDomainAllowed(Page p){
        if(!ArcPage(p)||incognito||!arcImageOn)return false;
        try{return !arcExcluded.Contains(new Uri(p.view.CoreWebView2.Source).IdnHost);}catch{return false;}
    }
    void ArcPrefs(Args a){
        arcImageOn=!incognito&&a.ContainsKey("enabled")&&Convert.ToBoolean(a["enabled"]);
        arcSearchOn=a.ContainsKey("search")&&Convert.ToBoolean(a["search"]);
        arcOcrOn=a.ContainsKey("ocr")&&Convert.ToBoolean(a["ocr"]);
        arcTranslateOn=a.ContainsKey("translate")&&Convert.ToBoolean(a["translate"]);
        arcExcluded.Clear();
        object raw;
        if(a.TryGetValue("excluded",out raw)&&raw is System.Collections.ArrayList)
            foreach(object x in (System.Collections.ArrayList)raw){
                string host=Convert.ToString(x);
                if(host.Length<=253&&Uri.CheckHostName(host)!=UriHostNameType.Unknown&&arcExcluded.Count<250)arcExcluded.Add(host);
            }
        ArcHideHover();
        if(arcHoverTimer==null){
            arcHoverTimer=new System.Windows.Forms.Timer{Interval=230};
            arcHoverTimer.Tick+=delegate{ArcHoverTick();};
            FormClosed+=delegate{arcHoverTimer.Dispose();ArcHideHover();if(arcCancel!=null)arcCancel.Cancel();};
        }
        if(arcImageOn)arcHoverTimer.Start();else arcHoverTimer.Stop();
    }
    void ArcHideHover(){
        if(arcHover!=null){arcHover.Dispose();arcHover=null;}
        arcHoverTarget=null;
    }
    async void ArcHoverTick(){
        if(!aiPageAccess)return;
        if(arcProbe||arcBusy||!arcImageOn||incognito||FrameIconic()||!ModeActive||!Frame.ContainsFocus){ArcHideHover();return;}
        var pt=Cursor.Position;
        if(arcHover!=null){
            if(ArcTargetValid(arcHoverTarget)){
                var panelBounds=arcHover.RectangleToScreen(arcHover.ClientRectangle);
                if(panelBounds.Contains(pt))return;
                var r=arcHoverTarget.page.view.RectangleToScreen(arcHoverTarget.crop);
                if(r.Contains(pt))return;
            }
            ArcHideHover();
        }
        if(pt!=arcLastPoint){arcLastPoint=pt;arcMoveAt=DateTime.UtcNow;return;}
        if((DateTime.UtcNow-arcMoveAt).TotalMilliseconds<360||(DateTime.UtcNow-arcMoveAt).TotalSeconds>1.3)return;
        var p=pages.Values.FirstOrDefault(x=>ArcDomainAllowed(x)&&x.view.RectangleToScreen(x.view.ClientRectangle).Contains(pt));
        if(p==null)return;
        var cp=p.view.PointToClient(pt);
        if(p.view.Width<=0||p.view.Height<=0)return;
        arcMoveAt=DateTime.UtcNow.AddSeconds(-3);arcProbe=true;
        try{
            var offer=await ArcProbeImage(p,cp.X/(double)p.view.Width,cp.Y/(double)p.view.Height,"");
            if(offer==null||Cursor.Position!=pt||!ArcTargetValid(offer)||!ArcDomainAllowed(p))return;
            ArcShowHover(offer);
        }catch(Exception){}
        finally{arcProbe=false;}
    }
    async Task<ArcTarget> ArcProbeImage(Page p,double x,double y,string source){
        if(!ArcDomainAllowed(p))return null;
        var c=p.view.CoreWebView2;string uri=c.Source;ulong nav=p.navigation;
        string script="(()=>{const x="+json.Serialize(x)+",y="+json.Serialize(y)+",src="+json.Serialize(source??"")+";let i;if(src){const m=[...document.images].filter(el=>el.currentSrc===src||el.src===src);if(m.length!==1)return null;i=m[0]}else i=document.elementFromPoint(x*innerWidth,y*innerHeight);if(!(i instanceof HTMLImageElement)||!i.complete||!i.naturalWidth)return null;const r=i.getBoundingClientRect(),l=Math.max(0,r.left),t=Math.max(0,r.top),a=Math.min(innerWidth,r.right),b=Math.min(innerHeight,r.bottom);if(a-l<80||b-t<50||!innerWidth||!innerHeight)return null;return {src:(i.currentSrc||i.src||'').slice(0,4096),l:l/innerWidth,t:t/innerHeight,r:a/innerWidth,b:b/innerHeight}})()";
        var data=json.Deserialize<Args>(await c.ExecuteScriptAsync(script));
        if(data==null||!ArcCurrent(p,nav,uri))return null;
        int left=(int)(Convert.ToDouble(data["l"])*p.view.Width),top=(int)(Convert.ToDouble(data["t"])*p.view.Height);
        int right=(int)Math.Ceiling(Convert.ToDouble(data["r"])*p.view.Width),bottom=(int)Math.Ceiling(Convert.ToDouble(data["b"])*p.view.Height);
        var rect=Rectangle.Intersect(new Rectangle(left,top,right-left,bottom-top),p.view.ClientRectangle);
        if(rect.Width<20||rect.Height<20)return null;
        return new ArcTarget{page=p,nav=nav,uri=uri,src=ArcString(data,"src",4096),crop=rect,kind="image",token=Guid.NewGuid().ToString("N"),until=DateTime.UtcNow.AddMinutes(2)};
    }
    void ArcShowHover(ArcTarget t){
        ArcHideHover();
        if(!arcSearchOn&&!arcOcrOn&&!arcTranslateOn)return;
        var holder=new Panel{Height=34,BackColor=Color.FromArgb(37,25,54),BorderStyle=BorderStyle.FixedSingle};
        int x=3;
        Action<string,string> add=(label,kind)=>{
            var b=new Button{Text=label,Left=x,Top=3,Width=57,Height=26,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(72,49,100),TabStop=false};
            b.FlatAppearance.BorderSize=0;holder.Controls.Add(b);x+=60;
            b.Click+=delegate{if(ArcTargetValid(t)){ArcHideHover();ArcOpenImage(t,kind);}else ArcHideHover();};
        };
        if(arcSearchOn)add("Поиск","search");
        if(arcOcrOn)add("Текст","ocr");
        if(arcTranslateOn)add("Перевод","translate");
        holder.Width=x+2;
        var screen=t.page.view.PointToScreen(new Point(t.crop.Right,t.crop.Top));
        var origin=surface.PointToClient(screen);
        holder.Left=Math.Max(0,Math.Min(surface.ClientSize.Width-holder.Width,origin.X-holder.Width-5));
        holder.Top=Math.Max(0,Math.Min(surface.ClientSize.Height-holder.Height,origin.Y+5));
        arcHoverTarget=t;arcHover=holder;surface.Controls.Add(holder);holder.BringToFront();
    }
    // Trusted WebView context menus provide a keyboard-accessible fallback.
    void ArcAttach(Page p,CoreWebView2 c,CoreWebView2Environment env){
        c.NavigationStarting+=delegate{if(arcHoverTarget!=null&&ReferenceEquals(arcHoverTarget.page,p))ArcHideHover();if(arcTarget!=null&&ReferenceEquals(arcTarget.page,p)){arcTarget=null;arcImage=null;arcImageToken="";arcImageReview=null;arcImageReviewToken="";}};
        c.ContextMenuRequested+=(s,e)=>{
            if(!ArcPage(p))return;
            string uri=c.Source;ulong nav=p.navigation;
            var target=e.ContextMenuTarget;
            if(target.IsEditable){
                var item=env.CreateContextMenuItem("Glass · Черновик для поля",null,CoreWebView2ContextMenuItemKind.Command);
                item.CustomItemSelected+=delegate{if(ArcCurrent(p,nav,uri))ArcCaptureField(p);};e.MenuItems.Add(item);
            }
            if(target.Kind==CoreWebView2ContextMenuTargetKind.Image&&ArcDomainAllowed(p)){
                string source=target.SourceUri;
                var item=env.CreateContextMenuItem("Glass · Инструменты картинки",null,CoreWebView2ContextMenuItemKind.Command);
                item.CustomItemSelected+=async delegate{try{if(!ArcCurrent(p,nav,uri))return;var t=await ArcProbeImage(p,0,0,source);if(t!=null)ArcOpenImage(t,"image");else Note("Изображение недоступно в видимой области страницы.");}catch(Exception){Note("Не удалось открыть инструменты картинки.");}};
                e.MenuItems.Add(item);
            }
        };
    }
    async void ArcCaptureField(Page p){
        if(!ArcPage(p))return;
        var c=p.view.CoreWebView2;string uri=c.Source;ulong nav=p.navigation;
        string token=Guid.NewGuid().ToString("N");
        try{
            // No existing value, password, email, payment or login data is read.
            string script="(()=>{const e=document.activeElement;const allowed=el=>el&&(el.matches('textarea,input[type=text],input:not([type]),input[type=search]')||el.isContentEditable)&&!el.disabled&&!el.readOnly&&!/password|username|email|cc-|one-time-code|tel|otp|login|credit|card/i.test([el.type,el.autocomplete,el.name,el.id].join(' '));if(!allowed(e)||window!==window.top)return false;window["+json.Serialize("__glass_"+token)+"]=e;return true})()";
            if(await c.ExecuteScriptAsync(script)!="true"||!ArcCurrent(p,nav,uri)){Note("Выберите обычное текстовое поле; поля входа, оплаты и пароли не поддерживаются.");return;}
            arcTarget=new ArcTarget{page=p,uri=uri,nav=nav,token=token,kind="field",until=DateTime.UtcNow.AddMinutes(5)};arcImage=null;arcImageToken="";arcImageReview=null;arcImageReviewToken="";
            Send("arcTarget",new{kind="field",token,tabId=p.id,uri});
        }catch(Exception){Note("Не удалось выбрать поле.");}
    }
    async void ArcInsert(Args a){
        var t=arcTarget;string token=ArcString(a,"token",64),value=ArcString(a,"text",12000);
        if(t==null||t.kind!="field"||t.token!=token||value.Trim()==""||!ArcTargetValid(t)){Send("arcDone",new{error="Поле изменилось или срок действия истёк."});return;}
        arcTarget=null;
        try{
            var c=t.page.view.CoreWebView2;
            string script="(()=>{const key="+json.Serialize("__glass_"+token)+",e=window[key];delete window[key];const v="+json.Serialize(value)+";if(!e||!e.isConnected||!e.matches('textarea,input[type=text],input:not([type]),input[type=search],[contenteditable=true],[contenteditable=plaintext-only]')||e.disabled||e.readOnly||/password|username|email|cc-|one-time-code|tel|otp|login|credit|card/i.test([e.type,e.autocomplete,e.name,e.id].join(' ')))return false;e.focus();if(e.isContentEditable){const sel=getSelection(),range=document.createRange();range.selectNodeContents(e);sel.removeAllRanges();sel.addRange(range);if(!document.execCommand('insertText',false,v))return false;}else{const proto=e instanceof HTMLTextAreaElement?HTMLTextAreaElement.prototype:HTMLInputElement.prototype;Object.getOwnPropertyDescriptor(proto,'value').set.call(e,v);e.dispatchEvent(new Event('input',{bubbles:true}));}return true})()";
            bool ok=await c.ExecuteScriptAsync(script)=="true";
            Send("arcDone",ok?(object)new{text="Черновик вставлен. Отправьте его самостоятельно."}:new{error="Не удалось вставить текст в выбранное поле."});
        }catch(Exception){Send("arcDone",new{error="Вставка отменена: поле стало недоступным."});}
    }
    static byte[] ArcPng(Bitmap image){
        int max=1800;
        double scale=Math.Min(1,Math.Min(max/(double)image.Width,max/(double)image.Height));
        using(var output=new Bitmap(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale)),PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(output))using(var stream=new MemoryStream()){
            g.Clear(Color.White);g.DrawImage(image,0,0,output.Width,output.Height);output.Save(stream,ImageFormat.Png);
            if(stream.Length>7000000)throw new IOException();return stream.ToArray();
        }
    }
    async void ArcOpenImage(ArcTarget t,string kind){
        if(!CanReadForAI())return;
        int epoch=aiAccessEpoch;
        if(arcBusy||!ArcTargetValid(t)||!ArcDomainAllowed(t.page))return;
        arcBusy=true;
        try{
            var p=t.page;
            var latest=await ArcProbeImage(p,0,0,t.src);
            if(epoch!=aiAccessEpoch||latest==null||latest.src!=t.src||latest.crop!=t.crop||!ArcTargetValid(t))throw new IOException();
            using(var data=new MemoryStream()){
                await p.view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,data);
                if(!ArcTargetValid(t)||data.Length<1||data.Length>96L*1024*1024)throw new IOException();
                data.Position=0;using(var img=new Bitmap(data)){
                    if(img.Width<1||img.Height<1||(long)img.Width*img.Height>22000000)throw new IOException();
                    var r=t.crop;
                    var crop=Rectangle.Intersect(new Rectangle((int)(r.Left*(double)img.Width/p.view.Width),(int)(r.Top*(double)img.Height/p.view.Height),
                        Math.Max(1,(int)(r.Width*(double)img.Width/p.view.Width)),Math.Max(1,(int)(r.Height*(double)img.Height/p.view.Height))),new Rectangle(0,0,img.Width,img.Height));
                    using(var cut=img.Clone(crop,PixelFormat.Format32bppArgb))arcImage=ArcPng(cut);
                }
            }
            var stable=await ArcProbeImage(p,0,0,t.src);
            if(epoch!=aiAccessEpoch||stable==null||stable.src!=t.src||stable.crop!=t.crop||!ArcTargetValid(t))throw new IOException();
            arcTarget=t;arcImageToken=t.token;arcImageReview=null;arcImageReviewToken="";
            // Do not export arbitrary signed or private image URLs.
            Uri u;string searchUrl="";
            if(Uri.TryCreate(t.src,UriKind.Absolute,out u)&&AiPublicHttpsUrl(u,false))searchUrl=u.AbsoluteUri;
            Send("arcTarget",new{kind="image",tabId=t.page.id,uri=t.uri,token=t.token,preview="data:image/png;base64,"+Convert.ToBase64String(arcImage),searchUrl,preferred=kind,ocrLanguages=ArcOcrLanguages()});
        }catch(Exception){arcTarget=null;arcImage=null;arcImageToken="";arcImageReview=null;arcImageReviewToken="";Note("Не удалось получить видимую часть изображения.");}
        finally{arcBusy=false;}
    }
    static async Task<T> ArcWait<T>(IAsyncOperation<T> operation,CancellationToken cancel){
        try{
            for(int i=0;i<1000&&operation.Status==AsyncStatus.Started;i++){cancel.ThrowIfCancellationRequested();await Task.Delay(20,cancel);}
            if(operation.Status!=AsyncStatus.Completed)throw new InvalidOperationException();
            return operation.GetResults();
        }finally{if(operation.Status==AsyncStatus.Started)operation.Cancel();}
    }
    static async Task<string> ArcRecognize(byte[] bytes,CancellationToken cancel){return (await ArcRecognizeLayout(bytes,cancel)).text;}
    static object[] ArcOcrLanguages(){
        try{return OcrEngine.AvailableRecognizerLanguages.Take(50).Select(x=>(object)new{tag=x.LanguageTag,name=x.DisplayName}).ToArray();}catch{return new object[0];}
    }
    static async Task<ArcOcrLayout> ArcRecognizeLayout(byte[] bytes,CancellationToken cancel,string sourceLanguage=""){
        using(var stream=new InMemoryRandomAccessStream()){
            using(var writer=new DataWriter(stream)){
                writer.WriteBytes(bytes);var op=writer.StoreAsync();
                try{for(int i=0;i<1000&&op.Status==AsyncStatus.Started;i++){cancel.ThrowIfCancellationRequested();await Task.Delay(20,cancel);}if(op.Status!=AsyncStatus.Completed)throw new InvalidOperationException();op.GetResults();}
                finally{if(op.Status==AsyncStatus.Started)op.Cancel();}
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder=await ArcWait(BitmapDecoder.CreateAsync(stream),cancel);
            using(var bitmap=await ArcWait(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied),cancel)){
                OcrEngine engine;
                if(String.IsNullOrEmpty(sourceLanguage))engine=OcrEngine.TryCreateFromUserProfileLanguages();
                else{
                    var selected=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(x=>String.Equals(x.LanguageTag,sourceLanguage,StringComparison.OrdinalIgnoreCase));
                    engine=selected==null?null:OcrEngine.TryCreateFromLanguage(selected);
                }
                if(engine==null)throw new InvalidOperationException("OCR language unavailable");
                var recognized=await ArcWait(engine.RecognizeAsync(bitmap),cancel);
                var text=recognized.Text??"";if(text.Length>12000)text=text.Substring(0,12000);
                var lines=new List<ArcOcrLine>();int chars=0;
                foreach(var line in recognized.Lines){
                    string value=(line.Text??"").Trim();if(value.Length==0)continue;
                    if(value.Length>600)value=value.Substring(0,600);
                    chars+=value.Length;if(lines.Count>=60||chars>12000)break;
                    double l=bitmap.PixelWidth,top=bitmap.PixelHeight,r=0,b=0;bool valid=false;
                    foreach(var word in line.Words){
                        var rect=word.BoundingRect;if(rect.Width<=0||rect.Height<=0)continue;
                        l=Math.Min(l,rect.X);top=Math.Min(top,rect.Y);r=Math.Max(r,rect.X+rect.Width);b=Math.Max(b,rect.Y+rect.Height);valid=true;
                    }
                    l=Math.Max(0,Math.Min(bitmap.PixelWidth,l));r=Math.Max(0,Math.Min(bitmap.PixelWidth,r));
                    top=Math.Max(0,Math.Min(bitmap.PixelHeight,top));b=Math.Max(0,Math.Min(bitmap.PixelHeight,b));
                    valid=valid&&r>l&&b>top&&!Double.IsNaN(l)&&!Double.IsNaN(r)&&!Double.IsNaN(top)&&!Double.IsNaN(b);
                    lines.Add(new ArcOcrLine{text=value,box=valid,x=valid?l/bitmap.PixelWidth:0,y=valid?top/bitmap.PixelHeight:0,w=valid?(r-l)/bitmap.PixelWidth:0,h=valid?(b-top)/bitmap.PixelHeight:0});
                }
                return new ArcOcrLayout{text=text,lines=lines.ToArray()};
            }
        }
    }
    async void ArcShotOcr(int request,Args a){
        var s=quickShot;
        if(arcBusy||!ShotUsable(s,request)){Send("screenshotExported",new{request,error="Снимок недоступен или инструмент занят."});return;}
        arcBusy=true;var token=arcCancel=new CancellationTokenSource();
        try{
            byte[] data;
            var r=ScreenshotCrop(s.Image.Width,s.Image.Height,Number(a,"left"),Number(a,"top"),Number(a,"right"),Number(a,"bottom"));
            using(var cut=s.Image.Clone(r,PixelFormat.Format32bppArgb))data=ArcPng(cut);
            var result=await ArcRecognize(data,token.Token);
            if(ShotUsable(s,request))Send("screenshotExported",new{request,ocrText=result,text=result==""?"Текст не найден.":"Распознанный текст готов."});
        }catch(Exception){Send("screenshotExported",new{request,error="OCR недоступно. Проверьте языки распознавания в Windows."});}
        finally{arcCancel=null;token.Dispose();arcBusy=false;}
    }
    async void ArcExtract(Page p,Args a){
        if(!CanReadForAI())return;
        int epoch=aiAccessEpoch;
        int request=Number(a,"request");string kind=ArcString(a,"kind",20);
        if(!ArcPage(p)){Send("arcSource",new{request,error="Сначала откройте загруженную страницу."});return;}
        var c=p.view.CoreWebView2;string uri=c.Source;ulong nav=p.navigation;
        try{
            // Reuse the Bumper reader's bounded visible-text/selection
            // filters: never collect editable/login/payment form contents or
            // hidden nodes just because a page requested the old Arc path.
            var data=await BumperReadMaterial(p,uri,nav,kind=="caption"?"caption":"page");
            if(epoch!=aiAccessEpoch||!aiPageAccess||!ArcCurrent(p,nav,uri)||data==null)throw new IOException();
            string title=c.DocumentTitle??"";
            if(title.Length>100)title=title.Substring(0,100);
            Send("arcSource",new{request,kind,tabId=p.id,uri,text=ArcString(data,"text",12000),heading=title});
        }catch(Exception){Send("arcSource",new{request,error="Страница изменилась или текст недоступен."});}
    }
    async void ArcModelCommand(string command,Args a){
        if(command=="arcCancel"){if(arcCancel!=null)arcCancel.Cancel();return;}
        int request=Number(a,"request");
        if(arcBusy||generation!=null){Send("arcResult",new{request,error="Подождите завершения текущего действия."});return;}
        if(!BumperPageContextAllowed(a)){Send("arcResult",new{request,error="Разрешение чтения вкладок отозвано или страница изменилась."});return;}
        arcBusy=true;arcPageScoped=command=="arcOcr"||BumperPageScoped(a)||!String.IsNullOrEmpty(ArcString(a,"token",64));int grant=aiAccessEpoch;
        var cancel=arcCancel=new CancellationTokenSource();
        try{
            if(command=="arcModels"){
                using(var response=await localClient.GetAsync("api/tags",cancel.Token)){
                    response.EnsureSuccessStatusCode();var models=json.Deserialize<Models>(await response.Content.ReadAsStringAsync()).models;
                    arcModels=new HashSet<string>(models.Where(m=>!String.IsNullOrEmpty(m.name)&&String.IsNullOrEmpty(m.remote_host)&&String.IsNullOrEmpty(m.remote_model)&&!m.name.ToLowerInvariant().Contains("cloud")).Select(m=>m.name));
                    Send("arcResult",new{request,models=arcModels.ToArray()});
                }
            }else if(command=="arcOcr"){
                var target=arcTarget;string ticket=ArcString(a,"token",64);
                if(incognito||arcImage==null||arcImageToken!=ticket||!ArcImageReviewAllowed(target))throw new IOException();
                var result=await ArcRecognizeLayout(arcImage,cancel.Token,ArcString(a,"sourceLanguage",80));
                if(incognito||!ReferenceEquals(arcTarget,target)||arcImageToken!=ticket||!ArcImageReviewAllowed(target))throw new IOException();
                arcImageReview=result;arcImageReviewToken=ticket;target.until=DateTime.UtcNow.AddMinutes(5);
                Send("arcResult",new{request,text=result.text==""?"Текст не найден.":result.text,ocrLines=result.lines,ocrToken=ticket});
            }else{
                string name=ArcString(a,"model",200),text=ArcString(a,"text",24000),imageToken=ArcString(a,"token",64);
                if(!arcModels.Contains(name)||String.IsNullOrWhiteSpace(text))throw new ArgumentException();
                var msg=new Dictionary<string,object>{{"role","user"},{"content",text}};
                if(imageToken!=""){
                    if(arcImage==null||arcImageToken!=imageToken||!ArcImageReviewAllowed(arcTarget))throw new IOException();
                    msg["images"]=new[]{Convert.ToBase64String(arcImage)};
                }
                var payload=json.Serialize(new{model=name,messages=new[]{msg},stream=false,options=new{num_predict=1536}});
                using(var body=new StringContent(payload,Encoding.UTF8,"application/json"))
                using(var resp=await localClient.PostAsync("api/chat",body,cancel.Token)){
                    resp.EnsureSuccessStatusCode();var result=json.Deserialize<Reply>(await resp.Content.ReadAsStringAsync());
                    var answer=result.message["content"];if(String.IsNullOrWhiteSpace(answer)||answer.Length>24000)throw new IOException();
                    if(cancel.IsCancellationRequested||!BumperPageContextAllowed(a)||arcPageScoped&&grant!=aiAccessEpoch)return;
                    Send("arcResult",new{request,text=answer});
                }
            }
        }catch(OperationCanceledException){Send("arcResult",new{request,error="Операция отменена."});}
        catch(Exception){Send("arcResult",new{request,error=command=="arcOcr"?"OCR недоступно. Проверьте языки Windows.":command=="arcModels"?"Ollama недоступна или локальных моделей нет.":"Модель не ответила или не поддерживает изображения."});}
        finally{arcPageScoped=false;arcCancel=null;cancel.Dispose();arcBusy=false;}
    }
}
